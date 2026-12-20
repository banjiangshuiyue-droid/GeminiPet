using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GeminiPet.Core;

namespace GeminiPet.AI
{
    /// <summary>
    /// Pure, unit-testable SSE payload extractors for OpenAI-compatible (including DeepSeek reasoning) and Gemini streams.
    /// </summary>
    public static class SseStreamParser
    {
        public static bool TryExtractOpenAiDelta(string jsonData, out string contentDelta, out string reasoningDelta)
        {
            contentDelta = "";
            reasoningDelta = "";
            if (string.IsNullOrWhiteSpace(jsonData) || jsonData == "[DONE]") return false;

            try
            {
                using JsonDocument doc = JsonDocument.Parse(jsonData);
                if (!doc.RootElement.TryGetProperty("choices", out JsonElement choices) ||
                    choices.ValueKind != JsonValueKind.Array ||
                    choices.GetArrayLength() == 0)
                {
                    return false;
                }

                JsonElement first = choices[0];
                if (first.TryGetProperty("delta", out JsonElement delta) && delta.ValueKind == JsonValueKind.Object)
                {
                    if (delta.TryGetProperty("content", out JsonElement c))
                    {
                        contentDelta = ExtractTextValue(c);
                    }
                    if (delta.TryGetProperty("reasoning_content", out JsonElement rc))
                    {
                        reasoningDelta = ExtractTextValue(rc);
                    }
                    return contentDelta.Length > 0 || reasoningDelta.Length > 0;
                }

                // Fallback if a non-streaming response body arrives
                if (first.TryGetProperty("message", out JsonElement msg) && msg.ValueKind == JsonValueKind.Object)
                {
                    if (msg.TryGetProperty("content", out JsonElement mc))
                    {
                        contentDelta = ExtractTextValue(mc);
                        return contentDelta.Length > 0;
                    }
                }
            }
            catch { }

            return false;
        }

        public static bool TryExtractGeminiDelta(string jsonData, out string contentDelta)
        {
            contentDelta = "";
            if (string.IsNullOrWhiteSpace(jsonData) || jsonData == "[DONE]") return false;

            try
            {
                using JsonDocument doc = JsonDocument.Parse(jsonData);
                if (!doc.RootElement.TryGetProperty("candidates", out JsonElement cands) ||
                    cands.ValueKind != JsonValueKind.Array ||
                    cands.GetArrayLength() == 0)
                {
                    return false;
                }

                JsonElement first = cands[0];
                if (first.TryGetProperty("content", out JsonElement content) &&
                    content.TryGetProperty("parts", out JsonElement parts) &&
                    parts.ValueKind == JsonValueKind.Array)
                {
                    var sb = new StringBuilder();
                    foreach (JsonElement part in parts.EnumerateArray())
                    {
                        // Skip Gemini internal thought parts when marked `"thought": true`
                        if (part.TryGetProperty("thought", out JsonElement th) &&
                            th.ValueKind == JsonValueKind.True)
                        {
                            continue;
                        }
                        if (part.TryGetProperty("text", out JsonElement txt) && txt.ValueKind == JsonValueKind.String)
                        {
                            sb.Append(txt.GetString());
                        }
                    }
                    contentDelta = sb.ToString();
                    return contentDelta.Length > 0;
                }
            }
            catch { }

            return false;
        }

        private static string ExtractTextValue(JsonElement el)
        {
            if (el.ValueKind == JsonValueKind.String)
            {
                return el.GetString() ?? "";
            }
            if (el.ValueKind == JsonValueKind.Array)
            {
                var sb = new StringBuilder();
                foreach (JsonElement item in el.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.String)
                    {
                        sb.Append(item.GetString());
                    }
                    else if (item.ValueKind == JsonValueKind.Object &&
                             item.TryGetProperty("text", out JsonElement t) &&
                             t.ValueKind == JsonValueKind.String)
                    {
                        sb.Append(t.GetString());
                    }
                }
                return sb.ToString();
            }
            return "";
        }
    }

    public sealed class AiStreamResult
    {
        public bool Success { get; init; }
        public bool Cancelled { get; init; }
        public required string Text { get; init; }
    }

    public class AiChatClient
    {
        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(120) };

        public bool IsDirectMode(AiConfig? cfg)
        {
            return cfg != null && string.Equals(cfg.provider, "direct", StringComparison.OrdinalIgnoreCase);
        }

        public bool IsApiConfigured(AiConfig? cfg)
        {
            if (cfg == null || IsDirectMode(cfg)) return false;
            if (string.Equals(cfg.provider, "gemini", StringComparison.OrdinalIgnoreCase))
            {
                return !string.IsNullOrWhiteSpace(cfg.geminiApiKey);
            }
            if (!string.IsNullOrWhiteSpace(cfg.apiKey)) return true;
            if (!string.IsNullOrWhiteSpace(cfg.baseUrl) &&
                (cfg.baseUrl.Contains("localhost", StringComparison.OrdinalIgnoreCase) ||
                 cfg.baseUrl.Contains("127.0.0.1", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
            return false;
        }

        public bool OpenDirectTarget(AiConfig? cfg)
        {
            string target = !string.IsNullOrWhiteSpace(cfg?.directTarget)
                ? cfg.directTarget.Trim()
                : "";

            if (string.IsNullOrEmpty(target))
            {
                string desktopLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "Gemini.lnk");
                target = File.Exists(desktopLnk) ? desktopLnk : "https://gemini.google.com/app";
            }

            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(target);
                Process.Start(new ProcessStartInfo { FileName = expanded, UseShellExecute = true });
                return true;
            }
            catch
            {
                try
                {
                    Process.Start(new ProcessStartInfo { FileName = "https://gemini.google.com/app", UseShellExecute = true });
                    return true;
                }
                catch { return false; }
            }
        }

        public async Task<AiStreamResult> AskStreamAsync(
            AiConfig cfg,
            IReadOnlyList<ChatTurn> history,
            string userMessage,
            byte[]? jpegImageBytes,
            Action<string>? onDelta,
            Action<bool>? onReasoningChanged,
            CancellationToken ct)
        {
            if (!IsApiConfigured(cfg))
            {
                return new AiStreamResult { Success = false, Text = "尚未配置 API Key。" };
            }

            try
            {
                if (string.Equals(cfg.provider, "gemini", StringComparison.OrdinalIgnoreCase))
                {
                    return await AskGeminiStreamAsync(cfg, history, userMessage, jpegImageBytes, onDelta, ct);
                }
                return await AskOpenAiStreamAsync(cfg, history, userMessage, jpegImageBytes, onDelta, onReasoningChanged, ct);
            }
            catch (OperationCanceledException)
            {
                return new AiStreamResult { Success = false, Cancelled = true, Text = "" };
            }
            catch (HttpRequestException ex)
            {
                return new AiStreamResult { Success = false, Text = "网络请求失败：" + ShortMsg(ex.Message) };
            }
            catch (Exception ex)
            {
                return new AiStreamResult { Success = false, Text = "哎呀连不上接口了：" + ShortMsg(ex.Message) };
            }
        }

        public async Task<(bool Ok, string Message)> TestConnectionAsync(AiConfig cfg, CancellationToken ct = default)
        {
            if (IsDirectMode(cfg))
            {
                return (true, "当前为免 API 直达模式，无需测试远程接口。");
            }
            if (!IsApiConfigured(cfg))
            {
                return (false, "请先填写 API Key（本地 Ollama 可留空）。");
            }

            var testCfg = new AiConfig
            {
                provider = cfg.provider,
                baseUrl = cfg.baseUrl,
                apiKey = cfg.apiKey,
                model = cfg.model,
                geminiBaseUrl = cfg.geminiBaseUrl,
                geminiApiKey = cfg.geminiApiKey,
                geminiModel = cfg.geminiModel,
                maxTokens = 64,
                enableStreaming = false,
                systemPrompt = "Reply with OK in one short phrase."
            };

            AiStreamResult res = await AskStreamAsync(testCfg, Array.Empty<ChatTurn>(), "你好，回复 OK 即可。", null, null, null, ct);
            return res.Success
                ? (true, "连接成功！模型回复：" + ShortMsg(res.Text, 60))
                : (false, res.Text);
        }

        private async Task<AiStreamResult> AskOpenAiStreamAsync(
            AiConfig cfg,
            IReadOnlyList<ChatTurn> history,
            string userMessage,
            byte[]? jpegImageBytes,
            Action<string>? onDelta,
            Action<bool>? onReasoningChanged,
            CancellationToken ct)
        {
            string baseUrl = (cfg.baseUrl ?? "https://api.openai.com/v1").TrimEnd('/');
            string url = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
                ? baseUrl
                : baseUrl + "/chat/completions";

            var messages = new List<object>();
            if (!string.IsNullOrWhiteSpace(cfg.systemPrompt))
            {
                messages.Add(new { role = "system", content = cfg.systemPrompt });
            }

            foreach (ChatTurn turn in history)
            {
                messages.Add(new { role = turn.Role, content = turn.Text });
            }

            if (jpegImageBytes is { Length: > 0 })
            {
                string b64 = Convert.ToBase64String(jpegImageBytes);
                messages.Add(new
                {
                    role = "user",
                    content = new object[]
                    {
                        new { type = "text", text = userMessage },
                        new { type = "image_url", image_url = new { url = "data:image/jpeg;base64," + b64 } }
                    }
                });
            }
            else
            {
                messages.Add(new { role = "user", content = userMessage });
            }

            bool wantStream = cfg.enableStreaming;
            var payload = new
            {
                model = string.IsNullOrWhiteSpace(cfg.model) ? "gpt-4o-mini" : cfg.model.Trim(),
                messages,
                max_tokens = Math.Clamp(cfg.maxTokens > 0 ? cfg.maxTokens : 1024, 128, 8192),
                stream = wantStream
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            if (!string.IsNullOrWhiteSpace(cfg.apiKey))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", cfg.apiKey.Trim());
            }
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                string errBody = await resp.Content.ReadAsStringAsync(ct);
                return new AiStreamResult { Success = false, Text = FormatHttpError(resp.StatusCode, errBody, jpegImageBytes != null) };
            }

            string? mediaType = resp.Content.Headers.ContentType?.MediaType;
            bool isSse = wantStream && mediaType != null && mediaType.Contains("event-stream", StringComparison.OrdinalIgnoreCase);

            if (!isSse)
            {
                string body = await resp.Content.ReadAsStringAsync(ct);
                if (SseStreamParser.TryExtractOpenAiDelta(body, out string fullText, out _))
                {
                    onDelta?.Invoke(fullText);
                    return new AiStreamResult { Success = true, Text = fullText.Trim() };
                }
                return new AiStreamResult { Success = false, Text = "收到回复但格式有点奇怪，请检查模型配置哦～" };
            }

            var accumulated = new StringBuilder();
            bool inReasoning = false;
            using Stream stream = await resp.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (!reader.EndOfStream)
            {
                ct.ThrowIfCancellationRequested();
                string? line = await reader.ReadLineAsync(ct);
                if (line == null) break;
                if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;

                string data = line.Substring(5).Trim();
                if (data == "[DONE]") break;

                if (SseStreamParser.TryExtractOpenAiDelta(data, out string contentDelta, out string reasoningDelta))
                {
                    if (reasoningDelta.Length > 0 && contentDelta.Length == 0 && !inReasoning)
                    {
                        inReasoning = true;
                        onReasoningChanged?.Invoke(true);
                    }
                    if (contentDelta.Length > 0)
                    {
                        if (inReasoning)
                        {
                            inReasoning = false;
                            onReasoningChanged?.Invoke(false);
                        }
                        accumulated.Append(contentDelta);
                        onDelta?.Invoke(contentDelta);
                    }
                }
            }

            string finalText = accumulated.ToString().Trim();
            if (finalText.Length == 0)
            {
                return new AiStreamResult { Success = false, Text = "模型返回了空内容，再试一次吧～" };
            }
            return new AiStreamResult { Success = true, Text = finalText };
        }

        private async Task<AiStreamResult> AskGeminiStreamAsync(
            AiConfig cfg,
            IReadOnlyList<ChatTurn> history,
            string userMessage,
            byte[]? jpegImageBytes,
            Action<string>? onDelta,
            CancellationToken ct)
        {
            string baseUrl = (cfg.geminiBaseUrl ?? "https://generativelanguage.googleapis.com/v1beta").TrimEnd('/');
            string model = string.IsNullOrWhiteSpace(cfg.geminiModel) ? "gemini-2.5-flash" : cfg.geminiModel.Trim();
            bool wantStream = cfg.enableStreaming;
            string endpoint = wantStream
                ? $"{baseUrl}/models/{Uri.EscapeDataString(model)}:streamGenerateContent?alt=sse&key={Uri.EscapeDataString(cfg.geminiApiKey.Trim())}"
                : $"{baseUrl}/models/{Uri.EscapeDataString(model)}:generateContent?key={Uri.EscapeDataString(cfg.geminiApiKey.Trim())}";

            var contents = new List<object>();
            foreach (ChatTurn turn in history)
            {
                string geminiRole = turn.Role == "assistant" ? "model" : "user";
                contents.Add(new
                {
                    role = geminiRole,
                    parts = new object[] { new { text = turn.Text } }
                });
            }

            var currentParts = new List<object> { new { text = userMessage } };
            if (jpegImageBytes is { Length: > 0 })
            {
                currentParts.Add(new
                {
                    inline_data = new
                    {
                        mime_type = "image/jpeg",
                        data = Convert.ToBase64String(jpegImageBytes)
                    }
                });
            }
            contents.Add(new { role = "user", parts = currentParts });

            var payload = new Dictionary<string, object>
            {
                ["contents"] = contents,
                ["generationConfig"] = new
                {
                    maxOutputTokens = Math.Clamp(cfg.maxTokens > 0 ? cfg.maxTokens : 1024, 128, 8192)
                }
            };

            if (!string.IsNullOrWhiteSpace(cfg.systemPrompt))
            {
                payload["systemInstruction"] = new
                {
                    parts = new object[] { new { text = cfg.systemPrompt } }
                };
            }

            using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
            };

            using HttpResponseMessage resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!resp.IsSuccessStatusCode)
            {
                string errBody = await resp.Content.ReadAsStringAsync(ct);
                return new AiStreamResult { Success = false, Text = FormatHttpError(resp.StatusCode, errBody, jpegImageBytes != null) };
            }

            string? mediaType = resp.Content.Headers.ContentType?.MediaType;
            bool isSse = wantStream && mediaType != null && mediaType.Contains("event-stream", StringComparison.OrdinalIgnoreCase);

            if (!isSse)
            {
                string body = await resp.Content.ReadAsStringAsync(ct);
                if (SseStreamParser.TryExtractGeminiDelta(body, out string fullText))
                {
                    onDelta?.Invoke(fullText);
                    return new AiStreamResult { Success = true, Text = fullText.Trim() };
                }
                return new AiStreamResult { Success = false, Text = "Gemini 返回了空内容，再问一次试试吧～" };
            }

            var accumulated = new StringBuilder();
            using Stream stream = await resp.Content.ReadAsStreamAsync(ct);
            using var reader = new StreamReader(stream, Encoding.UTF8);

            while (!reader.EndOfStream)
            {
                ct.ThrowIfCancellationRequested();
                string? line = await reader.ReadLineAsync(ct);
                if (line == null) break;
                if (!line.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) continue;

                string data = line.Substring(5).Trim();
                if (data == "[DONE]") break;

                if (SseStreamParser.TryExtractGeminiDelta(data, out string delta))
                {
                    accumulated.Append(delta);
                    onDelta?.Invoke(delta);
                }
            }

            string finalText = accumulated.ToString().Trim();
            if (finalText.Length == 0)
            {
                return new AiStreamResult { Success = false, Text = "Gemini 返回了空内容，再问一次试试吧～" };
            }
            return new AiStreamResult { Success = true, Text = finalText };
        }

        private static string FormatHttpError(HttpStatusCode code, string body, bool hasImage)
        {
            int status = (int)code;
            string hint = status switch
            {
                401 => "API Key 无效或已过期",
                403 => "接口拒绝访问（权限/地区限制）",
                404 => "模型名称或 BaseURL 地址不存在",
                429 => "请求太快或额度不足 (429)",
                400 when hasImage => "当前模型可能不支持识图，请换支持视觉的模型",
                _ => "请检查 BaseURL / Key / 网络代理"
            };
            string detail = "";
            try
            {
                using JsonDocument doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("error", out JsonElement err) &&
                    err.ValueKind == JsonValueKind.Object &&
                    err.TryGetProperty("message", out JsonElement msg) &&
                    msg.ValueKind == JsonValueKind.String)
                {
                    detail = "：" + ShortMsg(msg.GetString() ?? "", 70);
                }
            }
            catch { }

            return $"接口错误 ({status})：{hint}{detail}";
        }

        private static string ShortMsg(string s, int maxLen = 100)
        {
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > maxLen ? s.Substring(0, maxLen) + "…" : s;
        }
    }
}

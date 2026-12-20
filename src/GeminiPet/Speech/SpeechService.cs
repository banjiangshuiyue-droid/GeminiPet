using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Threading;
using GeminiPet.Core;

namespace GeminiPet.Speech
{
    /// <summary>
    /// Cleans Markdown replies into natural spoken text (strips code fences, markdown markers, URLs, and symbols).
    /// </summary>
    public static class SpeechTextCleaner
    {
        private static readonly Regex CodeFenceRegex = new Regex(@"```[\s\S]*?```", RegexOptions.Compiled);
        private static readonly Regex InlineCodeRegex = new Regex(@"`([^`]+)`", RegexOptions.Compiled);
        private static readonly Regex MarkdownLinkRegex = new Regex(@"\[([^\]]+)\]\([^\)]+\)", RegexOptions.Compiled);
        private static readonly Regex UrlRegex = new Regex(@"https?://\S+", RegexOptions.Compiled);
        private static readonly Regex HeadingAndBulletRegex = new Regex(@"(?m)^\s*(#{1,6}\s*|[-*+]\s+)", RegexOptions.Compiled);
        private static readonly Regex BoldItalicRegex = new Regex(@"(\*\*|__|\*|_)", RegexOptions.Compiled);
        private static readonly Regex DecorativeSymbolsRegex = new Regex(@"[✦✨★☆●•▸►▶◀⏹📋📷🚀🍅⚙🧹🔊⚡🌙🔥💤♪♫👀💖]+", RegexOptions.Compiled);
        private static readonly Regex MultiSpaceRegex = new Regex(@"\s+", RegexOptions.Compiled);

        public static string CleanForSpeech(string? markdown, int maxChars = 420)
        {
            if (string.IsNullOrWhiteSpace(markdown)) return "";

            string text = markdown;
            text = CodeFenceRegex.Replace(text, "，相关代码已显示在气泡里，");
            text = MarkdownLinkRegex.Replace(text, "$1");
            text = UrlRegex.Replace(text, "");
            text = InlineCodeRegex.Replace(text, " $1 ");
            text = HeadingAndBulletRegex.Replace(text, "");
            text = BoldItalicRegex.Replace(text, "");
            text = DecorativeSymbolsRegex.Replace(text, " ");
            text = text.Replace("\r", " ").Replace("\n", "，");
            text = MultiSpaceRegex.Replace(text, " ").Trim(' ', '，', ',');

            if (text.Length > maxChars)
            {
                text = text.Substring(0, maxChars).TrimEnd('，', ' ') + "，更多内容请看气泡哦。";
            }
            return text;
        }
    }

    /// <summary>
    /// Zero-bloat dual-engine TTS service:
    /// 1) Local Windows OneCore / SAPI offline voices via late-bound COM (supports Microsoft Yaoyao / Huihui / Kangkang with 0 MB extra binary size)
    /// 2) Optional OpenAI-compatible POST /v1/audio/speech (supports OpenAI, GPT-SoVITS, CosyVoice, Edge-TTS gateways)
    /// </summary>
    public sealed class SpeechService : IDisposable
    {
        private const string OneCoreVoicesReg = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech_OneCore\Voices";
        private const string ClassicVoicesReg = @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Speech\Voices";
        private const int SVSFlagsAsync = 1;
        private const int SVSFPurgeBeforeSpeak = 2;

        private static readonly HttpClient _http = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };

        private readonly Dispatcher _dispatcher;
        private readonly object _sapiLock = new object();
        private dynamic? _sapiVoice;
        private MediaPlayer? _mediaPlayer;
        private string? _lastTempAudio;
        private CancellationTokenSource? _cts;

        public bool IsSpeaking { get; private set; }
        public event Action<bool>? SpeakingChanged;

        public SpeechService(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
        }

        public static List<string> ListLocalVoices()
        {
            var result = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            void CollectFromCategory(string regId)
            {
                try
                {
                    Type? catType = Type.GetTypeFromProgID("SAPI.SpObjectTokenCategory");
                    if (catType == null) return;
                    dynamic? cat = Activator.CreateInstance(catType);
                    if (cat == null) return;
                    cat.SetId(regId, false);
                    dynamic tokens = cat.EnumerateTokens();
                    int count = (int)tokens.Count;
                    for (int i = 0; i < count; i++)
                    {
                        dynamic tok = tokens.Item(i);
                        string desc = (string)tok.GetDescription();
                        if (!string.IsNullOrWhiteSpace(desc) && seen.Add(desc))
                        {
                            result.Add(desc);
                        }
                    }
                }
                catch { }
            }

            CollectFromCategory(OneCoreVoicesReg);
            CollectFromCategory(ClassicVoicesReg);
            return result;
        }

        public async Task SpeakAsync(PetSettings settings, string rawMarkdownText)
        {
            string clean = SpeechTextCleaner.CleanForSpeech(rawMarkdownText);
            if (string.IsNullOrWhiteSpace(clean)) return;

            Stop();
            _cts = new CancellationTokenSource();
            CancellationToken ct = _cts.Token;

            SetSpeaking(true);

            try
            {
                if (string.Equals(settings.ttsProvider, "openai", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(settings.ttsBaseUrl))
                {
                    await SpeakOpenAiAsync(settings, clean, ct);
                }
                else
                {
                    await SpeakLocalComAsync(settings, clean, ct);
                }
            }
            catch (OperationCanceledException)
            {
                // Expected on user interrupt
            }
            catch
            {
                SetSpeaking(false);
            }
        }

        private Task SpeakLocalComAsync(PetSettings settings, string text, CancellationToken ct)
        {
            return Task.Run(() =>
            {
                try
                {
                    lock (_sapiLock)
                    {
                        if (_sapiVoice == null)
                        {
                            Type? vType = Type.GetTypeFromProgID("SAPI.SpVoice");
                            if (vType == null) { SetSpeaking(false); return; }
                            _sapiVoice = Activator.CreateInstance(vType);
                        }
                        if (_sapiVoice == null) { SetSpeaking(false); return; }

                        dynamic? matchedToken = FindVoiceToken(settings.ttsVoice);
                        if (matchedToken != null)
                        {
                            _sapiVoice.Voice = matchedToken;
                        }

                        _sapiVoice.Rate = Math.Clamp(settings.ttsRate, -5, 5);
                        _sapiVoice.Volume = Math.Clamp(settings.ttsVolume, 10, 100);
                        _sapiVoice.Speak(text, SVSFlagsAsync | SVSFPurgeBeforeSpeak);
                    }

                    // Wait until playback finishes or cancelled
                    while (!ct.IsCancellationRequested)
                    {
                        int runningState;
                        lock (_sapiLock)
                        {
                            runningState = _sapiVoice != null ? (int)_sapiVoice.Status.RunningState : 1;
                        }
                        if (runningState == 1 /* SRSEDone */) break;
                        Thread.Sleep(120);
                    }
                }
                catch { }
                finally
                {
                    if (!ct.IsCancellationRequested)
                    {
                        SetSpeaking(false);
                    }
                }
            }, ct);
        }

        private static dynamic? FindVoiceToken(string? preferredName)
        {
            string target = string.IsNullOrWhiteSpace(preferredName) ? "Yaoyao" : preferredName.Trim();

            dynamic? Search(string regId)
            {
                try
                {
                    Type? catType = Type.GetTypeFromProgID("SAPI.SpObjectTokenCategory");
                    if (catType == null) return null;
                    dynamic? cat = Activator.CreateInstance(catType);
                    if (cat == null) return null;
                    cat.SetId(regId, false);
                    dynamic tokens = cat.EnumerateTokens();
                    int count = (int)tokens.Count;
                    dynamic? chineseFallback = null;
                    for (int i = 0; i < count; i++)
                    {
                        dynamic tok = tokens.Item(i);
                        string desc = (string)tok.GetDescription();
                        if (desc.Contains(target, StringComparison.OrdinalIgnoreCase))
                        {
                            return tok;
                        }
                        if (chineseFallback == null &&
                            (desc.Contains("Chinese", StringComparison.OrdinalIgnoreCase) || desc.Contains("Huihui", StringComparison.OrdinalIgnoreCase)))
                        {
                            chineseFallback = tok;
                        }
                    }
                    return chineseFallback;
                }
                catch
                {
                    return null;
                }
            }

            return Search(OneCoreVoicesReg) ?? Search(ClassicVoicesReg);
        }

        private async Task SpeakOpenAiAsync(PetSettings settings, string text, CancellationToken ct)
        {
            string baseUrl = settings.ttsBaseUrl.Trim().TrimEnd('/');
            string url = baseUrl.EndsWith("/audio/speech", StringComparison.OrdinalIgnoreCase)
                ? baseUrl
                : baseUrl + "/audio/speech";

            var payload = new
            {
                model = string.IsNullOrWhiteSpace(settings.ttsModel) ? "tts-1" : settings.ttsModel.Trim(),
                input = text,
                voice = string.IsNullOrWhiteSpace(settings.ttsVoice) ? "alloy" : settings.ttsVoice.Trim(),
                response_format = "mp3"
            };

            using var req = new HttpRequestMessage(HttpMethod.Post, url);
            if (!string.IsNullOrWhiteSpace(settings.ttsApiKey))
            {
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ttsApiKey.Trim());
            }
            req.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using HttpResponseMessage resp = await _http.SendAsync(req, ct);
            if (!resp.IsSuccessStatusCode)
            {
                SetSpeaking(false);
                return;
            }

            byte[] audioBytes = await resp.Content.ReadAsByteArrayAsync(ct);
            if (audioBytes.Length == 0 || ct.IsCancellationRequested)
            {
                SetSpeaking(false);
                return;
            }

            string tempFile = Path.Combine(Path.GetTempPath(), $"geminipet_tts_{Guid.NewGuid():N}.mp3");
            await File.WriteAllBytesAsync(tempFile, audioBytes, ct);
            CleanupTempAudio();
            _lastTempAudio = tempFile;

            double vol = Math.Clamp(settings.ttsVolume, 10, 100) / 100.0;
            _dispatcher.Invoke(() =>
            {
                if (ct.IsCancellationRequested) return;
                _mediaPlayer ??= new MediaPlayer();
                _mediaPlayer.Stop();
                _mediaPlayer.MediaEnded -= OnMediaEnded;
                _mediaPlayer.MediaFailed -= OnMediaFailed;
                _mediaPlayer.MediaEnded += OnMediaEnded;
                _mediaPlayer.MediaFailed += OnMediaFailed;
                _mediaPlayer.Volume = vol;
                _mediaPlayer.Open(new Uri(tempFile, UriKind.Absolute));
                _mediaPlayer.Play();
            });
        }

        private void OnMediaEnded(object? sender, EventArgs e) => SetSpeaking(false);
        private void OnMediaFailed(object? sender, ExceptionEventArgs e) => SetSpeaking(false);

        public void Stop()
        {
            try { _cts?.Cancel(); } catch { }
            _cts?.Dispose();
            _cts = null;

            lock (_sapiLock)
            {
                if (_sapiVoice != null)
                {
                    try { _sapiVoice.Speak("", SVSFlagsAsync | SVSFPurgeBeforeSpeak); } catch { }
                }
            }

            if (_mediaPlayer != null)
            {
                _dispatcher.BeginInvoke(() =>
                {
                    try { _mediaPlayer.Stop(); _mediaPlayer.Close(); } catch { }
                });
            }

            SetSpeaking(false);
        }

        private void SetSpeaking(bool speaking)
        {
            if (IsSpeaking == speaking) return;
            IsSpeaking = speaking;
            _dispatcher.BeginInvoke(() => SpeakingChanged?.Invoke(speaking));
        }

        private void CleanupTempAudio()
        {
            if (!string.IsNullOrEmpty(_lastTempAudio))
            {
                try { if (File.Exists(_lastTempAudio)) File.Delete(_lastTempAudio); } catch { }
                _lastTempAudio = null;
            }
        }

        public void Dispose()
        {
            Stop();
            CleanupTempAudio();
        }
    }
}

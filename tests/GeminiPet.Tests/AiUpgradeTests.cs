using System;
using GeminiPet.AI;
using Xunit;

namespace GeminiPet.Tests
{
    public class ConversationMemoryTests
    {
        [Fact]
        public void Sliding_Window_Trims_Oldest_Turns_And_Strips_Image_Binary()
        {
            var mem = new ConversationMemory();
            DateTime t0 = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

            mem.RecordExchange("第一问", hadImage: true, "第一答", maxTurnPairs: 2, nowUtc: t0);
            mem.RecordExchange("第二问", hadImage: false, "第二答", maxTurnPairs: 2, nowUtc: t0.AddMinutes(1));
            mem.RecordExchange("第三问", hadImage: false, "第三答", maxTurnPairs: 2, nowUtc: t0.AddMinutes(2));

            var snap = mem.GetContextSnapshot(maxTurnPairs: 2, nowUtc: t0.AddMinutes(3));
            Assert.Equal(4, snap.Count);
            Assert.Equal("第二问", snap[0].Text);
            Assert.Equal("第二答", snap[1].Text);
            Assert.Equal("第三问", snap[2].Text);
            Assert.Equal("第三答", snap[3].Text);
            Assert.Equal(3, mem.ReplyHistoryCount);
        }

        [Fact]
        public void Idle_Timeout_Resets_Context_Automatically()
        {
            var mem = new ConversationMemory(idleTimeout: TimeSpan.FromMinutes(10));
            DateTime t0 = new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc);

            mem.RecordExchange("旧问题", hadImage: true, "旧回答", maxTurnPairs: 5, nowUtc: t0);
            var active = mem.GetContextSnapshot(5, nowUtc: t0.AddMinutes(5));
            Assert.Equal(2, active.Count);
            Assert.StartsWith("[附带了一张截图]", active[0].Text);

            var expired = mem.GetContextSnapshot(5, nowUtc: t0.AddMinutes(11));
            Assert.Empty(expired);
            Assert.Equal(0, mem.TurnPairCount);
        }
    }

    public class SseStreamParserTests
    {
        [Fact]
        public void Parses_OpenAi_Delta_And_DeepSeek_Reasoning_Content()
        {
            string reasoningChunk = """{"choices":[{"delta":{"reasoning_content":"先分析问题..."}}]}""";
            bool ok1 = SseStreamParser.TryExtractOpenAiDelta(reasoningChunk, out string c1, out string r1);
            Assert.True(ok1);
            Assert.Equal("", c1);
            Assert.Equal("先分析问题...", r1);

            string contentChunk = """{"choices":[{"delta":{"content":"答案是 42"}}]}""";
            bool ok2 = SseStreamParser.TryExtractOpenAiDelta(contentChunk, out string c2, out string r2);
            Assert.True(ok2);
            Assert.Equal("答案是 42", c2);
            Assert.Equal("", r2);

            Assert.False(SseStreamParser.TryExtractOpenAiDelta("[DONE]", out _, out _));
        }

        [Fact]
        public void Parses_Gemini_Sse_And_Skips_Internal_Thought_Parts()
        {
            string geminiChunk = """
            {
              "candidates": [
                {
                  "content": {
                    "parts": [
                      { "text": "hidden chain of thought", "thought": true },
                      { "text": "你好，" },
                      { "text": "我是 Gemini 娘！" }
                    ]
                  }
                }
              ]
            }
            """;

            bool ok = SseStreamParser.TryExtractGeminiDelta(geminiChunk, out string delta);
            Assert.True(ok);
            Assert.Equal("你好，我是 Gemini 娘！", delta);
        }
    }
}

using System.Collections.Generic;
using GeminiPet.Speech;
using Xunit;

namespace GeminiPet.Tests
{
    public class Phase4SpeechTests
    {
        [Fact]
        public void SpeechTextCleaner_Strips_CodeBlocks_Markdown_Urls_And_Emojis()
        {
            string md = """
            ### 排查结论 ✨
            你遇到的 **NullReferenceException** 是因为 `config` 为空：
            ```csharp
            if (config == null) return;
            ```
            参考文档：[微软文档](https://learn.microsoft.com/dotnet) 📎
            """;

            string clean = SpeechTextCleaner.CleanForSpeech(md);
            Assert.DoesNotContain("```", clean);
            Assert.DoesNotContain("**", clean);
            Assert.DoesNotContain("https://", clean);
            Assert.DoesNotContain("✨", clean);
            Assert.Contains("排查结论", clean);
            Assert.Contains("NullReferenceException", clean);
            Assert.Contains("相关代码已显示在气泡里", clean);
            Assert.Contains("微软文档", clean);
        }

        [Fact]
        public void SpeechTextCleaner_Truncates_Long_Text_Politely()
        {
            string longText = new string('好', 600);
            string clean = SpeechTextCleaner.CleanForSpeech(longText, maxChars: 100);
            Assert.True(clean.Length <= 120);
            Assert.EndsWith("更多内容请看气泡哦。", clean);
        }

        [Fact]
        public void LocalVoiceEnumerator_Runs_Safely_Without_Throwing()
        {
            List<string> voices = SpeechService.ListLocalVoices();
            Assert.NotNull(voices);
        }
    }
}

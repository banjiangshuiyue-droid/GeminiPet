using System;
using System.IO;
using GeminiPet.Core;
using Xunit;

namespace GeminiPet.Tests
{
    public class ConfigManagerTests
    {
        [Fact]
        public void Initializes_From_Example_Template_When_Missing()
        {
            string tempDir = Path.Combine(Path.GetTempPath(), "GeminiPetTest_" + Guid.NewGuid().ToString("N"));
            try
            {
                string cfgDir = Path.Combine(tempDir, "config");
                Directory.CreateDirectory(cfgDir);
                File.WriteAllText(Path.Combine(cfgDir, "ai_config.example.json"),
                    "{ \"provider\": \"openai\", \"model\": \"test-model\", \"maxTokens\": 777 }");

                using var mgr = new ConfigManager(tempDir, enableWatcher: false);

                Assert.True(File.Exists(Path.Combine(cfgDir, "ai_config.json")));
                Assert.Equal("openai", mgr.Ai.provider);
                Assert.Equal("test-model", mgr.Ai.model);
                Assert.Equal(777, mgr.Ai.maxTokens);
            }
            finally
            {
                try { Directory.Delete(tempDir, recursive: true); } catch { }
            }
        }
    }
}

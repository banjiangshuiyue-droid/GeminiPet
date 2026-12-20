using GeminiPet.Platform;
using Xunit;

namespace GeminiPet.Tests
{
    public class HotkeyManagerTests
    {
        [Theory]
        [InlineData("Alt+G", HotkeyManager.MOD_ALT, "Alt+G")]
        [InlineData("ctrl+shift+s", HotkeyManager.MOD_CONTROL | HotkeyManager.MOD_SHIFT, "Ctrl+Shift+S")]
        [InlineData("Alt + 1", HotkeyManager.MOD_ALT, "Alt+1")]
        public void TryParse_Valid_Hotkeys(string raw, uint expectedMod, string expectedDisplay)
        {
            bool ok = HotkeyManager.TryParse(raw, out HotkeySpec spec);
            Assert.True(ok);
            Assert.Equal(expectedMod, spec.Modifiers);
            Assert.Equal(expectedDisplay, spec.Display);
            Assert.True(spec.VirtualKey > 0);
        }

        [Theory]
        [InlineData("")]
        [InlineData("G")]
        [InlineData("Alt+")]
        [InlineData("Alt+G+S")]
        [InlineData("Ctrl+UnknownKey")]
        public void TryParse_Rejects_Invalid_Hotkeys(string raw)
        {
            Assert.False(HotkeyManager.TryParse(raw, out _));
        }
    }
}

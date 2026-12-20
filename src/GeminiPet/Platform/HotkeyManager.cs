using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Input;

namespace GeminiPet.Platform
{
    public readonly struct HotkeySpec
    {
        public uint Modifiers { get; init; }
        public uint VirtualKey { get; init; }
        public string Display { get; init; }
    }

    /// <summary>
    /// Parses human-readable hotkey strings (e.g. "Alt+G", "Ctrl+Shift+S") and manages Win32 global hotkeys.
    /// </summary>
    public sealed class HotkeyManager : IDisposable
    {
        public const int WM_HOTKEY = 0x0312;
        public const uint MOD_ALT = 0x0001;
        public const uint MOD_CONTROL = 0x0002;
        public const uint MOD_SHIFT = 0x0004;
        public const uint MOD_WIN = 0x0008;
        public const uint MOD_NOREPEAT = 0x4000;

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        private IntPtr _hwnd;
        private readonly Dictionary<int, Action> _handlers = new Dictionary<int, Action>();
        private readonly HashSet<int> _registeredIds = new HashSet<int>();

        public static bool TryParse(string? text, out HotkeySpec spec)
        {
            spec = default;
            if (string.IsNullOrWhiteSpace(text)) return false;

            string[] parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (parts.Length < 2) return false;

            uint mods = 0;
            Key key = Key.None;
            var modLabels = new List<string>();

            foreach (string raw in parts)
            {
                string token = raw.Trim();
                if (token.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) ||
                    token.Equals("Control", StringComparison.OrdinalIgnoreCase))
                {
                    if ((mods & MOD_CONTROL) == 0) { mods |= MOD_CONTROL; modLabels.Add("Ctrl"); }
                }
                else if (token.Equals("Alt", StringComparison.OrdinalIgnoreCase))
                {
                    if ((mods & MOD_ALT) == 0) { mods |= MOD_ALT; modLabels.Add("Alt"); }
                }
                else if (token.Equals("Shift", StringComparison.OrdinalIgnoreCase))
                {
                    if ((mods & MOD_SHIFT) == 0) { mods |= MOD_SHIFT; modLabels.Add("Shift"); }
                }
                else if (token.Equals("Win", StringComparison.OrdinalIgnoreCase) ||
                         token.Equals("Windows", StringComparison.OrdinalIgnoreCase))
                {
                    if ((mods & MOD_WIN) == 0) { mods |= MOD_WIN; modLabels.Add("Win"); }
                }
                else
                {
                    if (key != Key.None) return false; // multiple main keys
                    if (token.Length == 1 && char.IsDigit(token[0]))
                    {
                        token = "D" + token;
                    }
                    if (!Enum.TryParse(token, ignoreCase: true, out Key parsed) || parsed == Key.None)
                    {
                        return false;
                    }
                    key = parsed;
                }
            }

            if (mods == 0 || key == Key.None) return false;

            int vk = KeyInterop.VirtualKeyFromKey(key);
            if (vk <= 0) return false;

            string keyLabel = key.ToString();
            if (keyLabel.Length == 2 && keyLabel[0] == 'D' && char.IsDigit(keyLabel[1]))
            {
                keyLabel = keyLabel.Substring(1);
            }

            spec = new HotkeySpec
            {
                Modifiers = mods,
                VirtualKey = (uint)vk,
                Display = string.Join("+", modLabels) + "+" + keyLabel
            };
            return true;
        }

        public void Attach(IntPtr hwnd)
        {
            _hwnd = hwnd;
        }

        public bool Register(int id, string? hotkeyText, Action callback, out string normalizedDisplay)
        {
            normalizedDisplay = hotkeyText ?? "";
            Unregister(id);
            if (_hwnd == IntPtr.Zero) return false;
            if (!TryParse(hotkeyText, out HotkeySpec spec)) return false;

            normalizedDisplay = spec.Display;
            bool ok = RegisterHotKey(_hwnd, id, spec.Modifiers | MOD_NOREPEAT, spec.VirtualKey);
            if (ok)
            {
                _registeredIds.Add(id);
                _handlers[id] = callback;
            }
            return ok;
        }

        public void Unregister(int id)
        {
            if (_hwnd != IntPtr.Zero && _registeredIds.Contains(id))
            {
                try { UnregisterHotKey(_hwnd, id); } catch { }
            }
            _registeredIds.Remove(id);
            _handlers.Remove(id);
        }

        public bool HandleMessage(int msg, IntPtr wParam)
        {
            if (msg != WM_HOTKEY) return false;
            int id = wParam.ToInt32();
            if (_handlers.TryGetValue(id, out Action? cb))
            {
                cb();
                return true;
            }
            return false;
        }

        public void Dispose()
        {
            foreach (int id in new List<int>(_registeredIds))
            {
                Unregister(id);
            }
            _hwnd = IntPtr.Zero;
        }
    }
}

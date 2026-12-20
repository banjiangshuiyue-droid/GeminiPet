using System;
using System.Diagnostics;
using System.Windows;

namespace GeminiPet.Platform
{
    public static class QuickLauncher
    {
        public static bool LaunchTarget(string? rawTarget, out string? error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(rawTarget))
            {
                error = "快捷方式目标为空";
                return false;
            }
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(rawTarget.Trim());
                var psi = new ProcessStartInfo
                {
                    FileName = expanded,
                    UseShellExecute = true
                };
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static string? GetClipboardTextSafe()
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    string txt = Clipboard.GetText();
                    if (!string.IsNullOrWhiteSpace(txt)) return txt.Trim();
                }
            }
            catch { }
            return null;
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using Microsoft.Win32;

namespace GeminiPet.Core
{
    public static class AppPaths
    {
        /// <summary>
        /// Resolves the workspace root containing config/ and skins/.
        /// Works both for published exe in root dir and for `dotnet run` inside bin/Debug/net8.0-.../.
        /// </summary>
        public static string ResolveBaseDir()
        {
            string start = AppContext.BaseDirectory;
            DirectoryInfo? dir = new DirectoryInfo(start);
            for (int depth = 0; depth < 6 && dir != null; depth++)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "skins")) ||
                    Directory.Exists(Path.Combine(dir.FullName, "config")))
                {
                    return dir.FullName;
                }
                dir = dir.Parent;
            }
            return start;
        }
    }

    public class PetSettings
    {
        public string skin { get; set; } = "gemini-zipzippipe";
        public double height { get; set; } = 230;
        public double left { get; set; } = -1;
        public double top { get; set; } = -1;
        public bool topmost { get; set; } = true;
        public bool autoWalk { get; set; } = false;
        public bool windowSnap { get; set; } = true;
        public bool fullscreenHide { get; set; } = true;
        public bool perfRadar { get; set; } = true;
        public bool showPerfBadge { get; set; } = false;
        public bool audioReact { get; set; } = true;
        public bool autoStart { get; set; } = false;
        public bool batteryCare { get; set; } = true;

        // v3.0 extensible settings
        public string hotkeyAi { get; set; } = "Alt+G";
        public string hotkeySnip { get; set; } = "Alt+S";
        public bool enableEyeFollow { get; set; } = true;
        public bool enableBlink { get; set; } = true;
        public bool ttsEnabled { get; set; } = false;
        public string ttsProvider { get; set; } = "winrt";
        public string ttsVoice { get; set; } = "Yaoyao";
        public int ttsRate { get; set; } = 1;
        public int ttsVolume { get; set; } = 90;
        public string ttsBaseUrl { get; set; } = "";
        public string ttsApiKey { get; set; } = "";
        public string ttsModel { get; set; } = "tts-1";
        public int pomodoroMinutes { get; set; } = 25;
    }

    public class AiConfig
    {
        public string provider { get; set; } = "direct"; // "direct", "openai", or "gemini"
        public string directTarget { get; set; } = "";
        public string baseUrl { get; set; } = "https://api.openai.com/v1";
        public string apiKey { get; set; } = "";
        public string model { get; set; } = "gpt-4o-mini";
        public string geminiBaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
        public string geminiApiKey { get; set; } = "";
        public string geminiModel { get; set; } = "gemini-2.5-flash";
        public int maxTokens { get; set; } = 1024;
        public int memoryTurns { get; set; } = 6;
        public bool enableStreaming { get; set; } = true;
        public string systemPrompt { get; set; } =
            "你是住在用户桌面上的二次元桌面宠物 Gemini 娘，聪明可爱、语气亲切简洁。回答尽量控制在 2~4 句话以内，重点清晰。";
    }

    public class ShortcutItem
    {
        public string name { get; set; } = "";
        public string icon { get; set; } = "";
        public string target { get; set; } = "";
    }

    public class ShortcutsConfig
    {
        public List<ShortcutItem> items { get; set; } = new List<ShortcutItem>();
    }

    public class DialoguesConfig
    {
        public List<string> pat { get; set; } = new List<string> { "摸头充电中… 算力 +100%！✨" };
        public List<string> drag { get; set; } = new List<string> { "哇啊——被拎起来了！！" };
        public List<string> drop { get; set; } = new List<string> { "安全着陆！✨" };
        public List<string> sitWindow { get; set; } = new List<string> { "坐到窗口顶上监工咯！✨" };
        public List<string> peekSide { get; set; } = new List<string> { "我藏到屏幕边边偷看你哦～ 👀" };
        public List<string> wake { get; set; } = new List<string> { "唔嗯… 睡醒啦！✨" };
        public List<string> workHard { get; set; } = new List<string> { "CPU 满载中，我帮你盯着计算！🔥" };
        public List<string> workDone { get; set; } = new List<string> { "高负载计算好像完成啦，快去看看吧～ ✨" };
        public List<string> music { get; set; } = new List<string> { "这首歌节奏真不错～ ♪" };
    }

    public class ConfigManager : IDisposable
    {
        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "GeminiPet";

        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        private readonly string _configDir;
        private FileSystemWatcher? _watcher;
        private DateTime _lastReload = DateTime.MinValue;
        private DateTime _suppressWatchUntil = DateTime.MinValue;

        public PetSettings Settings { get; private set; } = new PetSettings();
        public AiConfig Ai { get; private set; } = new AiConfig();
        public ShortcutsConfig Shortcuts { get; private set; } = new ShortcutsConfig();
        public DialoguesConfig Dialogues { get; private set; } = new DialoguesConfig();

        public string ConfigDir => _configDir;

        public event Action? ConfigReloaded;

        public ConfigManager(string baseDir, bool enableWatcher = true)
        {
            _configDir = Path.Combine(baseDir, "config");
            Directory.CreateDirectory(_configDir);
            EnsureFromTemplate("ai_config.json", "ai_config.example.json");
            EnsureFromTemplate("settings.json", "settings.example.json");
            EnsureFromTemplate("shortcuts.json", "shortcuts.example.json");
            LoadAll();
            if (enableWatcher)
            {
                StartWatcher();
            }
        }

        private void EnsureFromTemplate(string targetFile, string templateFile)
        {
            string target = Path.Combine(_configDir, targetFile);
            string template = Path.Combine(_configDir, templateFile);
            if (!File.Exists(target) && File.Exists(template))
            {
                try { File.Copy(template, target, overwrite: false); } catch { }
            }
        }

        public void LoadAll()
        {
            Settings = LoadJson<PetSettings>("settings.json");
            Ai = LoadJson<AiConfig>("ai_config.json");
            Shortcuts = LoadJson<ShortcutsConfig>("shortcuts.json");
            Dialogues = LoadJson<DialoguesConfig>("dialogues.json");
            Settings.autoStart = GetAutoStartEnabled();
        }

        private T LoadJson<T>(string fileName) where T : new()
        {
            string p = Path.Combine(_configDir, fileName);
            if (!File.Exists(p)) return new T();
            try
            {
                string raw = File.ReadAllText(p, Encoding.UTF8);
                T? obj = JsonSerializer.Deserialize<T>(raw, JsonOptions);
                return obj ?? new T();
            }
            catch
            {
                return new T();
            }
        }

        private void SaveJson(string fileName, object obj)
        {
            try
            {
                _suppressWatchUntil = DateTime.UtcNow.AddMilliseconds(900);
                string p = Path.Combine(_configDir, fileName);
                string raw = JsonSerializer.Serialize(obj, JsonOptions);
                File.WriteAllText(p, raw, new UTF8Encoding(false));
            }
            catch { }
        }

        public void SaveSettings() => SaveJson("settings.json", Settings);
        public void SaveAi() => SaveJson("ai_config.json", Ai);
        public void SaveShortcuts() => SaveJson("shortcuts.json", Shortcuts);

        public bool GetAutoStartEnabled()
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegKey, false);
                if (key == null) return false;
                object? val = key.GetValue(RunValueName);
                return val != null && !string.IsNullOrEmpty(val.ToString());
            }
            catch
            {
                return false;
            }
        }

        public void SetAutoStart(bool enable, string exePath)
        {
            try
            {
                using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunRegKey, true);
                if (key == null) return;
                if (enable) key.SetValue(RunValueName, $"\"{exePath}\"");
                else if (key.GetValue(RunValueName) != null) key.DeleteValue(RunValueName, false);
                Settings.autoStart = enable;
                SaveSettings();
            }
            catch { }
        }

        public string PickLine(List<string>? list, Random rng, string fallback)
        {
            if (list == null || list.Count == 0) return fallback;
            return list[rng.Next(list.Count)];
        }

        private void StartWatcher()
        {
            try
            {
                _watcher = new FileSystemWatcher(_configDir, "*.json")
                {
                    NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName
                };
                _watcher.Changed += OnFileChanged;
                _watcher.Created += OnFileChanged;
                _watcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        private void OnFileChanged(object sender, FileSystemEventArgs e)
        {
            if (e.Name != null && e.Name.EndsWith(".example.json", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
            DateTime now = DateTime.UtcNow;
            if (now < _suppressWatchUntil || (now - _lastReload).TotalMilliseconds < 600) return;
            _lastReload = now;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(220);
                Ai = LoadJson<AiConfig>("ai_config.json");
                Shortcuts = LoadJson<ShortcutsConfig>("shortcuts.json");
                Dialogues = LoadJson<DialoguesConfig>("dialogues.json");
                ConfigReloaded?.Invoke();
            });
        }

        public void Dispose()
        {
            if (_watcher != null)
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Dispose();
                _watcher = null;
            }
        }
    }
}

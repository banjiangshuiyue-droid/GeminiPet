using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Media.Imaging;

namespace GeminiPet.Skins
{
    public sealed class PoseAnimationSpec
    {
        public List<string>? Frames { get; init; }
        public string? SpriteSheet { get; init; }
        public int Cols { get; init; } = 1;
        public int Rows { get; init; } = 1;
        public int FrameCount { get; init; }
        public double Fps { get; init; } = 6.0;
        public bool Loop { get; init; } = true;
    }

    public sealed class SkinManifest
    {
        public int schemaVersion { get; set; } = 1;
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public string author { get; set; } = "";
        public string icon { get; set; } = "icon.ico";
        // Values can be a simple string ("idle.png") in v1 OR an object ({ frames, spriteSheet, cols, rows, fps, loop }) in v2
        public Dictionary<string, JsonElement> poses { get; set; } = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
    }

    public sealed class PoseClip
    {
        public required BitmapSource[] Frames { get; init; }
        public double Fps { get; init; } = 6.0;
        public bool Loop { get; init; } = true;

        public bool IsAnimated => Frames.Length > 1;

        public BitmapSource GetFrame(double elapsedSeconds)
        {
            if (Frames.Length == 1 || Fps <= 0) return Frames[0];
            int idx = (int)Math.Floor(Math.Max(0, elapsedSeconds) * Fps);
            if (Loop) idx %= Frames.Length;
            else idx = Math.Min(idx, Frames.Length - 1);
            return Frames[idx];
        }
    }

    public sealed class LoadedSkin
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Folder { get; set; } = "";
        public string? IconPath { get; set; }
        public Dictionary<string, PoseClip> Clips { get; } = new Dictionary<string, PoseClip>(StringComparer.OrdinalIgnoreCase);

        public bool HasBlinkPose => Clips.ContainsKey("idle_blink");

        public PoseClip? GetClip(string poseName)
        {
            if (Clips.TryGetValue(poseName, out PoseClip? clip)) return clip;
            if (Clips.TryGetValue("idle", out clip)) return clip;
            foreach (var kv in Clips) return kv.Value;
            return null;
        }

        public BitmapSource? GetPoseFrame(string poseName, double elapsedSeconds = 0.0)
        {
            return GetClip(poseName)?.GetFrame(elapsedSeconds);
        }
    }

    /// <summary>
    /// Procedural natural blink scheduler (triggers 120ms blink every 3.2-6.5s with occasional double-blink).
    /// Gracefully returns false if current skin does not provide an `idle_blink` pose.
    /// </summary>
    public sealed class BlinkController
    {
        private double _nextBlinkAt = 3.8;
        private double _blinkUntil = -1.0;
        private bool _pendingDoubleBlink;

        public bool IsBlinking(double time, bool enabled, bool skinHasBlink, string state, Random rng)
        {
            if (!enabled || !skinHasBlink || (state != "idle" && state != "sit_edge"))
            {
                return false;
            }

            if (time < _blinkUntil)
            {
                return true;
            }

            if (time >= _nextBlinkAt)
            {
                _blinkUntil = time + 0.125;
                if (_pendingDoubleBlink)
                {
                    _pendingDoubleBlink = false;
                    _nextBlinkAt = time + 3.4 + rng.NextDouble() * 3.2;
                }
                else if (rng.NextDouble() < 0.22)
                {
                    _pendingDoubleBlink = true;
                    _nextBlinkAt = time + 0.24; // quick natural double blink
                }
                else
                {
                    _nextBlinkAt = time + 3.2 + rng.NextDouble() * 3.4;
                }
                return true;
            }

            return false;
        }
    }

    public sealed class SkinManager : IDisposable
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };

        private readonly string _skinsDir;
        private readonly string _fallbackAssetsDir;
        private FileSystemWatcher? _watcher;
        private DateTime _lastWatchEvent = DateTime.MinValue;

        public List<SkinManifest> AvailableSkins { get; } = new List<SkinManifest>();
        public LoadedSkin Current { get; private set; } = new LoadedSkin();

        public event Action? SkinsDirectoryChanged;

        public SkinManager(string baseDir, bool enableWatcher = true)
        {
            _skinsDir = Path.Combine(baseDir, "skins");
            _fallbackAssetsDir = Path.Combine(baseDir, "assets");
            Directory.CreateDirectory(_skinsDir);
            ScanSkins();
            if (enableWatcher) StartWatcher();
        }

        public static PoseAnimationSpec? ParsePoseElement(JsonElement el)
        {
            if (el.ValueKind == JsonValueKind.String)
            {
                string? file = el.GetString();
                if (string.IsNullOrWhiteSpace(file)) return null;
                return new PoseAnimationSpec { Frames = new List<string> { file.Trim() }, Fps = 0, Loop = false };
            }

            if (el.ValueKind == JsonValueKind.Object)
            {
                List<string>? frames = null;
                if (el.TryGetProperty("frames", out JsonElement fEl) && fEl.ValueKind == JsonValueKind.Array)
                {
                    frames = new List<string>();
                    foreach (JsonElement item in fEl.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.String)
                        {
                            string? s = item.GetString();
                            if (!string.IsNullOrWhiteSpace(s)) frames.Add(s.Trim());
                        }
                    }
                }

                string? sheet = null;
                if (el.TryGetProperty("spriteSheet", out JsonElement sEl) && sEl.ValueKind == JsonValueKind.String)
                {
                    sheet = sEl.GetString()?.Trim();
                }

                int cols = el.TryGetProperty("cols", out JsonElement cEl) && cEl.TryGetInt32(out int cVal) ? Math.Max(1, cVal) : 1;
                int rows = el.TryGetProperty("rows", out JsonElement rEl) && rEl.TryGetInt32(out int rVal) ? Math.Max(1, rVal) : 1;
                int count = el.TryGetProperty("frameCount", out JsonElement fcEl) && fcEl.TryGetInt32(out int fcVal) ? Math.Max(0, fcVal) : 0;
                double fps = el.TryGetProperty("fps", out JsonElement fpsEl) && fpsEl.TryGetDouble(out double fpsVal) ? Math.Clamp(fpsVal, 0.5, 30.0) : 6.0;
                bool loop = !el.TryGetProperty("loop", out JsonElement lEl) || lEl.ValueKind != JsonValueKind.False;

                if ((frames != null && frames.Count > 0) || !string.IsNullOrWhiteSpace(sheet))
                {
                    return new PoseAnimationSpec
                    {
                        Frames = frames,
                        SpriteSheet = sheet,
                        Cols = cols,
                        Rows = rows,
                        FrameCount = count,
                        Fps = fps,
                        Loop = loop
                    };
                }
            }

            return null;
        }

        public void ScanSkins()
        {
            AvailableSkins.Clear();
            if (!Directory.Exists(_skinsDir)) return;
            foreach (string dir in Directory.GetDirectories(_skinsDir))
            {
                string id = Path.GetFileName(dir);
                string manifestPath = Path.Combine(dir, "skin.json");
                SkinManifest? m = null;
                if (File.Exists(manifestPath))
                {
                    try
                    {
                        m = JsonSerializer.Deserialize<SkinManifest>(File.ReadAllText(manifestPath, Encoding.UTF8), JsonOptions);
                    }
                    catch { }
                }
                m ??= new SkinManifest();
                if (string.IsNullOrEmpty(m.id)) m.id = id;
                if (string.IsNullOrEmpty(m.name)) m.name = id;
                AvailableSkins.Add(m);
            }
        }

        public LoadedSkin LoadSkin(string? skinId)
        {
            ScanSkins();
            string resolvedId = string.IsNullOrEmpty(skinId) ? "gemini-zipzippipe" : skinId;
            string folder = Path.Combine(_skinsDir, resolvedId);
            if (!Directory.Exists(folder) && AvailableSkins.Count > 0)
            {
                resolvedId = AvailableSkins[0].id;
                folder = Path.Combine(_skinsDir, resolvedId);
            }

            var loaded = new LoadedSkin
            {
                Id = resolvedId,
                Name = resolvedId,
                Folder = folder
            };

            SkinManifest? manifest = null;
            string manifestPath = Path.Combine(folder, "skin.json");
            if (File.Exists(manifestPath))
            {
                try
                {
                    manifest = JsonSerializer.Deserialize<SkinManifest>(File.ReadAllText(manifestPath, Encoding.UTF8), JsonOptions);
                }
                catch { }
            }
            if (manifest != null && !string.IsNullOrEmpty(manifest.name))
            {
                loaded.Name = manifest.name;
            }

            var poseKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "idle", "idle_blink", "happy", "drag", "sleep",
                "sit_edge", "peek_side", "walk_1", "walk_2",
                "back_view", "work_hard", "music_vibe", "think_ai"
            };
            if (manifest?.poses != null)
            {
                foreach (string k in manifest.poses.Keys) poseKeys.Add(k);
            }

            foreach (string pose in poseKeys)
            {
                PoseClip? clip = null;
                if (manifest?.poses != null && manifest.poses.TryGetValue(pose, out JsonElement poseEl))
                {
                    PoseAnimationSpec? spec = ParsePoseElement(poseEl);
                    if (spec != null)
                    {
                        clip = LoadClipFromSpec(folder, spec);
                    }
                }

                if (clip == null)
                {
                    string? defaultPath = ResolveAssetPath(folder, pose + ".png");
                    if (defaultPath != null)
                    {
                        BitmapSource? bmp = LoadBitmap(defaultPath, decodeHeight: 380);
                        if (bmp != null)
                        {
                            clip = new PoseClip { Frames = new[] { bmp }, Fps = 0, Loop = false };
                        }
                    }
                }

                if (clip != null)
                {
                    loaded.Clips[pose] = clip;
                }
            }

            string ico = !string.IsNullOrEmpty(manifest?.icon) ? manifest.icon : "icon.ico";
            string? icoFull = ResolveAssetPath(folder, ico) ?? ResolveAssetPath(folder, "GeminiPet.ico");
            if (icoFull != null) loaded.IconPath = icoFull;

            Current = loaded;
            return loaded;
        }

        private PoseClip? LoadClipFromSpec(string folder, PoseAnimationSpec spec)
        {
            // 1. SpriteSheet slicing
            if (!string.IsNullOrWhiteSpace(spec.SpriteSheet))
            {
                string? sheetPath = ResolveAssetPath(folder, spec.SpriteSheet);
                if (sheetPath == null) return null;

                BitmapSource? sheet = LoadBitmap(sheetPath, decodeHeight: 0);
                if (sheet == null) return null;

                int cols = Math.Max(1, spec.Cols);
                int rows = Math.Max(1, spec.Rows);
                int cellW = sheet.PixelWidth / cols;
                int cellH = sheet.PixelHeight / rows;
                if (cellW <= 0 || cellH <= 0) return null;

                int total = spec.FrameCount > 0 ? Math.Min(spec.FrameCount, cols * rows) : cols * rows;
                var frames = new List<BitmapSource>(total);
                for (int i = 0; i < total; i++)
                {
                    int col = i % cols;
                    int row = i / cols;
                    var crop = new CroppedBitmap(sheet, new Int32Rect(col * cellW, row * cellH, cellW, cellH));
                    crop.Freeze();
                    frames.Add(crop);
                }
                if (frames.Count == 0) return null;
                return new PoseClip { Frames = frames.ToArray(), Fps = spec.Fps, Loop = spec.Loop };
            }

            // 2. Frame file list
            if (spec.Frames is { Count: > 0 })
            {
                var frames = new List<BitmapSource>(spec.Frames.Count);
                foreach (string f in spec.Frames)
                {
                    string? path = ResolveAssetPath(folder, f);
                    if (path == null) continue;
                    BitmapSource? bmp = LoadBitmap(path, decodeHeight: 380);
                    if (bmp != null) frames.Add(bmp);
                }
                if (frames.Count == 0) return null;
                return new PoseClip { Frames = frames.ToArray(), Fps = spec.Fps, Loop = spec.Loop };
            }

            return null;
        }

        private string? ResolveAssetPath(string folder, string fileName)
        {
            string full = Path.Combine(folder, fileName);
            if (File.Exists(full)) return full;
            string fallback = Path.Combine(_fallbackAssetsDir, fileName);
            return File.Exists(fallback) ? fallback : null;
        }

        private static BitmapImage? LoadBitmap(string path, int decodeHeight)
        {
            try
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.UriSource = new Uri(path, UriKind.Absolute);
                if (decodeHeight > 0) bmp.DecodePixelHeight = decodeHeight;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();
                return bmp;
            }
            catch
            {
                return null;
            }
        }

        private void StartWatcher()
        {
            try
            {
                _watcher = new FileSystemWatcher(_skinsDir)
                {
                    IncludeSubdirectories = true,
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                };
                _watcher.Changed += OnSkinsChanged;
                _watcher.Created += OnSkinsChanged;
                _watcher.Deleted += OnSkinsChanged;
                _watcher.Renamed += OnSkinsChanged;
                _watcher.EnableRaisingEvents = true;
            }
            catch { }
        }

        private void OnSkinsChanged(object sender, FileSystemEventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastWatchEvent).TotalMilliseconds < 900) return;
            _lastWatchEvent = now;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(300);
                SkinsDirectoryChanged?.Invoke();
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

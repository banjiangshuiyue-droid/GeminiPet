using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GeminiPet.AI;
using GeminiPet.Core;
using GeminiPet.Platform;
using GeminiPet.Skins;
using GeminiPet.Speech;
using Forms = System.Windows.Forms;
using IOPath = System.IO.Path;
using WpfPath = System.Windows.Shapes.Path;

namespace GeminiPet.UI
{
    public class SparkleParticle
    {
        public required UIElement Element { get; init; }
        public double X { get; set; }
        public double Y { get; set; }
        public double Vx { get; set; }
        public double Vy { get; set; }
        public double Life { get; set; }
        public double MaxLife { get; init; }
    }

    public class PetWindow : Window
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int HOTKEY_ID_AI = 9001;
        private const int HOTKEY_ID_SNIP = 9002;

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern int SetWindowLong(IntPtr hWnd, int nIndex, int dwNewLong);

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out WinPoint lpPoint);

        private readonly string _baseDir;
        private readonly string _exePath;
        private readonly ConfigManager _cfg;
        private readonly SkinManager _skins;
        private readonly PerfMonitor _perf;
        private readonly AudioReactor _audio;
        private readonly AiChatClient _ai;
        private readonly SpeechService _speech;
        private readonly ConversationMemory _memory;
        private readonly PetStateMachine _stateMachine;
        private readonly PetPhysicsEngine _physics;
        private readonly HotkeyManager _hotkeys;
        private readonly BlinkController _blink = new BlinkController();
        private WindowSnapper? _snapper;
        private TrayManager? _tray;
        private HwndSource? _hwndSource;
        private CancellationTokenSource? _aiCts;
        private double _dpiX = 1.0, _dpiY = 1.0;

        // UI Elements
        private Canvas _root = null!;
        private Canvas _fxCanvas = null!;
        private Grid _charContainer = null!;
        private Border _dropHalo = null!;
        private Image _charImage = null!;
        private ScaleTransform _charScale = null!;
        private RotateTransform _charRotate = null!;
        private TranslateTransform _charTranslate = null!;

        private BubbleView _bubble = null!;
        private AiInputDrawer _aiDrawer = null!;
        private Border _perfBadge = null!;
        private TextBlock _perfBadgeText = null!;
        private Border _actionBar = null!;

        // Adaptive FPS Timers (60 FPS active / 20 FPS calm idle / 0 FPS fullscreen hidden)
        private readonly DispatcherTimer _frameTimer;
        private readonly DispatcherTimer _slowTimer;
        private readonly DispatcherTimer _pomodoroTimer;
        private bool _isHighFps = true;
        private DateTime _lastFrameUtc = DateTime.UtcNow;

        // Context Menu Items
        private MenuItem _ctxTopmost = null!;
        private MenuItem _ctxWalk = null!;
        private MenuItem _ctxSnap = null!;
        private MenuItem _ctxPerf = null!;
        private MenuItem _ctxPerfBadge = null!;
        private MenuItem _ctxAudio = null!;
        private MenuItem _ctxClickThrough = null!;
        private MenuItem _ctxPomodoro = null!;
        private MenuItem _ctxSkinMenu = null!;
        private MenuItem _ctxAiItem = null!;
        private MenuItem _ctxSnipItem = null!;

        private readonly Random _rng = new Random();
        private readonly List<SparkleParticle> _particles = new List<SparkleParticle>();

        // Runtime State
        private double _petHeight = 230.0;
        private bool _clickThrough;
        private bool _hiddenForFullscreen;
        private int _walkDir = -1;
        private double _time;
        private double _stateElapsed;
        private double _bubbleUntil;
        private double _lastInteractTime;
        private double _lastZzzTime;
        private double _lastNoteTime;
        private double _hoverSeconds;
        private bool _actionBarPinned;
        private bool _aiBusy;
        private bool _wasHighLoad;
        private bool _wasMusic;
        private int _viewingHistoryIndex = -1;
        private int _patComboCount;
        private DateTime _lastPatComboUtc = DateTime.MinValue;
        private BitmapSource? _currentDisplayedFrame;

        // Battery & late-night care
        private bool _batteryInit;
        private bool _wasPluggedIn = true;
        private bool _warnedLowBattery;
        private int _lateNightNotifiedDay = -1;

        // Docking & Dragging
        private IntPtr _dockedHwnd = IntPtr.Zero;
        private double _dockOffsetX;
        private int _peekEdge;
        private bool _mouseDown;
        private bool _isDragging;
        private Point _downScreen;
        private double _winStartLeft;
        private double _winStartTop;
        private double _lastMouseX;
        private DateTime _lastClickTime = DateTime.MinValue;

        // Pomodoro
        private bool _pomodoroActive;
        private int _pomodoroActiveMinutes = 25;
        private DateTime _pomodoroEnd;

        public PetWindow()
        {
            _baseDir = AppPaths.ResolveBaseDir();
            _exePath = Process.GetCurrentProcess().MainModule?.FileName
                ?? IOPath.Combine(_baseDir, "GeminiPet.exe");

            _cfg = new ConfigManager(_baseDir);
            _skins = new SkinManager(_baseDir);
            _perf = new PerfMonitor();
            _audio = new AudioReactor();
            _ai = new AiChatClient();
            _speech = new SpeechService(Dispatcher);
            _memory = new ConversationMemory();
            _stateMachine = new PetStateMachine();
            _physics = new PetPhysicsEngine();
            _hotkeys = new HotkeyManager();

            _skins.LoadSkin(_cfg.Settings.skin);

            Title = "Gemini 娘桌面宠物";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            Topmost = _cfg.Settings.topmost;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            AllowDrop = true;
            DragEnter += OnPetDragEnter;
            DragLeave += OnPetDragLeave;
            Drop += OnPetDrop;

            BuildUI();
            BuildContextMenu();
            InitTray();
            RestorePositionAndSize();

            _stateMachine.StateChanged += state =>
            {
                _stateElapsed = 0.0;
                ApplyCurrentPoseFrame(state);
            };
            _stateMachine.FellAsleep += () => ShowSimpleBubble("有点困了… 我先打个盹哦 💤", 3.2);

            _skins.SkinsDirectoryChanged += () =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    _skins.LoadSkin(_cfg.Settings.skin);
                    RebuildSkinMenu();
                    ApplyCurrentPoseFrame(_stateMachine.CurrentState);
                });
            };

            _perf.HeavyTaskCompleted += () =>
            {
                Dispatcher.BeginInvoke(() =>
                {
                    if (!_cfg.Settings.perfRadar) return;
                    _stateMachine.TriggerHappy(_time, 4.5);
                    _physics.ImpulseBounce(-8.5);
                    ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.workDone, _rng, "高负载计算完成啦！✨"), 6.0);
                    SpawnStarBurst(12);
                });
            };

            _cfg.ConfigReloaded += () =>
            {
                Dispatcher.BeginInvoke(() => ShowSimpleBubble("配置已热加载生效～ ✨", 2.2));
            };

            SourceInitialized += OnSourceInitialized;
            DpiChanged += OnWindowDpiChanged;
            Closing += (_, _) => Cleanup();

            _frameTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _frameTimer.Tick += OnFrameTick;
            _frameTimer.Start();

            _slowTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            _slowTimer.Tick += OnSlowTick;
            _slowTimer.Start();

            _pomodoroTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _pomodoroTimer.Tick += OnPomodoroTick;

            ShowSimpleBubble(GetTimeGreeting(), 4.8);
            SpawnStarBurst(6);
        }

        private string GetTimeGreeting()
        {
            int h = DateTime.Now.Hour;
            string hkAi = _cfg.Settings.hotkeyAi;
            string hkSnip = _cfg.Settings.hotkeySnip;
            if (h >= 5 && h < 11) return $"早安！元气满满的新一天，{hkAi} 问答 · {hkSnip} 截图提问哦～ ✨";
            if (h >= 11 && h < 14) return "中午好呀！忙完记得按时吃午饭哦～ ✦";
            if (h >= 14 && h < 19) return $"下午好！Gemini 娘省电模式已就绪，{hkSnip} 可随时截图提问～ ✨";
            if (h >= 19 && h < 23) return "晚上好！雨夜配代码，我在旁边乖乖陪着你～ ✦";
            return "夜深啦，还在努力吗？记得保护眼睛早点休息哦～ 🌙";
        }

        private void BuildUI()
        {
            _root = new Canvas { Background = Brushes.Transparent };
            Content = _root;

            _fxCanvas = new Canvas { IsHitTestVisible = false };
            _root.Children.Add(_fxCanvas);

            // 1. Markdown & Streaming Speech Bubble
            _bubble = new BubbleView();
            _bubble.CloseRequested += () => { _speech.Stop(); DismissBubble(); };
            _bubble.StopRequested += CancelAiGeneration;
            _bubble.SpeakRequested += text =>
            {
                if (_speech.IsSpeaking) _speech.Stop();
                else _ = _speech.SpeakAsync(_cfg.Settings, text);
            };
            _speech.SpeakingChanged += speaking => _bubble.SetSpeakingVisual(speaking);
            _bubble.ClearContextRequested += () =>
            {
                _memory.ClearContext();
                ShowSimpleBubble("已清空多轮对话记忆，我们开始新话题吧～ ✨", 2.6);
            };
            _bubble.HistoryStepRequested += step => NavigateReplyHistory(step);
            _root.Children.Add(_bubble.RootElement);

            // 2. Character Container
            _charContainer = new Grid { Cursor = Cursors.Hand, Background = Brushes.Transparent };
            _dropHalo = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromArgb(215, 180, 133, 255)),
                Background = new SolidColorBrush(Color.FromArgb(42, 154, 247, 255)),
                BorderThickness = new Thickness(2.2),
                CornerRadius = new CornerRadius(24),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false
            };
            _charContainer.Children.Add(_dropHalo);

            _charImage = new Image
            {
                Source = _skins.Current.GetPoseFrame("idle"),
                Stretch = Stretch.Uniform
            };
            _currentDisplayedFrame = _charImage.Source as BitmapSource;
            RenderOptions.SetBitmapScalingMode(_charImage, BitmapScalingMode.HighQuality);

            _charScale = new ScaleTransform(1.0, 1.0);
            _charRotate = new RotateTransform(0.0);
            _charTranslate = new TranslateTransform(0.0, 0.0);
            var tg = new TransformGroup();
            tg.Children.Add(_charScale);
            tg.Children.Add(_charRotate);
            tg.Children.Add(_charTranslate);
            _charImage.RenderTransform = tg;
            _charImage.RenderTransformOrigin = new Point(0.5, 0.5);

            _charContainer.Children.Add(_charImage);
            _charContainer.MouseLeftButtonDown += OnCharMouseDown;
            _charContainer.MouseMove += OnCharMouseMove;
            _charContainer.MouseLeftButtonUp += OnCharMouseUp;
            _charContainer.MouseDown += OnCharAuxMouseDown;
            _root.Children.Add(_charContainer);

            // 3. Mini Floating Action Capsule
            _actionBar = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(234, 18, 22, 54)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(185, 154, 247, 255)),
                BorderThickness = new Thickness(1.1),
                CornerRadius = new CornerRadius(16),
                Padding = new Thickness(6, 3, 6, 3),
                Opacity = 0,
                IsHitTestVisible = false
            };
            var barStack = new StackPanel { Orientation = Orientation.Horizontal };
            barStack.Children.Add(MakeCapsuleBtn("💬", $"问 AI / 直达 Gemini ({_cfg.Settings.hotkeyAi})", () => OpenAiDrawer()));
            barStack.Children.Add(MakeCapsuleBtn("📷", $"框选屏幕截图提问 ({_cfg.Settings.hotkeySnip})", () => _ = StartScreenSnipAsync()));
            barStack.Children.Add(MakeCapsuleBtn("📋", "翻译/解释剪贴板文字", () => _ = ExplainClipboardAsync()));
            barStack.Children.Add(MakeCapsuleBtn("🚀", "快捷启动菜单", ShowQuickLauncherMenu));
            barStack.Children.Add(MakeCapsuleBtn("🍅", "番茄专注钟（可在设置调 15/25/45 分钟）", () => TogglePomodoro()));
            barStack.Children.Add(MakeCapsuleBtn("⚙", "桌宠设置中心", OpenSettingsDialog));
            _actionBar.Child = barStack;
            _root.Children.Add(_actionBar);

            // 4. Inline AI Input Drawer (with screenshot / file drop preview & Ctrl+V image paste)
            _aiDrawer = new AiInputDrawer();
            _aiDrawer.Submitted += (prompt, imageAtt, textAtt) =>
            {
                string finalPrompt = prompt;
                if (textAtt != null)
                {
                    string prefix = string.IsNullOrWhiteSpace(finalPrompt)
                        ? "请用简洁清晰的中文帮我总结并分析下面这个文件："
                        : finalPrompt;
                    string truncNote = textAtt.Truncated ? "（文件较长，已截取前 8000 字）" : "";
                    finalPrompt = $"{prefix}\n\n【文件：{textAtt.FileName}{truncNote}】\n```\n{textAtt.Content}\n```";
                }
                else if (string.IsNullOrWhiteSpace(finalPrompt) && imageAtt != null)
                {
                    finalPrompt = "请用简洁清晰的中文帮我识别并解答这张图片里的内容（如果是报错信息请说明原因和解决办法，如果是公式/外文/图表请简明讲解重点）。";
                }
                _ = RunAiQueryAsync(finalPrompt, imageAtt?.JpegBytes, imageAtt?.PreviewBitmap);
            };
            _root.Children.Add(_aiDrawer.RootElement);

            // 5. Optional CPU / RAM Mini Badge
            _perfBadge = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(210, 15, 19, 48)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(140, 126, 224, 255)),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 2, 8, 2),
                IsHitTestVisible = false,
                Visibility = _cfg.Settings.showPerfBadge ? Visibility.Visible : Visibility.Collapsed
            };
            _perfBadgeText = new TextBlock
            {
                Text = "CPU --% · RAM --%",
                Foreground = new SolidColorBrush(Color.FromRgb(185, 228, 255)),
                FontFamily = new FontFamily("Consolas, Segoe UI"),
                FontSize = 10.5
            };
            _perfBadge.Child = _perfBadgeText;
            _root.Children.Add(_perfBadge);
        }

        private Button MakeCapsuleBtn(string icon, string tooltip, Action onClick)
        {
            var btn = new Button
            {
                Content = icon,
                ToolTip = tooltip,
                Width = 26,
                Height = 26,
                Margin = new Thickness(1.5, 0, 1.5, 0),
                Background = Brushes.Transparent,
                Foreground = new SolidColorBrush(Color.FromRgb(236, 232, 255)),
                BorderThickness = new Thickness(0),
                FontSize = 13.5,
                Cursor = Cursors.Hand
            };
            btn.Click += (_, _) =>
            {
                _lastInteractTime = _time;
                _actionBarPinned = false;
                onClick();
            };
            return btn;
        }

        private void ApplyPetSize(double petHeight)
        {
            _petHeight = petHeight;
            double charW = Math.Round(petHeight * 0.862);
            double padX = 56;
            double topSpace = 225;
            double bottomSpace = 112;

            Width = Math.Max(316, charW + padX * 2);
            Height = topSpace + petHeight + bottomSpace;
            _root.Width = Width;
            _root.Height = Height;
            _fxCanvas.Width = Width;
            _fxCanvas.Height = Height;

            _charContainer.Width = charW;
            _charContainer.Height = petHeight;
            Canvas.SetLeft(_charContainer, (Width - charW) / 2.0);
            Canvas.SetTop(_charContainer, topSpace);

            _actionBar.Measure(new Size(280, 40));
            Canvas.SetLeft(_actionBar, (Width - _actionBar.DesiredSize.Width) / 2.0);
            Canvas.SetTop(_actionBar, topSpace + petHeight + 4);

            Canvas.SetLeft(_aiDrawer.RootElement, (Width - _aiDrawer.RootElement.Width) / 2.0);
            Canvas.SetTop(_aiDrawer.RootElement, topSpace + petHeight + 4);

            _perfBadge.Measure(new Size(200, 30));
            Canvas.SetLeft(_perfBadge, (Width - _perfBadge.DesiredSize.Width) / 2.0);
            Canvas.SetTop(_perfBadge, topSpace + petHeight + 56);

            PositionBubble();
        }

        private void PositionBubble()
        {
            _bubble.RootElement.Measure(new Size(296, 230));
            double bw = Math.Min(296, _bubble.RootElement.DesiredSize.Width);
            double bh = Math.Min(215, _bubble.RootElement.DesiredSize.Height);
            double topSpace = Canvas.GetTop(_charContainer);
            Canvas.SetLeft(_bubble.RootElement, (Width - bw) / 2.0);
            Canvas.SetTop(_bubble.RootElement, Math.Max(4, topSpace - bh - 6));
        }

        private void ShowSimpleBubble(string text, double seconds)
        {
            _bubble.ShowSimple(text);
            PositionBubble();
            _bubbleUntil = _time + seconds;
        }

        private void DismissBubble()
        {
            _bubbleUntil = _time - 1.0;
            _bubble.RootElement.Opacity = 0;
            _bubble.RootElement.IsHitTestVisible = false;
        }

        private void NavigateReplyHistory(int step)
        {
            if (_memory.ReplyHistoryCount == 0) return;
            int target = Math.Clamp(_viewingHistoryIndex + step, 0, _memory.ReplyHistoryCount - 1);
            BubbleHistoryItem? item = _memory.GetReplyAt(target);
            if (item == null) return;
            _viewingHistoryIndex = target;
            _bubble.ShowMarkdownReply(item.ReplyMarkdown, _memory.TurnPairCount, _viewingHistoryIndex, _memory.ReplyHistoryCount);
            PositionBubble();
            _bubbleUntil = _time + 15.0;
        }

        private void OpenAiDrawer(PendingImageAttachment? attachment = null, PendingTextAttachment? textAttachment = null)
        {
            _actionBar.Opacity = 0;
            _actionBar.IsHitTestVisible = false;
            Activate();
            _aiDrawer.Open(attachment, textAttachment);

            if (textAttachment != null)
            {
                ShowSimpleBubble($"收到文件「{textAttachment.FileName}」！点快捷按钮或输入问题吧～ 📄✨", 6.0);
            }
            else if (attachment != null)
            {
                ShowSimpleBubble("图片已就绪！直接回车智能识别，或补充你的问题再回车哦～ 📷✨", 6.0);
            }
            else
            {
                string ctxTip = _memory.TurnPairCount > 0 ? $"（已记住最近 {_memory.TurnPairCount} 轮对话）" : "";
                string modeHint = _ai.IsApiConfigured(_cfg.Ai)
                    ? $"输入问题按回车即可流式回复{ctxTip} · 可拖文件或 Ctrl+V 贴图"
                    : "免 API 直达模式：输入问题或拖入图片/文件，回车自动复制并打开 Gemini ✨";
                ShowSimpleBubble(modeHint, 4.8);
            }
        }

        private void OnPetDragEnter(object sender, DragEventArgs e)
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
            {
                e.Effects = DragDropEffects.Copy;
                _dropHalo.Visibility = Visibility.Visible;
                _stateMachine.TriggerHappy(_time, 1.5);
                ShowSimpleBubble("松手就能把文件投喂给我分析哦～ ✨", 2.5);
            }
            else
            {
                e.Effects = DragDropEffects.None;
            }
            e.Handled = true;
        }

        private void OnPetDragLeave(object sender, DragEventArgs e)
        {
            _dropHalo.Visibility = Visibility.Collapsed;
        }

        private void OnPetDrop(object sender, DragEventArgs e)
        {
            _dropHalo.Visibility = Visibility.Collapsed;
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files || files.Length == 0) return;

            _lastInteractTime = _time;
            DroppedFilePayload payload = FileDropHandler.LoadFile(files[0]);
            if (payload.Kind == DroppedFileKind.Unsupported)
            {
                ShowSimpleBubble(payload.ErrorMessage ?? "暂不支持这个文件类型哦～", 3.6);
                return;
            }

            _stateMachine.TriggerHappy(_time, 2.4);
            _physics.ImpulseBounce(-6.5);
            SpawnStarBurst(8);

            if (payload.Kind == DroppedFileKind.Image && payload.JpegBytes != null && payload.PreviewBitmap != null)
            {
                OpenAiDrawer(attachment: new PendingImageAttachment
                {
                    JpegBytes = payload.JpegBytes,
                    PreviewBitmap = payload.PreviewBitmap,
                    Label = $"🖼️ {payload.FileName} ({FileDropHandler.FormatSize(payload.FileSizeBytes)})"
                });
            }
            else if (payload.Kind == DroppedFileKind.Text && payload.TextContent != null)
            {
                OpenAiDrawer(textAttachment: new PendingTextAttachment
                {
                    FileName = payload.FileName,
                    Content = payload.TextContent,
                    Truncated = payload.TextTruncated,
                    DisplayLabel = $"📄 {payload.FileName} ({FileDropHandler.FormatSize(payload.FileSizeBytes)})" + (payload.TextTruncated ? " · 已截取" : "")
                });
            }
        }

        private void CancelAiGeneration()
        {
            try { _aiCts?.Cancel(); } catch { }
        }

        private async Task ExplainClipboardAsync()
        {
            if (_aiBusy) return;
            string? clip = QuickLauncher.GetClipboardTextSafe();
            if (string.IsNullOrEmpty(clip))
            {
                ShowSimpleBubble("剪贴板里现在没有文字哦，先复制一段内容再点我吧～ 📋", 3.2);
                return;
            }
            if (clip.Length > 2200) clip = clip.Substring(0, 2200) + "...";
            string prompt = "请用简洁中文帮我翻译或解释下面这段内容（如果是英文则翻译，如果是报错或代码则简明解释原因和解决办法）：\n" + clip;
            await RunAiQueryAsync(prompt, null, null);
        }

        private async Task StartScreenSnipAsync()
        {
            if (_aiBusy) return;
            _actionBarPinned = false;
            _actionBar.Opacity = 0;
            _actionBar.IsHitTestVisible = false;
            if (_aiDrawer.IsOpen) _aiDrawer.Close();

            double prevOp = Opacity;
            Opacity = 0;
            await Task.Delay(120);

            SnipResult? snip = null;
            try
            {
                var snipper = new ScreenSnipperWindow();
                if (snipper.ShowDialog() == true)
                {
                    snip = snipper.Result;
                }
            }
            catch { }
            finally
            {
                Opacity = prevOp;
            }

            if (snip == null || snip.JpegBytes.Length == 0 || snip.PreviewBitmap == null) return;

            // Open drawer with thumbnail preview so user can either press Enter immediately or type a custom question!
            OpenAiDrawer(new PendingImageAttachment
            {
                JpegBytes = snip.JpegBytes,
                PreviewBitmap = snip.PreviewBitmap,
                Label = $"📷 截图 {snip.PixelWidth}×{snip.PixelHeight} · 回车识别或补充问题"
            });
        }

        private async Task RunAiQueryAsync(string prompt, byte[]? jpegBytes, BitmapSource? previewBmp)
        {
            _lastInteractTime = _time;

            // Zero-API Direct Mode fallback
            if (_ai.IsDirectMode(_cfg.Ai) || !_ai.IsApiConfigured(_cfg.Ai))
            {
                try
                {
                    if (previewBmp != null) Clipboard.SetImage(previewBmp);
                    else Clipboard.SetText(prompt);
                }
                catch { }
                _ai.OpenDirectTarget(_cfg.Ai);
                _stateMachine.TriggerHappy(_time, 2.8);
                string tip = previewBmp != null
                    ? "截图已复制到剪贴板并为你打开 Gemini 啦，直接 Ctrl+V 发送即可！📷✨"
                    : "问题已复制到剪贴板并为你打开 Gemini 啦，直接 Ctrl+V 回车即可！✨";
                ShowSimpleBubble(tip, 4.5);
                SpawnStarBurst(7);
                return;
            }

            if (_aiBusy) return;
            _speech.Stop();
            _aiBusy = true;
            _aiCts?.Dispose();
            _aiCts = new CancellationTokenSource();
            CancellationToken ct = _aiCts.Token;

            _stateMachine.ForceState("think_ai");
            string initTitle = jpegBytes != null ? "✦ 正在看截图…" : "✦ 思考中…";
            _bubble.BeginStreaming(initTitle, jpegBytes != null ? "正在仔细分析你的图片哦… 📷✨" : "让我想想哦… ✨");
            PositionBubble();
            _bubbleUntil = _time + 120.0;
            SpawnStarBurst(4);

            IReadOnlyList<ChatTurn> history = _memory.GetContextSnapshot(_cfg.Ai.memoryTurns);
            var streamBuffer = new StringBuilder();
            DateTime lastUiFlush = DateTime.MinValue;

            void FlushStreamingUi(string? titleOverride = null)
            {
                DateTime now = DateTime.UtcNow;
                if (titleOverride == null && (now - lastUiFlush).TotalMilliseconds < 75) return;
                lastUiFlush = now;
                string snapshot = streamBuffer.ToString();
                Dispatcher.BeginInvoke(() =>
                {
                    if (!_aiBusy) return;
                    _bubble.UpdateStreamingText(snapshot, titleOverride);
                    PositionBubble();
                    _bubbleUntil = _time + 60.0;
                });
            }

            AiStreamResult result = await _ai.AskStreamAsync(
                _cfg.Ai,
                history,
                prompt,
                jpegBytes,
                onDelta: delta =>
                {
                    streamBuffer.Append(delta);
                    FlushStreamingUi();
                },
                onReasoningChanged: isThinking =>
                {
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (!_aiBusy) return;
                        if (isThinking)
                        {
                            _bubble.UpdateStreamingText("正在深度思考推理中… ✨", "✦ 深度思考中…");
                            PositionBubble();
                        }
                        else
                        {
                            _bubble.UpdateStreamingText(streamBuffer.ToString(), "✦ Gemini 娘 · 回复中");
                            PositionBubble();
                        }
                    });
                },
                ct: ct);

            _aiBusy = false;
            _lastInteractTime = _time;

            string finalReply;
            if (result.Cancelled)
            {
                string partial = streamBuffer.ToString().Trim();
                finalReply = partial.Length > 0 ? partial + "\n\n*(已手动停止生成)*" : "已取消本次提问～";
                _bubble.ShowMarkdownReply(finalReply, _memory.TurnPairCount, _viewingHistoryIndex, _memory.ReplyHistoryCount);
                PositionBubble();
                _bubbleUntil = _time + 8.0;
                _stateMachine.ForceState("idle");
                return;
            }

            if (result.Success && !string.IsNullOrWhiteSpace(result.Text))
            {
                finalReply = result.Text;
                _memory.RecordExchange(prompt, jpegBytes != null, finalReply, _cfg.Ai.memoryTurns);
                _viewingHistoryIndex = _memory.ReplyHistoryCount - 1;
                _stateMachine.TriggerHappy(_time, 3.0);
                SpawnStarBurst(6);
                if (_cfg.Settings.ttsEnabled)
                {
                    _ = _speech.SpeakAsync(_cfg.Settings, finalReply);
                }
            }
            else
            {
                finalReply = string.IsNullOrWhiteSpace(result.Text) ? "没有收到回答，请再试一次哦～" : result.Text;
                _stateMachine.ForceState("idle");
            }

            _bubble.ShowMarkdownReply(finalReply, _memory.TurnPairCount, _viewingHistoryIndex, _memory.ReplyHistoryCount);
            PositionBubble();
            _bubbleUntil = _time + Math.Clamp(finalReply.Length * 0.12, 10.0, 26.0);
        }

        private void ShowQuickLauncherMenu()
        {
            var menu = new ContextMenu();
            if (_cfg.Shortcuts.items.Count > 0)
            {
                foreach (var item in _cfg.Shortcuts.items)
                {
                    var captured = item;
                    var mi = new MenuItem { Header = (string.IsNullOrEmpty(captured.icon) ? "▸ " : captured.icon + " ") + captured.name };
                    mi.Click += (_, _) =>
                    {
                        if (QuickLauncher.LaunchTarget(captured.target, out string? err))
                        {
                            _stateMachine.TriggerHappy(_time, 2.0);
                            ShowSimpleBubble($"已帮你打开「{captured.name}」啦！🚀", 2.6);
                            SpawnStarBurst(5);
                        }
                        else
                        {
                            ShowSimpleBubble("打开失败：" + err, 3.5);
                        }
                    };
                    menu.Items.Add(mi);
                }
            }
            else
            {
                menu.Items.Add(new MenuItem { Header = "(尚未配置快捷方式)", IsEnabled = false });
            }
            menu.Items.Add(new Separator());
            var editItem = new MenuItem { Header = "✏ 编辑快捷方式 (shortcuts.json)" };
            editItem.Click += (_, _) => QuickLauncher.LaunchTarget(IOPath.Combine(_baseDir, "config", "shortcuts.json"), out _);
            menu.Items.Add(editItem);
            menu.PlacementTarget = _actionBar;
            menu.IsOpen = true;
        }

        private void OnCharAuxMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ChangedButton == MouseButton.Middle)
            {
                _actionBarPinned = !_actionBarPinned;
                _lastInteractTime = _time;
                e.Handled = true;
            }
        }

        private void OnCharMouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed) return;
            _mouseDown = true;
            _isDragging = false;
            _downScreen = PointToScreen(e.GetPosition(this));
            _lastMouseX = _downScreen.X;
            _winStartLeft = Left;
            _winStartTop = Top;
            _lastInteractTime = _time;
            _charContainer.CaptureMouse();
            e.Handled = true;
        }

        private void OnCharMouseMove(object sender, MouseEventArgs e)
        {
            if (!_mouseDown) return;
            Point cur = PointToScreen(e.GetPosition(this));
            double dx = (cur.X - _downScreen.X) / _dpiX;
            double dy = (cur.Y - _downScreen.Y) / _dpiY;

            if (!_isDragging && (Math.Abs(dx) > 4 || Math.Abs(dy) > 4))
            {
                _isDragging = true;
                _dockedHwnd = IntPtr.Zero;
                _peekEdge = 0;
                _actionBarPinned = false;
                if (_aiDrawer.IsOpen) _aiDrawer.Close();
                _stateMachine.ForceState("drag");
                ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.drag, _rng, "哇啊——被拎起来了！！"), 2.8);
            }

            if (_isDragging)
            {
                Left = _winStartLeft + dx;
                Top = _winStartTop + dy;
                double vx = (cur.X - _lastMouseX) / _dpiX;
                _lastMouseX = cur.X;
                _physics.ApplyDragVelocityX(vx);
                _lastInteractTime = _time;
            }
        }

        private void OnCharMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_mouseDown) return;
            _mouseDown = false;
            _charContainer.ReleaseMouseCapture();
            _lastInteractTime = _time;

            if (_isDragging)
            {
                _isDragging = false;
                HandleDropAndSnap();
                SavePosition();
            }
            else
            {
                DateTime now = DateTime.UtcNow;
                bool isDouble = (now - _lastClickTime).TotalMilliseconds < 360;
                _lastClickTime = now;

                if (_peekEdge != 0)
                {
                    Rect wa = GetCurrentWorkArea();
                    Left = _peekEdge < 0 ? wa.Left + 24 : wa.Right - Width - 24;
                    _peekEdge = 0;
                    _stateMachine.TriggerHappy(_time, 2.4);
                    ShowSimpleBubble("被你发现啦～ 我出来陪你！✨", 2.8);
                    SpawnStarBurst(6);
                    SavePosition();
                }
                else if (_stateMachine.CurrentState == "sleep")
                {
                    _stateMachine.TriggerHappy(_time, 2.8);
                    _physics.ImpulseBounce(-7.5);
                    ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.wake, _rng, "唔嗯… 睡醒啦！✨"), 3.2);
                    SpawnStarBurst(7);
                }
                else if (isDouble)
                {
                    _stateMachine.TriggerHappy(_time, 3.2);
                    _physics.ImpulseBounce(-9.0);
                    if (_pomodoroActive)
                    {
                        TimeSpan rem = _pomodoroEnd - DateTime.Now;
                        if (rem.TotalSeconds < 0) rem = TimeSpan.Zero;
                        ShowSimpleBubble($"番茄钟专注中！还剩 {(int)rem.TotalMinutes:D2}:{rem.Seconds:D2}，加油加油～ 🍅✨", 3.4);
                    }
                    else
                    {
                        ShowSimpleBubble($"超级星芒应援发射！{_cfg.Settings.hotkeyAi} 提问 · {_cfg.Settings.hotkeySnip} 截图识图哦～ ✦✨", 3.4);
                    }
                    SpawnStarBurst(12);
                }
                else
                {
                    if ((now - _lastPatComboUtc).TotalSeconds <= 4.5) _patComboCount++;
                    else _patComboCount = 1;
                    _lastPatComboUtc = now;

                    if (_patComboCount >= 5)
                    {
                        _patComboCount = 0;
                        _stateMachine.TriggerHappy(_time, 3.8);
                        _physics.ImpulseBounce(-11.0);
                        ShowSimpleBubble("哇啊啊——连续摸头能量超载啦！！四芒星满功率爆发中 ★✨💖", 4.0);
                        SpawnStarBurst(18);
                    }
                    else
                    {
                        _stateMachine.TriggerHappy(_time, 2.4);
                        _physics.ImpulseBounce(-6.5);
                        ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.pat, _rng, "摸头充电中… ✨"), 3.0);
                        SpawnStarBurst(6);
                    }
                }
            }
            e.Handled = true;
        }

        private Rect GetCurrentWorkArea()
        {
            if (_snapper != null)
            {
                return _snapper.GetWorkAreaDipAt(Left + Width / 2.0, Top + Height / 2.0);
            }
            return SystemParameters.WorkArea;
        }

        private void HandleDropAndSnap()
        {
            Rect wa = GetCurrentWorkArea();
            double charLeft = Left + Canvas.GetLeft(_charContainer);
            double charRight = charLeft + _charContainer.Width;
            double charCenterX = Left + Width / 2.0;
            double charBottomY = Top + Canvas.GetTop(_charContainer) + _charContainer.Height;

            if (_cfg.Settings.windowSnap)
            {
                if (charLeft <= wa.Left + 18)
                {
                    _peekEdge = -1;
                    _dockedHwnd = IntPtr.Zero;
                    Left = wa.Left - Canvas.GetLeft(_charContainer);
                    _stateMachine.ForceState("peek_side");
                    ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.peekSide, _rng, "我藏到屏幕边边偷看你哦～ 👀"), 2.8);
                    return;
                }
                if (charRight >= wa.Right - 18)
                {
                    _peekEdge = 1;
                    _dockedHwnd = IntPtr.Zero;
                    Left = wa.Right - (Canvas.GetLeft(_charContainer) + _charContainer.Width);
                    _stateMachine.ForceState("peek_side");
                    ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.peekSide, _rng, "我藏到屏幕边边偷看你哦～ 👀"), 2.8);
                    return;
                }

                if (_snapper != null)
                {
                    SnapResult? snap = _snapper.FindTopEdgeSnap(charCenterX, charBottomY, 48.0);
                    if (snap != null)
                    {
                        _dockedHwnd = snap.TargetHwnd;
                        _dockOffsetX = snap.OffsetX;
                        PositionOnDockedWindow(snap.WindowDipRect);
                        _stateMachine.ForceState("sit_edge");
                        _physics.ImpulseBounce(4.5);
                        ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.sitWindow, _rng, "坐到窗口顶上监工咯！✨"), 2.8);
                        SpawnStarBurst(5);
                        return;
                    }
                }
            }

            _stateMachine.ForceState("idle");
            _physics.ImpulseBounce(6.0);
            ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.drop, _rng, "安全着陆！✨"), 2.6);
            SpawnStarBurst(5);
        }

        private void PositionOnDockedWindow(Rect winRect)
        {
            double targetCenterX = winRect.Left + Math.Clamp(_dockOffsetX, 36, Math.Max(36, winRect.Width - 36));
            Left = targetCenterX - Width / 2.0;
            double charTop = Canvas.GetTop(_charContainer);
            Top = winRect.Top - charTop - (_petHeight * 0.78);
        }

        private void OnSlowTick(object? sender, EventArgs e)
        {
            if (_cfg.Settings.fullscreenHide && _snapper != null)
            {
                bool fs = _snapper.IsForegroundFullscreen();
                if (fs && !_hiddenForFullscreen)
                {
                    _hiddenForFullscreen = true;
                    _frameTimer.Stop();
                    Hide();
                    return;
                }
                if (!fs && _hiddenForFullscreen)
                {
                    _hiddenForFullscreen = false;
                    _lastFrameUtc = DateTime.UtcNow;
                    Show();
                    _frameTimer.Start();
                }
            }

            if (_cfg.Settings.perfRadar)
            {
                _perf.Sample(2);
                _perfBadgeText.Text = $"CPU {_perf.CpuPercent}% · RAM {_perf.RamPercent}%";
                bool high = _perf.IsHighLoad;
                if (high && !_wasHighLoad)
                {
                    _wasHighLoad = true;
                    if (!_isDragging && !_aiBusy && _peekEdge == 0)
                    {
                        ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.workHard, _rng, "CPU 满载运转中，我帮你盯着计算！🔥"), 4.0);
                    }
                }
                else if (!high && _wasHighLoad)
                {
                    _wasHighLoad = false;
                }
            }

            if (_cfg.Settings.batteryCare)
            {
                try
                {
                    var ps = Forms.SystemInformation.PowerStatus;
                    bool plugged = ps.PowerLineStatus == Forms.PowerLineStatus.Online;
                    int pct = (int)Math.Round(ps.BatteryLifePercent * 100);
                    if (!_batteryInit)
                    {
                        _batteryInit = true;
                        _wasPluggedIn = plugged;
                    }
                    else
                    {
                        if (plugged && !_wasPluggedIn)
                        {
                            _warnedLowBattery = false;
                            _stateMachine.TriggerHappy(_time, 2.6);
                            ShowSimpleBubble("电源接入！四芒星满血充电中 ⚡✨", 3.5);
                            SpawnStarBurst(7);
                        }
                        else if (!plugged && pct > 0 && pct <= 20 && !_warnedLowBattery)
                        {
                            _warnedLowBattery = true;
                            ShowSimpleBubble($"电量只剩 {pct}% 啦，快给我插上电源补补能量 ⚡", 5.0);
                        }
                        _wasPluggedIn = plugged;
                    }
                }
                catch { }

                DateTime now = DateTime.Now;
                if (((now.Hour >= 23 && now.Minute >= 30) || now.Hour < 4) && _lateNightNotifiedDay != now.Day)
                {
                    _lateNightNotifiedDay = now.Day;
                    if (_time > 30.0 && !_aiBusy && !_isDragging)
                    {
                        ShowSimpleBubble("已经很晚啦，熬夜伤眼睛，写完这一段记得早点休息哦～ 🌙", 5.5);
                    }
                }
            }
        }

        private void UpdateAdaptiveFps(bool needHighFps)
        {
            if (needHighFps != _isHighFps)
            {
                _isHighFps = needHighFps;
                _frameTimer.Interval = TimeSpan.FromMilliseconds(needHighFps ? 16 : 50);
            }
        }

        private void OnFrameTick(object? sender, EventArgs e)
        {
            DateTime nowUtc = DateTime.UtcNow;
            double dt = Math.Clamp((nowUtc - _lastFrameUtc).TotalSeconds, 0.005, 0.08);
            _lastFrameUtc = nowUtc;
            _time += dt;

            if (_cfg.Settings.audioReact)
            {
                _audio.Update(dt);
                if (_audio.IsMusicPlaying && !_wasMusic)
                {
                    _wasMusic = true;
                    if (!_isDragging && !_aiBusy && _peekEdge == 0 && _dockedHwnd == IntPtr.Zero && !_perf.IsHighLoad)
                    {
                        ShowSimpleBubble(_cfg.PickLine(_cfg.Dialogues.music, _rng, "这首歌节奏真不错～ ♪"), 3.2);
                    }
                }
                else if (!_audio.IsMusicPlaying)
                {
                    _wasMusic = false;
                }
            }

            if (_dockedHwnd != IntPtr.Zero && !_isDragging && _snapper != null)
            {
                if (_snapper.TryGetWindowDipRect(_dockedHwnd, out Rect wr))
                {
                    PositionOnDockedWindow(wr);
                }
                else
                {
                    _dockedHwnd = IntPtr.Zero;
                    if (_stateMachine.CurrentState == "sit_edge") _stateMachine.ForceState("idle");
                }
            }

            bool hovered = _charContainer.IsMouseOver || _actionBar.IsMouseOver;
            _hoverSeconds = (hovered && !_isDragging && !_aiDrawer.IsOpen && !_clickThrough) ? _hoverSeconds + dt : 0.0;
            bool showBar = (!_isDragging && !_aiDrawer.IsOpen && !_clickThrough) && (_actionBarPinned || _hoverSeconds >= 0.35);
            double targetBarOp = showBar ? 1.0 : 0.0;
            _actionBar.Opacity += (targetBarOp - _actionBar.Opacity) * Math.Min(1.0, dt * 14.0);
            _actionBar.IsHitTestVisible = _actionBar.Opacity > 0.45;

            _stateMachine.Update(new StateResolutionInput
            {
                Time = _time,
                LastInteractTime = _lastInteractTime,
                IsDragging = _isDragging,
                AiBusy = _aiBusy,
                PeekEdge = _peekEdge,
                IsDocked = _dockedHwnd != IntPtr.Zero,
                PerfRadarEnabled = _cfg.Settings.perfRadar,
                IsHighLoad = _perf.IsHighLoad,
                AudioReactEnabled = _cfg.Settings.audioReact,
                IsMusicPlaying = _audio.IsMusicPlaying,
                AutoWalkEnabled = _cfg.Settings.autoWalk
            }, _rng);

            string state = _stateMachine.CurrentState;
            _stateElapsed += dt;

            // Multi-frame clip playback + natural procedural blinking
            ApplyCurrentPoseFrame(state);

            // Subtle look-at cursor parallax when cursor is near the pet
            if (_cfg.Settings.enableEyeFollow && !_isDragging && GetCursorPos(out WinPoint cursorPx))
            {
                double petCenterX = Left + Width / 2.0;
                double petCenterY = Top + Canvas.GetTop(_charContainer) + _petHeight * 0.42;
                double relX = (cursorPx.X / _dpiX) - petCenterX;
                double relY = (cursorPx.Y / _dpiY) - petCenterY;
                _physics.UpdateLookTarget(relX, relY, enabled: true);
            }
            else
            {
                _physics.UpdateLookTarget(0, 0, enabled: false);
            }

            if (state == "sleep" && (_time - _lastZzzTime) > 1.4)
            {
                _lastZzzTime = _time;
                SpawnFloatingText(_rng.Next(2) == 0 ? "z" : "Z",
                    _rng.Next(2) == 0 ? Color.FromRgb(196, 155, 255) : Color.FromRgb(154, 247, 255));
            }
            else if (state == "music_vibe" && (_time - _lastNoteTime) > 0.95 && _audio.CurrentPeak > 0.04f)
            {
                _lastNoteTime = _time;
                string[] notes = { "♪", "♫", "✦" };
                Color[] nc = { Color.FromRgb(154, 247, 255), Color.FromRgb(242, 92, 162), Color.FromRgb(255, 197, 87) };
                SpawnFloatingText(notes[_rng.Next(notes.Length)], nc[_rng.Next(nc.Length)]);
            }

            double stepNorm = dt / 0.016;
            if (state == "walk_1" || state == "walk_2")
            {
                Rect wa = GetCurrentWorkArea();
                Left += _walkDir * 1.25 * stepNorm;
                if (Left < wa.Left - 30) _walkDir = 1;
                else if (Left + Width > wa.Right + 30) _walkDir = -1;
            }

            _physics.Step(dt);
            MotionPose pose = _physics.ComputePose(state, _time, _peekEdge, _walkDir, _audio.CurrentPeak);
            _charScale.ScaleX = pose.ScaleX;
            _charScale.ScaleY = pose.ScaleY;
            _charRotate.Angle = pose.Angle;
            _charTranslate.X = pose.TranslateX;
            _charTranslate.Y = pose.TranslateY;

            // Hover-pause & smooth bubble fade
            if (_bubble.IsMouseOver && _bubble.RootElement.Opacity > 0.3)
            {
                _bubbleUntil = Math.Max(_bubbleUntil, _time + 1.5);
            }
            double targetBubbleOp = (_time < _bubbleUntil) ? 1.0 : 0.0;
            _bubble.RootElement.Opacity += (targetBubbleOp - _bubble.RootElement.Opacity) * Math.Min(1.0, dt * 11.0);
            if (_bubble.RootElement.Opacity < 0.02 && targetBubbleOp == 0.0) _bubble.RootElement.Opacity = 0.0;
            _bubble.RootElement.IsHitTestVisible = !_clickThrough && _bubble.RootElement.Opacity > 0.35;

            for (int i = _particles.Count - 1; i >= 0; i--)
            {
                SparkleParticle p = _particles[i];
                p.Life += dt;
                if (p.Life >= p.MaxLife)
                {
                    _fxCanvas.Children.Remove(p.Element);
                    _particles.RemoveAt(i);
                    continue;
                }
                p.X += p.Vx * stepNorm;
                p.Y += p.Vy * stepNorm;
                p.Vy *= Math.Pow(0.985, stepNorm);
                double t = p.Life / p.MaxLife;
                double op = t < 0.2 ? (t / 0.2) : (1.0 - (t - 0.2) / 0.8);
                p.Element.Opacity = Math.Clamp(op, 0.0, 1.0);
                Canvas.SetLeft(p.Element, p.X);
                Canvas.SetTop(p.Element, p.Y);
            }

            PoseClip? currentClip = _skins.Current.GetClip(state);
            bool needHighFps = _isDragging
                || _particles.Count > 0
                || !_physics.IsSettled
                || (currentClip != null && currentClip.IsAnimated)
                || state is "happy" or "music_vibe" or "walk_1" or "walk_2" or "work_hard"
                || hovered
                || (_actionBar.Opacity > 0.02 && _actionBar.Opacity < 0.98)
                || (_bubble.RootElement.Opacity > 0.02 && _bubble.RootElement.Opacity < 0.98);
            UpdateAdaptiveFps(needHighFps);
        }

        private void ApplyCurrentPoseFrame(string state)
        {
            string effectivePose = _blink.IsBlinking(_time, _cfg.Settings.enableBlink, _skins.Current.HasBlinkPose, state, _rng)
                ? "idle_blink"
                : state;
            BitmapSource? nextFrame = _skins.Current.GetPoseFrame(effectivePose, _stateElapsed);
            if (nextFrame != null && !ReferenceEquals(nextFrame, _currentDisplayedFrame))
            {
                _currentDisplayedFrame = nextFrame;
                _charImage.Source = nextFrame;
            }
        }

        private static WpfPath CreateGeminiStar(double radius, Color fill)
        {
            var geom = new PathGeometry();
            var fig = new PathFigure { StartPoint = new Point(0, -radius), IsClosed = true };
            fig.Segments.Add(new QuadraticBezierSegment(new Point(0, 0), new Point(radius, 0), true));
            fig.Segments.Add(new QuadraticBezierSegment(new Point(0, 0), new Point(0, radius), true));
            fig.Segments.Add(new QuadraticBezierSegment(new Point(0, 0), new Point(-radius, 0), true));
            fig.Segments.Add(new QuadraticBezierSegment(new Point(0, 0), new Point(0, -radius), true));
            geom.Figures.Add(fig);
            return new WpfPath { Data = geom, Fill = new SolidColorBrush(fill) };
        }

        private void SpawnStarBurst(int count)
        {
            Color[] palette =
            {
                Color.FromRgb(154, 247, 255),
                Color.FromRgb(196, 155, 255),
                Color.FromRgb(242, 92, 162),
                Color.FromRgb(255, 197, 87)
            };
            double cx = Width / 2.0;
            double cy = Canvas.GetTop(_charContainer) + _petHeight * 0.22;
            for (int i = 0; i < count; i++)
            {
                WpfPath star = CreateGeminiStar(5.5 + _rng.NextDouble() * 5.0, palette[_rng.Next(palette.Length)]);
                double ox = cx + (_rng.NextDouble() - 0.5) * (_petHeight * 0.55);
                double oy = cy + (_rng.NextDouble() - 0.5) * 34.0;
                Canvas.SetLeft(star, ox);
                Canvas.SetTop(star, oy);
                _fxCanvas.Children.Add(star);
                _particles.Add(new SparkleParticle
                {
                    Element = star, X = ox, Y = oy,
                    Vx = (_rng.NextDouble() - 0.5) * 2.2,
                    Vy = -1.2 - _rng.NextDouble() * 1.8,
                    Life = 0, MaxLife = 0.9 + _rng.NextDouble() * 0.6
                });
            }
        }

        private void SpawnFloatingText(string text, Color color)
        {
            var tb = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontWeight = FontWeights.Bold,
                FontSize = 15,
                Foreground = new SolidColorBrush(color)
            };
            double ox = Width / 2.0 + (_rng.NextDouble() - 0.3) * (_petHeight * 0.32);
            double oy = Canvas.GetTop(_charContainer) + _petHeight * 0.16;
            Canvas.SetLeft(tb, ox);
            Canvas.SetTop(tb, oy);
            _fxCanvas.Children.Add(tb);
            _particles.Add(new SparkleParticle
            {
                Element = tb, X = ox, Y = oy,
                Vx = (_rng.NextDouble() - 0.4) * 0.8,
                Vy = -0.95 - _rng.NextDouble() * 0.5,
                Life = 0, MaxLife = 1.6
            });
        }

        private void OnPomodoroTick(object? sender, EventArgs e)
        {
            if (!_pomodoroActive || DateTime.Now < _pomodoroEnd) return;
            _pomodoroActive = false;
            _pomodoroTimer.Stop();
            UpdatePomodoroLabels();
            _stateMachine.TriggerHappy(_time, 5.0);
            _physics.ImpulseBounce(-9.5);
            string doneMsg = $"叮咚！{_pomodoroActiveMinutes} 分钟专注完成啦，起来伸个懒腰喝口水吧～ 🍅✨";
            ShowSimpleBubble(doneMsg, 6.5);
            SpawnStarBurst(14);
            if (_cfg.Settings.ttsEnabled) _ = _speech.SpeakAsync(_cfg.Settings, doneMsg);
        }

        private void TogglePomodoro(int? customMinutes = null)
        {
            if (_pomodoroActive && customMinutes == null)
            {
                _pomodoroActive = false;
                _pomodoroTimer.Stop();
                ShowSimpleBubble("已取消本次番茄钟，随时可以重新开始哦～", 2.8);
            }
            else
            {
                int mins = customMinutes ?? Math.Clamp(_cfg.Settings.pomodoroMinutes, 5, 120);
                _pomodoroActive = true;
                _pomodoroActiveMinutes = mins;
                _pomodoroEnd = DateTime.Now.AddMinutes(mins);
                _pomodoroTimer.Start();
                _stateMachine.TriggerHappy(_time, 2.4);
                ShowSimpleBubble($"{mins} 分钟番茄钟开始！我会乖乖陪你专注的 🍅✨", 3.5);
                SpawnStarBurst(8);
            }
            UpdatePomodoroLabels();
        }

        private void UpdatePomodoroLabels()
        {
            int defMin = Math.Clamp(_cfg.Settings.pomodoroMinutes, 5, 120);
            string label = _pomodoroActive ? $"取消番茄钟 ({_pomodoroActiveMinutes}分) 🍅" : $"开启 {defMin} 分钟番茄钟 🍅";
            _ctxPomodoro.Header = label;
            _tray?.SyncPomodoroLabel(label);
        }

        private void SetClickThrough(bool enable)
        {
            _clickThrough = enable;
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
                ex = enable ? (ex | WS_EX_TRANSPARENT) : (ex & ~WS_EX_TRANSPARENT);
                SetWindowLong(hwnd, GWL_EXSTYLE, ex);
            }
            _ctxClickThrough.IsChecked = enable;
            _tray?.SyncClickThrough(enable);
            ShowSimpleBubble(enable
                ? "已开启鼠标穿透，可在右下角托盘图标恢复互动～"
                : "恢复互动啦！可以摸我和拖动我咯 ✨", 3.2);
        }

        private void ResetToBottomRight()
        {
            _dockedHwnd = IntPtr.Zero;
            _peekEdge = 0;
            Rect wa = SystemParameters.WorkArea;
            Left = wa.Right - Width - 12;
            Top = wa.Bottom - Height + 26;
            _stateMachine.ForceState("idle");
            SavePosition();
        }

        private void OpenSettingsDialog()
        {
            var dlg = new SettingsDialog(_cfg, _ai, _speech, _baseDir, _exePath) { Owner = this };
            if (dlg.ShowDialog() == true && dlg.Saved)
            {
                _perfBadge.Visibility = _cfg.Settings.showPerfBadge ? Visibility.Visible : Visibility.Collapsed;
                _ctxSnap.IsChecked = _cfg.Settings.windowSnap;
                _ctxPerf.IsChecked = _cfg.Settings.perfRadar;
                _ctxPerfBadge.IsChecked = _cfg.Settings.showPerfBadge;
                _ctxAudio.IsChecked = _cfg.Settings.audioReact;
                UpdatePomodoroLabels();
                RegisterConfiguredHotkeys();
                ShowSimpleBubble("设置已保存生效啦！✨", 2.8);
                SpawnStarBurst(6);
            }
        }

        private void SwitchSkin(string skinId)
        {
            _skins.LoadSkin(skinId);
            _cfg.Settings.skin = _skins.Current.Id;
            _cfg.SaveSettings();
            _currentDisplayedFrame = null;
            ApplyCurrentPoseFrame(_stateMachine.CurrentState);
            _tray?.SetIcon(_skins.Current.IconPath);
            ShowSimpleBubble("已切换皮肤：" + _skins.Current.Name + " ✨", 3.0);
            SpawnStarBurst(8);
            RebuildSkinMenu();
        }

        private void RebuildSkinMenu()
        {
            _ctxSkinMenu.Items.Clear();
            _skins.ScanSkins();
            foreach (var sk in _skins.AvailableSkins)
            {
                string id = sk.id;
                var mi = new MenuItem
                {
                    Header = sk.name,
                    IsCheckable = true,
                    IsChecked = string.Equals(id, _skins.Current.Id, StringComparison.OrdinalIgnoreCase)
                };
                mi.Click += (_, _) => SwitchSkin(id);
                _ctxSkinMenu.Items.Add(mi);
            }
            _ctxSkinMenu.Items.Add(new Separator());
            var refresh = new MenuItem { Header = "🔄 重新扫描 skins/ 目录" };
            refresh.Click += (_, _) => { RebuildSkinMenu(); ShowSimpleBubble("已重新扫描皮肤目录！", 2.2); };
            _ctxSkinMenu.Items.Add(refresh);
        }

        private void BuildContextMenu()
        {
            var menu = new ContextMenu();

            _ctxAiItem = new MenuItem { Header = $"💬 问 Gemini 娘 ({_cfg.Settings.hotkeyAi})" };
            _ctxAiItem.Click += (_, _) => OpenAiDrawer();
            menu.Items.Add(_ctxAiItem);

            _ctxSnipItem = new MenuItem { Header = $"📷 框选屏幕截图提问 ({_cfg.Settings.hotkeySnip})" };
            _ctxSnipItem.Click += (_, _) => _ = StartScreenSnipAsync();
            menu.Items.Add(_ctxSnipItem);

            var mClip = new MenuItem { Header = "📋 翻译 / 解释剪贴板" };
            mClip.Click += (_, _) => _ = ExplainClipboardAsync();
            menu.Items.Add(mClip);

            var mClearCtx = new MenuItem { Header = "🧹 清空多轮对话记忆" };
            mClearCtx.Click += (_, _) =>
            {
                _memory.ClearContext();
                ShowSimpleBubble("已清空多轮记忆，随时开启全新话题！✨", 2.6);
            };
            menu.Items.Add(mClearCtx);

            var mLaunch = new MenuItem { Header = "🚀 快捷启动菜单" };
            mLaunch.Click += (_, _) => ShowQuickLauncherMenu();
            menu.Items.Add(mLaunch);

            menu.Items.Add(new Separator());

            var mPose = new MenuItem { Header = "🎭 预览动作与视角" };
            (string Key, string Label)[] poses =
            {
                ("idle", "正面待机"),
                ("happy", "开心大笑"),
                ("sit_edge", "窗口悬腿坐姿"),
                ("work_hard", "CPU 满载敲键盘"),
                ("music_vibe", "戴耳机听歌"),
                ("sleep", "抱膝打盹 💤")
            };
            foreach (var p in poses)
            {
                string key = p.Key;
                var pi = new MenuItem { Header = p.Label };
                pi.Click += (_, _) =>
                {
                    _lastInteractTime = _time;
                    _dockedHwnd = IntPtr.Zero;
                    _peekEdge = 0;
                    _cfg.Settings.autoWalk = false;
                    if (key == "happy") _stateMachine.TriggerHappy(_time, 4.0);
                    else _stateMachine.ForceState(key);
                };
                mPose.Items.Add(pi);
            }
            menu.Items.Add(mPose);

            _ctxSkinMenu = new MenuItem { Header = "👗 切换角色皮肤 (skins/)" };
            RebuildSkinMenu();
            menu.Items.Add(_ctxSkinMenu);

            var mSize = new MenuItem { Header = "📐 调整大小" };
            (double Size, string Name)[] sizes =
            {
                (170, "小 (170px)"),
                (230, "中 (230px · 推荐)"),
                (290, "大 (290px)"),
                (350, "超大 (350px)")
            };
            foreach (var s in sizes)
            {
                double sz = s.Size;
                var item = new MenuItem { Header = s.Name };
                item.Click += (_, _) =>
                {
                    double oldBottom = Top + Height;
                    double oldCenterX = Left + Width / 2.0;
                    ApplyPetSize(sz);
                    Left = oldCenterX - Width / 2.0;
                    Top = oldBottom - Height;
                    SavePosition();
                };
                mSize.Items.Add(item);
            }
            menu.Items.Add(mSize);

            menu.Items.Add(new Separator());

            _ctxTopmost = new MenuItem { Header = "始终置顶", IsCheckable = true, IsChecked = Topmost };
            _ctxTopmost.Click += (_, _) => ApplyTopmost(_ctxTopmost.IsChecked);
            menu.Items.Add(_ctxTopmost);

            _ctxWalk = new MenuItem { Header = "桌面漫步模式", IsCheckable = true, IsChecked = _cfg.Settings.autoWalk };
            _ctxWalk.Click += (_, _) => ApplyAutoWalk(_ctxWalk.IsChecked);
            menu.Items.Add(_ctxWalk);

            _ctxSnap = new MenuItem { Header = "窗口趴顶 & 侧边探头吸附", IsCheckable = true, IsChecked = _cfg.Settings.windowSnap };
            _ctxSnap.Click += (_, _) =>
            {
                _cfg.Settings.windowSnap = _ctxSnap.IsChecked;
                if (!_cfg.Settings.windowSnap) { _dockedHwnd = IntPtr.Zero; _peekEdge = 0; }
                _cfg.SaveSettings();
            };
            menu.Items.Add(_ctxSnap);

            _ctxPerf = new MenuItem { Header = "性能雷达（高负载联动）", IsCheckable = true, IsChecked = _cfg.Settings.perfRadar };
            _ctxPerf.Click += (_, _) => { _cfg.Settings.perfRadar = _ctxPerf.IsChecked; _cfg.SaveSettings(); };
            menu.Items.Add(_ctxPerf);

            _ctxPerfBadge = new MenuItem { Header = "显示 CPU / RAM 小角标", IsCheckable = true, IsChecked = _cfg.Settings.showPerfBadge };
            _ctxPerfBadge.Click += (_, _) =>
            {
                _cfg.Settings.showPerfBadge = _ctxPerfBadge.IsChecked;
                _perfBadge.Visibility = _cfg.Settings.showPerfBadge ? Visibility.Visible : Visibility.Collapsed;
                _cfg.SaveSettings();
            };
            menu.Items.Add(_ctxPerfBadge);

            _ctxAudio = new MenuItem { Header = "听歌自动节拍律动", IsCheckable = true, IsChecked = _cfg.Settings.audioReact };
            _ctxAudio.Click += (_, _) => { _cfg.Settings.audioReact = _ctxAudio.IsChecked; _cfg.SaveSettings(); };
            menu.Items.Add(_ctxAudio);

            _ctxClickThrough = new MenuItem { Header = "鼠标穿透（托盘恢复）", IsCheckable = true, IsChecked = false };
            _ctxClickThrough.Click += (_, _) => SetClickThrough(_ctxClickThrough.IsChecked);
            menu.Items.Add(_ctxClickThrough);

            _ctxPomodoro = new MenuItem { Header = $"开启 {_cfg.Settings.pomodoroMinutes} 分钟番茄钟 🍅" };
            var p15 = new MenuItem { Header = "15 分钟（轻量冲刺）" };
            p15.Click += (_, _) => TogglePomodoro(15);
            var p25 = new MenuItem { Header = "25 分钟（标准番茄）" };
            p25.Click += (_, _) => TogglePomodoro(25);
            var p45 = new MenuItem { Header = "45 分钟（深度专注）" };
            p45.Click += (_, _) => TogglePomodoro(45);
            var pToggle = new MenuItem { Header = "开始 / 取消当前番茄钟" };
            pToggle.Click += (_, _) => TogglePomodoro();
            _ctxPomodoro.Items.Add(pToggle);
            _ctxPomodoro.Items.Add(new Separator());
            _ctxPomodoro.Items.Add(p15);
            _ctxPomodoro.Items.Add(p25);
            _ctxPomodoro.Items.Add(p45);
            menu.Items.Add(_ctxPomodoro);

            menu.Items.Add(new Separator());

            var mSettings = new MenuItem { Header = "⚙ 完整设置（免API直达 / Key / 自启）" };
            mSettings.Click += (_, _) => OpenSettingsDialog();
            menu.Items.Add(mSettings);

            var mHome = new MenuItem { Header = "回到右下角" };
            mHome.Click += (_, _) => ResetToBottomRight();
            menu.Items.Add(mHome);

            var mExit = new MenuItem { Header = "退出桌宠" };
            mExit.Click += (_, _) => ExitApp();
            menu.Items.Add(mExit);

            _charContainer.ContextMenu = menu;
        }

        private void ApplyTopmost(bool enable)
        {
            Topmost = enable;
            _cfg.Settings.topmost = enable;
            _ctxTopmost.IsChecked = enable;
            _tray?.SyncTopmost(enable);
            _cfg.SaveSettings();
        }

        private void ApplyAutoWalk(bool enable)
        {
            _cfg.Settings.autoWalk = enable;
            _ctxWalk.IsChecked = enable;
            _tray?.SyncAutoWalk(enable);
            if (enable)
            {
                _dockedHwnd = IntPtr.Zero;
                _peekEdge = 0;
                ShowSimpleBubble("出发散步去咯～ ✦", 2.5);
            }
            else
            {
                _charScale.ScaleX = 1.0;
                _stateMachine.ForceState("idle");
                ShowSimpleBubble("停下来乖乖陪你啦！", 2.2);
            }
            _cfg.SaveSettings();
        }

        private void InitTray()
        {
            _tray = new TrayManager(
                Dispatcher,
                _skins.Current.IconPath,
                Topmost,
                _cfg.Settings.autoWalk,
                _cfg.Settings.hotkeyAi,
                _cfg.Settings.hotkeySnip,
                new TrayCallbacks
                {
                    OnDoubleClick = () =>
                    {
                        if (_clickThrough) SetClickThrough(false);
                        if (_hiddenForFullscreen) { _hiddenForFullscreen = false; Show(); _frameTimer.Start(); }
                        Activate();
                        _stateMachine.TriggerHappy(_time, 2.4);
                        ShowSimpleBubble("我在这里哦～ ✨", 2.5);
                        SpawnStarBurst(6);
                    },
                    OnAskAi = () => { if (_clickThrough) SetClickThrough(false); OpenAiDrawer(); },
                    OnSnipAi = () => { if (_clickThrough) SetClickThrough(false); _ = StartScreenSnipAsync(); },
                    OnOpenSettings = OpenSettingsDialog,
                    OnResetPosition = () => { if (_clickThrough) SetClickThrough(false); ResetToBottomRight(); Activate(); },
                    OnToggleTopmost = ApplyTopmost,
                    OnToggleAutoWalk = ApplyAutoWalk,
                    OnToggleClickThrough = SetClickThrough,
                    OnTogglePomodoro = () => TogglePomodoro(),
                    OnExit = ExitApp
                });
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            int ex = GetWindowLong(hwnd, GWL_EXSTYLE);
            SetWindowLong(hwnd, GWL_EXSTYLE, ex | WS_EX_TOOLWINDOW);

            var src = PresentationSource.FromVisual(this);
            if (src?.CompositionTarget != null)
            {
                _dpiX = src.CompositionTarget.TransformToDevice.M11;
                _dpiY = src.CompositionTarget.TransformToDevice.M22;
            }
            _snapper = new WindowSnapper(hwnd, _dpiX, _dpiY);

            _hwndSource = HwndSource.FromHwnd(hwnd);
            if (_hwndSource != null)
            {
                _hwndSource.AddHook(WndProc);
                _hotkeys.Attach(hwnd);
                RegisterConfiguredHotkeys();
            }
        }

        private void OnWindowDpiChanged(object sender, DpiChangedEventArgs e)
        {
            _dpiX = e.NewDpi.DpiScaleX;
            _dpiY = e.NewDpi.DpiScaleY;
            _snapper?.UpdateWindowDpi(_dpiX, _dpiY);
        }

        private void RegisterConfiguredHotkeys()
        {
            _hotkeys.Register(HOTKEY_ID_AI, _cfg.Settings.hotkeyAi, () =>
            {
                if (_hiddenForFullscreen) { _hiddenForFullscreen = false; Show(); _frameTimer.Start(); }
                if (_clickThrough) SetClickThrough(false);
                if (_aiDrawer.IsOpen) _aiDrawer.Close();
                else OpenAiDrawer();
            }, out string aiDisp);

            _hotkeys.Register(HOTKEY_ID_SNIP, _cfg.Settings.hotkeySnip, () =>
            {
                if (_hiddenForFullscreen) { _hiddenForFullscreen = false; Show(); _frameTimer.Start(); }
                if (_clickThrough) SetClickThrough(false);
                _ = StartScreenSnipAsync();
            }, out string snipDisp);

            _ctxAiItem.Header = $"💬 问 Gemini 娘 ({aiDisp})";
            _ctxSnipItem.Header = $"📷 框选屏幕截图提问 ({snipDisp})";
            _tray?.UpdateHotkeyLabels(aiDisp, snipDisp);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (_hotkeys.HandleMessage(msg, wParam))
            {
                handled = true;
            }
            return IntPtr.Zero;
        }

        private void RestorePositionAndSize()
        {
            double h = (_cfg.Settings.height >= 120 && _cfg.Settings.height <= 480) ? _cfg.Settings.height : 230.0;
            ApplyPetSize(h);

            double vLeft = SystemParameters.VirtualScreenLeft;
            double vTop = SystemParameters.VirtualScreenTop;
            double vRight = vLeft + SystemParameters.VirtualScreenWidth;
            double vBottom = vTop + SystemParameters.VirtualScreenHeight;

            double l = _cfg.Settings.left;
            double t = _cfg.Settings.top;
            if (l >= vLeft - Width + 40 && l <= vRight - 40 && t >= vTop - Height + 40 && t <= vBottom - 40)
            {
                Left = l;
                Top = t;
            }
            else
            {
                Rect wa = SystemParameters.WorkArea;
                Left = wa.Right - Width - 12;
                Top = wa.Bottom - Height + 26;
            }
        }

        private void SavePosition()
        {
            _cfg.Settings.height = _petHeight;
            _cfg.Settings.left = Math.Round(Left);
            _cfg.Settings.top = Math.Round(Top);
            _cfg.SaveSettings();
        }

        private void Cleanup()
        {
            CancelAiGeneration();
            _aiCts?.Dispose();
            _speech.Dispose();
            SavePosition();
            _hotkeys.Dispose();
            _tray?.Dispose();
            _tray = null;
            _skins.Dispose();
            _audio.Dispose();
            _cfg.Dispose();
        }

        private void ExitApp()
        {
            Cleanup();
            Application.Current.Shutdown();
        }
    }
}

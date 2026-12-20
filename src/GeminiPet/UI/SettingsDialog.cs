using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GeminiPet.AI;
using GeminiPet.Core;
using GeminiPet.Platform;
using GeminiPet.Speech;
using Microsoft.Win32;

namespace GeminiPet.UI
{
    public class SettingsDialog : Window
    {
        private readonly ConfigManager _cfg;
        private readonly AiChatClient _ai;
        private readonly SpeechService _speech;
        private readonly string _baseDir;
        private readonly string _exePath;

        // Tab 1: AI
        private ComboBox _cbProvider = null!;
        private TextBox _tbBaseUrl = null!;
        private PasswordBox _pbApiKey = null!;
        private TextBox _tbModel = null!;
        private TextBox _tbMaxTokens = null!;
        private TextBox _tbMemoryTurns = null!;
        private CheckBox _chkStreaming = null!;
        private TextBox _tbSysPrompt = null!;
        private TextBlock _lblBase = null!;
        private TextBlock _lblKey = null!;
        private TextBlock _lblModel = null!;
        private Button _btnTestAi = null!;
        private TextBlock _lblTestResult = null!;

        // Tab 2: Interaction & Appearance
        private CheckBox _chkSnap = null!;
        private CheckBox _chkFullscreen = null!;
        private CheckBox _chkEyeFollow = null!;
        private CheckBox _chkBlink = null!;
        private CheckBox _chkPerf = null!;
        private CheckBox _chkPerfBadge = null!;
        private CheckBox _chkAudio = null!;
        private CheckBox _chkBattery = null!;
        private CheckBox _chkAutoStart = null!;
        private ComboBox _cbPomodoroMin = null!;

        // Tab 3: Speech & Hotkeys
        private CheckBox _chkTtsAuto = null!;
        private ComboBox _cbTtsProvider = null!;
        private ComboBox _cbLocalVoices = null!;
        private TextBox _tbTtsBaseUrl = null!;
        private PasswordBox _pbTtsApiKey = null!;
        private TextBox _tbTtsModel = null!;
        private TextBox _tbTtsCloudVoice = null!;
        private StackPanel _pnlLocalTts = null!;
        private StackPanel _pnlCloudTts = null!;
        private Slider _slTtsRate = null!;
        private Slider _slTtsVol = null!;
        private TextBox _tbHotkeyAi = null!;
        private TextBox _tbHotkeySnip = null!;
        private TextBlock _lblHotkeyHint = null!;

        // Tab 4: Shortcuts Manager
        private readonly ObservableCollection<ShortcutItem> _shortcutItems = new ObservableCollection<ShortcutItem>();
        private ListBox _lbShortcuts = null!;
        private TextBox _tbScIcon = null!;
        private TextBox _tbScName = null!;
        private TextBox _tbScTarget = null!;

        public bool Saved { get; private set; }

        public SettingsDialog(ConfigManager cfg, AiChatClient ai, SpeechService speech, string baseDir, string exePath)
        {
            _cfg = cfg;
            _ai = ai;
            _speech = speech;
            _baseDir = baseDir;
            _exePath = exePath;

            Title = "Gemini 娘桌宠设置中心 v3.0";
            Width = 530;
            Height = 610;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.NoResize;
            Background = new SolidColorBrush(Color.FromRgb(15, 19, 46));
            Foreground = new SolidColorBrush(Color.FromRgb(236, 233, 255));
            FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");

            BuildLayout();
            LoadFields();
        }

        private static TextBlock MakeSectionTitle(string text, Color color) => new TextBlock
        {
            Text = text,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = new SolidColorBrush(color),
            Margin = new Thickness(0, 6, 0, 6)
        };

        private static TextBlock MakeLabel(string text) => new TextBlock
        {
            Text = text,
            Foreground = new SolidColorBrush(Color.FromRgb(186, 180, 232)),
            FontSize = 11.8,
            Margin = new Thickness(0, 7, 0, 3)
        };

        private static TextBox MakeTextBox(string? placeholderToolTip = null) => new TextBox
        {
            Background = new SolidColorBrush(Color.FromRgb(24, 29, 68)),
            Foreground = new SolidColorBrush(Color.FromRgb(240, 238, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(108, 92, 185)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 5, 8, 5),
            FontSize = 12.2,
            CaretBrush = Brushes.White,
            ToolTip = placeholderToolTip
        };

        private static PasswordBox MakePasswordBox() => new PasswordBox
        {
            Background = new SolidColorBrush(Color.FromRgb(24, 29, 68)),
            Foreground = new SolidColorBrush(Color.FromRgb(240, 238, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(108, 92, 185)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 5, 8, 5),
            FontSize = 12.2,
            CaretBrush = Brushes.White
        };

        private static CheckBox MakeCheck(string text) => new CheckBox
        {
            Content = text,
            Foreground = new SolidColorBrush(Color.FromRgb(232, 228, 255)),
            Margin = new Thickness(0, 6, 0, 2),
            FontSize = 12.3
        };

        private static Button MakeBtn(string text, bool primary)
        {
            var btn = new Button
            {
                Content = text,
                Padding = new Thickness(13, 5, 13, 5),
                Margin = new Thickness(0, 0, 8, 0),
                Cursor = Cursors.Hand,
                FontSize = 12.2,
                BorderThickness = new Thickness(1)
            };
            if (primary)
            {
                btn.Background = new SolidColorBrush(Color.FromRgb(168, 120, 255));
                btn.Foreground = new SolidColorBrush(Color.FromRgb(16, 12, 36));
                btn.BorderBrush = new SolidColorBrush(Color.FromRgb(200, 168, 255));
                btn.FontWeight = FontWeights.SemiBold;
            }
            else
            {
                btn.Background = new SolidColorBrush(Color.FromRgb(28, 34, 78));
                btn.Foreground = new SolidColorBrush(Color.FromRgb(228, 224, 255));
                btn.BorderBrush = new SolidColorBrush(Color.FromRgb(95, 84, 165));
            }
            return btn;
        }

        private void BuildLayout()
        {
            var root = new DockPanel { Margin = new Thickness(12, 10, 12, 12) };

            // Bottom action bar
            var footer = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            var bCancel = MakeBtn("取消", false);
            bCancel.Click += (_, _) => { DialogResult = false; Close(); };
            var bSave = MakeBtn("保存并生效", true);
            bSave.Click += (_, _) => SaveAndClose();
            footer.Children.Add(bCancel);
            footer.Children.Add(bSave);
            DockPanel.SetDock(footer, Dock.Bottom);
            root.Children.Add(footer);

            // 4-Tab control
            var tabs = new TabControl
            {
                Background = new SolidColorBrush(Color.FromRgb(18, 22, 54)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(82, 72, 148)),
                BorderThickness = new Thickness(1)
            };

            tabs.Items.Add(MakeTab("💬 AI 对话", BuildAiTab()));
            tabs.Items.Add(MakeTab("✨ 交互与外观", BuildInteractionTab()));
            tabs.Items.Add(MakeTab("🔊 语音与热键", BuildSpeechAndHotkeyTab()));
            tabs.Items.Add(MakeTab("🚀 快捷启动", BuildShortcutsTab()));

            root.Children.Add(tabs);
            Content = root;
        }

        private static TabItem MakeTab(string header, UIElement content)
        {
            return new TabItem
            {
                Header = header,
                FontSize = 12.2,
                Padding = new Thickness(10, 5, 10, 5),
                Content = new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = content,
                    Padding = new Thickness(14, 10, 14, 14)
                }
            };
        }

        private UIElement BuildAiTab()
        {
            var stack = new StackPanel();
            stack.Children.Add(MakeSectionTitle("✦ AI 问答与截图识图配置", Color.FromRgb(180, 133, 255)));

            stack.Children.Add(MakeLabel("工作模式："));
            _cbProvider = new ComboBox { FontSize = 12.2, Padding = new Thickness(6, 4, 6, 4) };
            _cbProvider.Items.Add("免 API 快捷直达（复制内容/截图并打开桌面 Gemini）");
            _cbProvider.Items.Add("OpenAI 兼容接口（中转站 / DeepSeek / 本地 Ollama）");
            _cbProvider.Items.Add("Google Gemini 原生 API（支持文字 + 截图识图）");
            _cbProvider.SelectionChanged += (_, _) => LoadProviderInputs(_cbProvider.SelectedIndex);
            stack.Children.Add(_cbProvider);

            _lblBase = MakeLabel("Base URL（接口地址）：");
            stack.Children.Add(_lblBase);
            _tbBaseUrl = MakeTextBox();
            stack.Children.Add(_tbBaseUrl);

            _lblKey = MakeLabel("API Key（本地 Ollama 可留空）：");
            stack.Children.Add(_lblKey);
            _pbApiKey = MakePasswordBox();
            stack.Children.Add(_pbApiKey);

            _lblModel = MakeLabel("模型名称（Model）：");
            stack.Children.Add(_lblModel);
            _tbModel = MakeTextBox();
            stack.Children.Add(_tbModel);

            var numRow = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            numRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            numRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            numRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var pTok = new StackPanel();
            pTok.Children.Add(MakeLabel("最大回复长度 (Max Tokens)："));
            _tbMaxTokens = MakeTextBox("建议 512~2048");
            pTok.Children.Add(_tbMaxTokens);
            Grid.SetColumn(pTok, 0);
            numRow.Children.Add(pTok);

            var pMem = new StackPanel();
            pMem.Children.Add(MakeLabel("短期多轮记忆轮数 (0=单轮)："));
            _tbMemoryTurns = MakeTextBox("建议 4~8 轮");
            pMem.Children.Add(_tbMemoryTurns);
            Grid.SetColumn(pMem, 2);
            numRow.Children.Add(pMem);
            stack.Children.Add(numRow);

            _chkStreaming = MakeCheck("启用 SSE 流式打字机输出（实时吐字 + 支持中途停止）");
            stack.Children.Add(_chkStreaming);

            stack.Children.Add(MakeLabel("人设提示词（System Prompt）："));
            _tbSysPrompt = MakeTextBox();
            _tbSysPrompt.AcceptsReturn = true;
            _tbSysPrompt.TextWrapping = TextWrapping.Wrap;
            _tbSysPrompt.Height = 64;
            stack.Children.Add(_tbSysPrompt);

            var testRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 2) };
            _btnTestAi = MakeBtn("⚡ 测试当前配置连接", false);
            _btnTestAi.Click += (_, _) => _ = TestAiConnectionAsync();
            testRow.Children.Add(_btnTestAi);
            _lblTestResult = new TextBlock
            {
                VerticalAlignment = VerticalAlignment.Center,
                FontSize = 11.8,
                Foreground = new SolidColorBrush(Color.FromRgb(170, 220, 255)),
                TextWrapping = TextWrapping.Wrap,
                MaxWidth = 300
            };
            testRow.Children.Add(_lblTestResult);
            stack.Children.Add(testRow);

            return stack;
        }

        private UIElement BuildInteractionTab()
        {
            var stack = new StackPanel();
            stack.Children.Add(MakeSectionTitle("✦ 桌面联动与活人感表现", Color.FromRgb(126, 224, 255)));

            _chkSnap = MakeCheck("窗口顶部自动吸附坐姿 + 屏幕左右边缘探头（多屏适配）");
            _chkFullscreen = MakeCheck("同屏全屏看视频 / 打游戏 / 放 PPT 时自动隐身（0 FPS 省电）");
            _chkEyeFollow = MakeCheck("鼠标靠近时柔和微倾注视跟随（远离自动回正省电）");
            _chkBlink = MakeCheck("自然眨眼动画（皮肤包含 idle_blink 帧时自动启用）");
            _chkPerf = MakeCheck("电脑性能雷达：高负载敲键盘 + 大任务跑完自动通知");
            _chkPerfBadge = MakeCheck("脚边常驻显示极简 CPU / RAM 状态小角标");
            _chkAudio = MakeCheck("系统听歌自动联动：戴耳机随节拍摇摆（支持耳机热切换）");
            _chkBattery = MakeCheck("笔记本电量提醒（<20% 告急 / 充电欢呼）& 深夜护眼关怀");
            _chkAutoStart = MakeCheck("随 Windows 开机自动启动");

            stack.Children.Add(_chkSnap);
            stack.Children.Add(_chkFullscreen);
            stack.Children.Add(_chkEyeFollow);
            stack.Children.Add(_chkBlink);
            stack.Children.Add(_chkPerf);
            stack.Children.Add(_chkPerfBadge);
            stack.Children.Add(_chkAudio);
            stack.Children.Add(_chkBattery);
            stack.Children.Add(_chkAutoStart);

            stack.Children.Add(MakeLabel("番茄钟默认专注时长："));
            _cbPomodoroMin = new ComboBox { Width = 180, HorizontalAlignment = HorizontalAlignment.Left, FontSize = 12.2 };
            _cbPomodoroMin.Items.Add("15 分钟（轻量冲刺）");
            _cbPomodoroMin.Items.Add("25 分钟（标准番茄）");
            _cbPomodoroMin.Items.Add("45 分钟（深度专注）");
            stack.Children.Add(_cbPomodoroMin);

            var folderRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) };
            var bDiag = MakeBtn("✏ 编辑台词库 (dialogues.json)", false);
            bDiag.Click += (_, _) => OpenFileSafe(Path.Combine(_baseDir, "config", "dialogues.json"));
            var bSkin = MakeBtn("👗 打开皮肤目录 (skins/)", false);
            bSkin.Click += (_, _) => OpenFileSafe(Path.Combine(_baseDir, "skins"));
            folderRow.Children.Add(bDiag);
            folderRow.Children.Add(bSkin);
            stack.Children.Add(folderRow);

            return stack;
        }

        private UIElement BuildSpeechAndHotkeyTab()
        {
            var stack = new StackPanel();
            stack.Children.Add(MakeSectionTitle("✦ 语音朗读引擎 (TTS)", Color.FromRgb(180, 133, 255)));

            _chkTtsAuto = MakeCheck("AI 回复完成后自动朗读（关闭时仍可在气泡右上角点 🔊 手动朗读）");
            stack.Children.Add(_chkTtsAuto);

            stack.Children.Add(MakeLabel("语音引擎："));
            _cbTtsProvider = new ComboBox { FontSize = 12.2, Padding = new Thickness(6, 4, 6, 4) };
            _cbTtsProvider.Items.Add("本机 Windows 离线语音（推荐 · 零费用零延迟，支持 Yaoyao）");
            _cbTtsProvider.Items.Add("OpenAI 兼容语音接口（/v1/audio/speech · 支持 GPT-SoVITS / CosyVoice）");
            _cbTtsProvider.SelectionChanged += (_, _) => UpdateTtsPanels();
            stack.Children.Add(_cbTtsProvider);

            // Local OneCore/SAPI panel
            _pnlLocalTts = new StackPanel();
            _pnlLocalTts.Children.Add(MakeLabel("本机可用音色（自动扫描 OneCore / SAPI）："));
            _cbLocalVoices = new ComboBox { FontSize = 12.2, Padding = new Thickness(6, 4, 6, 4) };
            foreach (string v in SpeechService.ListLocalVoices())
            {
                _cbLocalVoices.Items.Add(v);
            }
            _pnlLocalTts.Children.Add(_cbLocalVoices);
            stack.Children.Add(_pnlLocalTts);

            // Cloud/Gateway OpenAI TTS panel
            _pnlCloudTts = new StackPanel { Visibility = Visibility.Collapsed };
            _pnlCloudTts.Children.Add(MakeLabel("TTS Base URL（例如 https://api.openai.com/v1 或本地语音网关）："));
            _tbTtsBaseUrl = MakeTextBox();
            _pnlCloudTts.Children.Add(_tbTtsBaseUrl);
            _pnlCloudTts.Children.Add(MakeLabel("TTS API Key（本地服务可留空）："));
            _pbTtsApiKey = MakePasswordBox();
            _pnlCloudTts.Children.Add(_pbTtsApiKey);

            var cloudRow = new Grid();
            cloudRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cloudRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            cloudRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var cm = new StackPanel();
            cm.Children.Add(MakeLabel("模型 (Model)："));
            _tbTtsModel = MakeTextBox();
            cm.Children.Add(_tbTtsModel);
            Grid.SetColumn(cm, 0);
            cloudRow.Children.Add(cm);
            var cv = new StackPanel();
            cv.Children.Add(MakeLabel("音色 (Voice)："));
            _tbTtsCloudVoice = MakeTextBox();
            cv.Children.Add(_tbTtsCloudVoice);
            Grid.SetColumn(cv, 2);
            cloudRow.Children.Add(cv);
            _pnlCloudTts.Children.Add(cloudRow);
            stack.Children.Add(_pnlCloudTts);

            // Rate & Volume sliders
            var sliderGrid = new Grid { Margin = new Thickness(0, 6, 0, 4) };
            sliderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            sliderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            sliderGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var ratePanel = new StackPanel();
            ratePanel.Children.Add(MakeLabel("本地朗读语速 (-3 慢 ~ +3 快)："));
            _slTtsRate = new Slider { Minimum = -3, Maximum = 3, TickFrequency = 1, IsSnapToTickEnabled = true };
            ratePanel.Children.Add(_slTtsRate);
            Grid.SetColumn(ratePanel, 0);
            sliderGrid.Children.Add(ratePanel);

            var volPanel = new StackPanel();
            volPanel.Children.Add(MakeLabel("朗读音量 (20 ~ 100)："));
            _slTtsVol = new Slider { Minimum = 20, Maximum = 100, TickFrequency = 10, IsSnapToTickEnabled = true };
            volPanel.Children.Add(_slTtsVol);
            Grid.SetColumn(volPanel, 2);
            sliderGrid.Children.Add(volPanel);
            stack.Children.Add(sliderGrid);

            var ttsBtnRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 8) };
            var btnPreviewTts = MakeBtn("🔊 试听一句", false);
            btnPreviewTts.Click += (_, _) => _ = PreviewTtsAsync();
            var btnStopTts = MakeBtn("⏹ 停止试听", false);
            btnStopTts.Click += (_, _) => _speech.Stop();
            ttsBtnRow.Children.Add(btnPreviewTts);
            ttsBtnRow.Children.Add(btnStopTts);
            stack.Children.Add(ttsBtnRow);

            // Global Hotkey recorder
            stack.Children.Add(MakeSectionTitle("✦ 全局快捷键自定义（点击框内直接按组合键）", Color.FromRgb(126, 224, 255)));

            var hkGrid = new Grid();
            hkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            hkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
            hkGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var pHkAi = new StackPanel();
            pHkAi.Children.Add(MakeLabel("唤起 AI 提问快捷键："));
            _tbHotkeyAi = MakeHotkeyRecorderBox();
            pHkAi.Children.Add(_tbHotkeyAi);
            Grid.SetColumn(pHkAi, 0);
            hkGrid.Children.Add(pHkAi);

            var pHkSnip = new StackPanel();
            pHkSnip.Children.Add(MakeLabel("框选屏幕截图提问快捷键："));
            _tbHotkeySnip = MakeHotkeyRecorderBox();
            pHkSnip.Children.Add(_tbHotkeySnip);
            Grid.SetColumn(pHkSnip, 2);
            hkGrid.Children.Add(pHkSnip);
            stack.Children.Add(hkGrid);

            _lblHotkeyHint = new TextBlock
            {
                Text = "提示：需包含 Ctrl / Alt / Shift 之一加普通按键（如 Alt+G、Ctrl+Shift+S）。",
                Foreground = new SolidColorBrush(Color.FromRgb(156, 154, 206)),
                FontSize = 11.2,
                Margin = new Thickness(0, 5, 0, 0)
            };
            stack.Children.Add(_lblHotkeyHint);

            return stack;
        }

        private TextBox MakeHotkeyRecorderBox()
        {
            var tb = MakeTextBox("点此直接按下快捷键组合");
            tb.IsReadOnly = true;
            tb.Cursor = Cursors.Hand;
            tb.PreviewKeyDown += (_, e) =>
            {
                e.Handled = true;
                Key key = e.Key == Key.System ? e.SystemKey : e.Key;
                if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
                    or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin)
                {
                    return;
                }

                var parts = new List<string>();
                ModifierKeys mods = Keyboard.Modifiers;
                if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
                if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
                if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
                if ((mods & ModifierKeys.Windows) != 0) parts.Add("Win");

                if (parts.Count == 0)
                {
                    _lblHotkeyHint.Text = "⚠ 请配合 Ctrl / Alt / Shift 组合键一起按下哦～";
                    return;
                }

                string keyName = key.ToString();
                if (keyName.Length == 2 && keyName[0] == 'D' && char.IsDigit(keyName[1]))
                {
                    keyName = keyName.Substring(1);
                }
                parts.Add(keyName);
                string candidate = string.Join("+", parts);

                if (HotkeyManager.TryParse(candidate, out HotkeySpec spec))
                {
                    tb.Text = spec.Display;
                    _lblHotkeyHint.Text = $"✓ 已录入快捷键：{spec.Display}（保存后立即生效）";
                }
                else
                {
                    _lblHotkeyHint.Text = $"⚠ 暂不支持按键 {keyName}，请换字母或数字键试试。";
                }
            };
            return tb;
        }

        private UIElement BuildShortcutsTab()
        {
            var stack = new StackPanel();
            stack.Children.Add(MakeSectionTitle("✦ 快捷启动菜单可视化管理", Color.FromRgb(180, 133, 255)));

            _lbShortcuts = new ListBox
            {
                Height = 195,
                Background = new SolidColorBrush(Color.FromRgb(22, 27, 62)),
                Foreground = new SolidColorBrush(Color.FromRgb(236, 232, 255)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(95, 84, 165)),
                BorderThickness = new Thickness(1),
                ItemsSource = _shortcutItems
            };
            _lbShortcuts.DisplayMemberPath = "name";
            _lbShortcuts.SelectionChanged += (_, _) =>
            {
                if (_lbShortcuts.SelectedItem is ShortcutItem item)
                {
                    _tbScIcon.Text = item.icon;
                    _tbScName.Text = item.name;
                    _tbScTarget.Text = item.target;
                }
            };
            stack.Children.Add(_lbShortcuts);

            var moveRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 7, 0, 4) };
            var btnUp = MakeBtn("↑ 上移", false);
            btnUp.Click += (_, _) => MoveSelectedShortcut(-1);
            var btnDown = MakeBtn("↓ 下移", false);
            btnDown.Click += (_, _) => MoveSelectedShortcut(1);
            var btnDel = MakeBtn("🗑 删除选中", false);
            btnDel.Click += (_, _) =>
            {
                if (_lbShortcuts.SelectedIndex >= 0) _shortcutItems.RemoveAt(_lbShortcuts.SelectedIndex);
            };
            moveRow.Children.Add(btnUp);
            moveRow.Children.Add(btnDown);
            moveRow.Children.Add(btnDel);
            stack.Children.Add(moveRow);

            var editGrid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
            editGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(76) });
            editGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) });
            editGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            var pIcon = new StackPanel();
            pIcon.Children.Add(MakeLabel("图标 Emoji："));
            _tbScIcon = MakeTextBox("例如 🚀");
            pIcon.Children.Add(_tbScIcon);
            Grid.SetColumn(pIcon, 0);
            editGrid.Children.Add(pIcon);

            var pName = new StackPanel();
            pName.Children.Add(MakeLabel("显示名称："));
            _tbScName = MakeTextBox("例如 VS Code / 我的项目");
            pName.Children.Add(_tbScName);
            Grid.SetColumn(pName, 2);
            editGrid.Children.Add(pName);
            stack.Children.Add(editGrid);

            stack.Children.Add(MakeLabel("目标程序路径 / 文件夹 / 网址："));
            var targetDock = new DockPanel();
            var btnBrowse = MakeBtn("浏览…", false);
            btnBrowse.Margin = new Thickness(6, 0, 0, 0);
            btnBrowse.Click += (_, _) =>
            {
                var ofd = new OpenFileDialog { Title = "选择快捷启动的程序或文件" };
                if (ofd.ShowDialog() == true) _tbScTarget.Text = ofd.FileName;
            };
            DockPanel.SetDock(btnBrowse, Dock.Right);
            targetDock.Children.Add(btnBrowse);
            _tbScTarget = MakeTextBox("例如 notepad.exe 或 https://github.com");
            targetDock.Children.Add(_tbScTarget);
            stack.Children.Add(targetDock);

            var actRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var btnAdd = MakeBtn("➕ 添加新项", true);
            btnAdd.Click += (_, _) =>
            {
                string name = _tbScName.Text.Trim();
                string target = _tbScTarget.Text.Trim();
                if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(target)) return;
                _shortcutItems.Add(new ShortcutItem
                {
                    icon = string.IsNullOrWhiteSpace(_tbScIcon.Text) ? "▸" : _tbScIcon.Text.Trim(),
                    name = name,
                    target = target
                });
                _tbScName.Text = "";
                _tbScTarget.Text = "";
            };
            var btnUpdate = MakeBtn("✔ 更新选中项", false);
            btnUpdate.Click += (_, _) =>
            {
                int idx = _lbShortcuts.SelectedIndex;
                if (idx < 0) return;
                _shortcutItems[idx] = new ShortcutItem
                {
                    icon = string.IsNullOrWhiteSpace(_tbScIcon.Text) ? "▸" : _tbScIcon.Text.Trim(),
                    name = _tbScName.Text.Trim(),
                    target = _tbScTarget.Text.Trim()
                };
                _lbShortcuts.SelectedIndex = idx;
            };
            actRow.Children.Add(btnAdd);
            actRow.Children.Add(btnUpdate);
            stack.Children.Add(actRow);

            return stack;
        }

        private void MoveSelectedShortcut(int delta)
        {
            int idx = _lbShortcuts.SelectedIndex;
            int next = idx + delta;
            if (idx < 0 || next < 0 || next >= _shortcutItems.Count) return;
            _shortcutItems.Move(idx, next);
            _lbShortcuts.SelectedIndex = next;
        }

        private void LoadFields()
        {
            string prov = (_cfg.Ai.provider ?? "direct").ToLowerInvariant();
            _cbProvider.SelectedIndex = prov == "gemini" ? 2 : (prov == "openai" ? 1 : 0);
            LoadProviderInputs(_cbProvider.SelectedIndex);
            _tbMaxTokens.Text = (_cfg.Ai.maxTokens > 0 ? _cfg.Ai.maxTokens : 1024).ToString();
            _tbMemoryTurns.Text = Math.Max(0, _cfg.Ai.memoryTurns).ToString();
            _chkStreaming.IsChecked = _cfg.Ai.enableStreaming;
            _tbSysPrompt.Text = _cfg.Ai.systemPrompt ?? "";

            _chkSnap.IsChecked = _cfg.Settings.windowSnap;
            _chkFullscreen.IsChecked = _cfg.Settings.fullscreenHide;
            _chkEyeFollow.IsChecked = _cfg.Settings.enableEyeFollow;
            _chkBlink.IsChecked = _cfg.Settings.enableBlink;
            _chkPerf.IsChecked = _cfg.Settings.perfRadar;
            _chkPerfBadge.IsChecked = _cfg.Settings.showPerfBadge;
            _chkAudio.IsChecked = _cfg.Settings.audioReact;
            _chkBattery.IsChecked = _cfg.Settings.batteryCare;
            _chkAutoStart.IsChecked = _cfg.GetAutoStartEnabled();
            _cbPomodoroMin.SelectedIndex = _cfg.Settings.pomodoroMinutes <= 15 ? 0 : (_cfg.Settings.pomodoroMinutes >= 45 ? 2 : 1);

            // Speech & Hotkeys
            _chkTtsAuto.IsChecked = _cfg.Settings.ttsEnabled;
            bool isOpenAiTts = string.Equals(_cfg.Settings.ttsProvider, "openai", StringComparison.OrdinalIgnoreCase);
            _cbTtsProvider.SelectedIndex = isOpenAiTts ? 1 : 0;
            UpdateTtsPanels();

            // Select matching local voice
            string targetVoice = _cfg.Settings.ttsVoice ?? "Yaoyao";
            int matchedIdx = -1;
            for (int i = 0; i < _cbLocalVoices.Items.Count; i++)
            {
                if (_cbLocalVoices.Items[i]?.ToString()?.Contains(targetVoice, StringComparison.OrdinalIgnoreCase) == true)
                {
                    matchedIdx = i;
                    break;
                }
            }
            if (matchedIdx >= 0) _cbLocalVoices.SelectedIndex = matchedIdx;
            else if (_cbLocalVoices.Items.Count > 0) _cbLocalVoices.SelectedIndex = 0;

            _tbTtsBaseUrl.Text = _cfg.Settings.ttsBaseUrl ?? "";
            _pbTtsApiKey.Password = _cfg.Settings.ttsApiKey ?? "";
            _tbTtsModel.Text = string.IsNullOrWhiteSpace(_cfg.Settings.ttsModel) ? "tts-1" : _cfg.Settings.ttsModel;
            _tbTtsCloudVoice.Text = string.IsNullOrWhiteSpace(_cfg.Settings.ttsVoice) ? "alloy" : _cfg.Settings.ttsVoice;
            _slTtsRate.Value = Math.Clamp(_cfg.Settings.ttsRate, -3, 3);
            _slTtsVol.Value = Math.Clamp(_cfg.Settings.ttsVolume, 20, 100);

            _tbHotkeyAi.Text = _cfg.Settings.hotkeyAi;
            _tbHotkeySnip.Text = _cfg.Settings.hotkeySnip;

            _shortcutItems.Clear();
            foreach (ShortcutItem item in _cfg.Shortcuts.items)
            {
                _shortcutItems.Add(new ShortcutItem { icon = item.icon, name = item.name, target = item.target });
            }
        }

        private void LoadProviderInputs(int idx)
        {
            if (idx == 0)
            {
                _lblBase.Text = "直达打开目标（留空默认自动打开桌面 Gemini.lnk 或网页版）：";
                _tbBaseUrl.Text = _cfg.Ai.directTarget ?? "";
                _lblKey.Visibility = Visibility.Collapsed;
                _pbApiKey.Visibility = Visibility.Collapsed;
                _lblModel.Visibility = Visibility.Collapsed;
                _tbModel.Visibility = Visibility.Collapsed;
            }
            else if (idx == 2)
            {
                _lblBase.Text = "Gemini Base URL：";
                _tbBaseUrl.Text = _cfg.Ai.geminiBaseUrl ?? "https://generativelanguage.googleapis.com/v1beta";
                _lblKey.Text = "Google AI Studio API Key：";
                _pbApiKey.Password = _cfg.Ai.geminiApiKey ?? "";
                _lblModel.Text = "Gemini 模型名称：";
                _tbModel.Text = _cfg.Ai.geminiModel ?? "gemini-2.5-flash";
                _lblKey.Visibility = Visibility.Visible;
                _pbApiKey.Visibility = Visibility.Visible;
                _lblModel.Visibility = Visibility.Visible;
                _tbModel.Visibility = Visibility.Visible;
            }
            else
            {
                _lblBase.Text = "OpenAI 兼容 Base URL：";
                _tbBaseUrl.Text = _cfg.Ai.baseUrl ?? "https://api.openai.com/v1";
                _lblKey.Text = "API Key（本地 Ollama 可留空）：";
                _pbApiKey.Password = _cfg.Ai.apiKey ?? "";
                _lblModel.Text = "模型名称（Model）：";
                _tbModel.Text = _cfg.Ai.model ?? "gpt-4o-mini";
                _lblKey.Visibility = Visibility.Visible;
                _pbApiKey.Visibility = Visibility.Visible;
                _lblModel.Visibility = Visibility.Visible;
                _tbModel.Visibility = Visibility.Visible;
            }
        }

        private void UpdateTtsPanels()
        {
            bool cloud = _cbTtsProvider.SelectedIndex == 1;
            _pnlLocalTts.Visibility = cloud ? Visibility.Collapsed : Visibility.Visible;
            _pnlCloudTts.Visibility = cloud ? Visibility.Visible : Visibility.Collapsed;
        }

        private AiConfig BuildPreviewAiConfig()
        {
            var tmp = new AiConfig
            {
                directTarget = _cfg.Ai.directTarget,
                baseUrl = _cfg.Ai.baseUrl,
                apiKey = _cfg.Ai.apiKey,
                model = _cfg.Ai.model,
                geminiBaseUrl = _cfg.Ai.geminiBaseUrl,
                geminiApiKey = _cfg.Ai.geminiApiKey,
                geminiModel = _cfg.Ai.geminiModel
            };
            int idx = _cbProvider.SelectedIndex;
            if (idx == 0)
            {
                tmp.provider = "direct";
                tmp.directTarget = _tbBaseUrl.Text.Trim();
            }
            else if (idx == 2)
            {
                tmp.provider = "gemini";
                tmp.geminiBaseUrl = _tbBaseUrl.Text.Trim();
                tmp.geminiApiKey = _pbApiKey.Password.Trim();
                tmp.geminiModel = _tbModel.Text.Trim();
            }
            else
            {
                tmp.provider = "openai";
                tmp.baseUrl = _tbBaseUrl.Text.Trim();
                tmp.apiKey = _pbApiKey.Password.Trim();
                tmp.model = _tbModel.Text.Trim();
            }
            return tmp;
        }

        private async System.Threading.Tasks.Task TestAiConnectionAsync()
        {
            _btnTestAi.IsEnabled = false;
            _lblTestResult.Foreground = new SolidColorBrush(Color.FromRgb(170, 220, 255));
            _lblTestResult.Text = "正在测试连接…";

            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(18));
                (bool ok, string msg) = await _ai.TestConnectionAsync(BuildPreviewAiConfig(), cts.Token);
                _lblTestResult.Foreground = new SolidColorBrush(ok
                    ? Color.FromRgb(124, 242, 168)
                    : Color.FromRgb(255, 136, 156));
                _lblTestResult.Text = (ok ? "✓ " : "✗ ") + msg;
            }
            finally
            {
                _btnTestAi.IsEnabled = true;
            }
        }

        private async System.Threading.Tasks.Task PreviewTtsAsync()
        {
            var tmp = new PetSettings
            {
                ttsProvider = _cbTtsProvider.SelectedIndex == 1 ? "openai" : "winrt",
                ttsVoice = _cbTtsProvider.SelectedIndex == 1
                    ? _tbTtsCloudVoice.Text.Trim()
                    : (_cbLocalVoices.SelectedItem?.ToString() ?? "Yaoyao"),
                ttsBaseUrl = _tbTtsBaseUrl.Text.Trim(),
                ttsApiKey = _pbTtsApiKey.Password.Trim(),
                ttsModel = _tbTtsModel.Text.Trim(),
                ttsRate = (int)Math.Round(_slTtsRate.Value),
                ttsVolume = (int)Math.Round(_slTtsVol.Value)
            };
            await _speech.SpeakAsync(tmp, "你好呀！我是住在你桌面上的 Gemini 娘，语音引擎测试成功啦！");
        }

        private void SaveAndClose()
        {
            int idx = _cbProvider.SelectedIndex;
            if (idx == 0)
            {
                _cfg.Ai.provider = "direct";
                _cfg.Ai.directTarget = _tbBaseUrl.Text.Trim();
            }
            else if (idx == 2)
            {
                _cfg.Ai.provider = "gemini";
                _cfg.Ai.geminiBaseUrl = _tbBaseUrl.Text.Trim();
                _cfg.Ai.geminiApiKey = _pbApiKey.Password.Trim();
                _cfg.Ai.geminiModel = _tbModel.Text.Trim();
            }
            else
            {
                _cfg.Ai.provider = "openai";
                _cfg.Ai.baseUrl = _tbBaseUrl.Text.Trim();
                _cfg.Ai.apiKey = _pbApiKey.Password.Trim();
                _cfg.Ai.model = _tbModel.Text.Trim();
            }
            if (int.TryParse(_tbMaxTokens.Text.Trim(), out int maxTok)) _cfg.Ai.maxTokens = Math.Clamp(maxTok, 128, 8192);
            if (int.TryParse(_tbMemoryTurns.Text.Trim(), out int memTurns)) _cfg.Ai.memoryTurns = Math.Clamp(memTurns, 0, 20);
            _cfg.Ai.enableStreaming = _chkStreaming.IsChecked == true;
            _cfg.Ai.systemPrompt = _tbSysPrompt.Text.Trim();
            _cfg.SaveAi();

            _cfg.Settings.windowSnap = _chkSnap.IsChecked == true;
            _cfg.Settings.fullscreenHide = _chkFullscreen.IsChecked == true;
            _cfg.Settings.enableEyeFollow = _chkEyeFollow.IsChecked == true;
            _cfg.Settings.enableBlink = _chkBlink.IsChecked == true;
            _cfg.Settings.perfRadar = _chkPerf.IsChecked == true;
            _cfg.Settings.showPerfBadge = _chkPerfBadge.IsChecked == true;
            _cfg.Settings.audioReact = _chkAudio.IsChecked == true;
            _cfg.Settings.batteryCare = _chkBattery.IsChecked == true;
            _cfg.Settings.pomodoroMinutes = _cbPomodoroMin.SelectedIndex switch { 0 => 15, 2 => 45, _ => 25 };

            _cfg.Settings.ttsEnabled = _chkTtsAuto.IsChecked == true;
            _cfg.Settings.ttsProvider = _cbTtsProvider.SelectedIndex == 1 ? "openai" : "winrt";
            _cfg.Settings.ttsVoice = _cbTtsProvider.SelectedIndex == 1
                ? _tbTtsCloudVoice.Text.Trim()
                : (_cbLocalVoices.SelectedItem?.ToString() ?? "Yaoyao");
            _cfg.Settings.ttsBaseUrl = _tbTtsBaseUrl.Text.Trim();
            _cfg.Settings.ttsApiKey = _pbTtsApiKey.Password.Trim();
            _cfg.Settings.ttsModel = _tbTtsModel.Text.Trim();
            _cfg.Settings.ttsRate = (int)Math.Round(_slTtsRate.Value);
            _cfg.Settings.ttsVolume = (int)Math.Round(_slTtsVol.Value);

            if (HotkeyManager.TryParse(_tbHotkeyAi.Text, out HotkeySpec hkAi)) _cfg.Settings.hotkeyAi = hkAi.Display;
            if (HotkeyManager.TryParse(_tbHotkeySnip.Text, out HotkeySpec hkSnip)) _cfg.Settings.hotkeySnip = hkSnip.Display;

            _cfg.SetAutoStart(_chkAutoStart.IsChecked == true, _exePath);
            _cfg.SaveSettings();

            _cfg.Shortcuts.items.Clear();
            foreach (ShortcutItem item in _shortcutItems)
            {
                _cfg.Shortcuts.items.Add(item);
            }
            _cfg.SaveShortcuts();

            Saved = true;
            DialogResult = true;
            Close();
        }

        private static void OpenFileSafe(string target)
        {
            try { Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true }); } catch { }
        }
    }
}

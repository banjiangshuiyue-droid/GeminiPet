using System;
using System.IO;
using System.Windows.Threading;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace GeminiPet.UI
{
    public sealed class TrayCallbacks
    {
        public required Action OnDoubleClick { get; init; }
        public required Action OnAskAi { get; init; }
        public required Action OnSnipAi { get; init; }
        public required Action OnOpenSettings { get; init; }
        public required Action OnResetPosition { get; init; }
        public required Action<bool> OnToggleTopmost { get; init; }
        public required Action<bool> OnToggleAutoWalk { get; init; }
        public required Action<bool> OnToggleClickThrough { get; init; }
        public required Action OnTogglePomodoro { get; init; }
        public required Action OnExit { get; init; }
    }

    /// <summary>
    /// Encapsulates the Windows system tray icon and synchronizes check states with PetWindow.
    /// </summary>
    public sealed class TrayManager : IDisposable
    {
        private readonly Dispatcher _dispatcher;
        private readonly Forms.NotifyIcon _trayIcon;
        private readonly Forms.ToolStripMenuItem _topmostItem;
        private readonly Forms.ToolStripMenuItem _walkItem;
        private readonly Forms.ToolStripMenuItem _clickThroughItem;
        private readonly Forms.ToolStripMenuItem _pomodoroItem;
        private readonly Forms.ToolStripMenuItem _askAiItem;
        private readonly Forms.ToolStripMenuItem _snipAiItem;
        private Drawing.Icon? _ownedIcon;

        public TrayManager(
            Dispatcher dispatcher,
            string? iconPath,
            bool topmost,
            bool autoWalk,
            string aiHotkeyLabel,
            string snipHotkeyLabel,
            TrayCallbacks callbacks)
        {
            _dispatcher = dispatcher;
            _trayIcon = new Forms.NotifyIcon
            {
                Text = "Gemini 娘桌面宠物 v3.0",
                Visible = true
            };
            SetIcon(iconPath);

            _trayIcon.DoubleClick += (_, _) => _dispatcher.Invoke(callbacks.OnDoubleClick);

            var tm = new Forms.ContextMenuStrip();

            _askAiItem = new Forms.ToolStripMenuItem($"💬 问 Gemini 娘 ({aiHotkeyLabel})");
            _askAiItem.Click += (_, _) => _dispatcher.Invoke(callbacks.OnAskAi);
            tm.Items.Add(_askAiItem);

            _snipAiItem = new Forms.ToolStripMenuItem($"📷 框选截图提问 ({snipHotkeyLabel})");
            _snipAiItem.Click += (_, _) => _dispatcher.Invoke(callbacks.OnSnipAi);
            tm.Items.Add(_snipAiItem);

            var tSet = new Forms.ToolStripMenuItem("⚙ 完整设置");
            tSet.Click += (_, _) => _dispatcher.Invoke(callbacks.OnOpenSettings);
            tm.Items.Add(tSet);

            var tShow = new Forms.ToolStripMenuItem("回到右下角 / 唤出");
            tShow.Click += (_, _) => _dispatcher.Invoke(callbacks.OnResetPosition);
            tm.Items.Add(tShow);

            _topmostItem = new Forms.ToolStripMenuItem("始终置顶") { Checked = topmost, CheckOnClick = true };
            _topmostItem.Click += (_, _) => _dispatcher.Invoke(() => callbacks.OnToggleTopmost(_topmostItem.Checked));
            tm.Items.Add(_topmostItem);

            _walkItem = new Forms.ToolStripMenuItem("桌面漫步模式") { Checked = autoWalk, CheckOnClick = true };
            _walkItem.Click += (_, _) => _dispatcher.Invoke(() => callbacks.OnToggleAutoWalk(_walkItem.Checked));
            tm.Items.Add(_walkItem);

            _clickThroughItem = new Forms.ToolStripMenuItem("鼠标穿透") { Checked = false, CheckOnClick = true };
            _clickThroughItem.Click += (_, _) => _dispatcher.Invoke(() => callbacks.OnToggleClickThrough(_clickThroughItem.Checked));
            tm.Items.Add(_clickThroughItem);

            _pomodoroItem = new Forms.ToolStripMenuItem("开启 25 分钟番茄钟 🍅");
            _pomodoroItem.Click += (_, _) => _dispatcher.Invoke(callbacks.OnTogglePomodoro);
            tm.Items.Add(_pomodoroItem);

            tm.Items.Add(new Forms.ToolStripSeparator());

            var tExit = new Forms.ToolStripMenuItem("退出桌宠");
            tExit.Click += (_, _) => _dispatcher.Invoke(callbacks.OnExit);
            tm.Items.Add(tExit);

            _trayIcon.ContextMenuStrip = tm;
        }

        public void SetIcon(string? iconPath)
        {
            if (!string.IsNullOrEmpty(iconPath) && File.Exists(iconPath))
            {
                try
                {
                    var next = new Drawing.Icon(iconPath);
                    _trayIcon.Icon = next;
                    _ownedIcon?.Dispose();
                    _ownedIcon = next;
                    return;
                }
                catch { }
            }
            _trayIcon.Icon = Drawing.SystemIcons.Application;
        }

        public void UpdateHotkeyLabels(string aiHotkey, string snipHotkey)
        {
            _askAiItem.Text = $"💬 问 Gemini 娘 ({aiHotkey})";
            _snipAiItem.Text = $"📷 框选截图提问 ({snipHotkey})";
        }

        public void SyncTopmost(bool value) => _topmostItem.Checked = value;
        public void SyncAutoWalk(bool value) => _walkItem.Checked = value;
        public void SyncClickThrough(bool value) => _clickThroughItem.Checked = value;
        public void SyncPomodoroLabel(string label) => _pomodoroItem.Text = label;

        public void Dispose()
        {
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            _ownedIcon?.Dispose();
            _ownedIcon = null;
        }
    }
}

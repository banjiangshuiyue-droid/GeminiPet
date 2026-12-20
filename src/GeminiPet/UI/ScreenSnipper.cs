using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms = System.Windows.Forms;
using WpfBrushes = System.Windows.Media.Brushes;
using WpfColor = System.Windows.Media.Color;
using WpfPoint = System.Windows.Point;
using WpfRectangle = System.Windows.Shapes.Rectangle;

namespace GeminiPet.UI
{
    public class SnipResult
    {
        public byte[] JpegBytes { get; init; } = Array.Empty<byte>();
        public BitmapSource? PreviewBitmap { get; init; }
        public int PixelWidth { get; init; }
        public int PixelHeight { get; init; }
    }

    /// <summary>
    /// Multi-monitor, mixed-DPI aware full-virtual-screen drag-to-capture snipping overlay.
    /// Uses physical screen coordinates via PointToScreen so cropping is pixel-exact across monitors.
    /// </summary>
    public class ScreenSnipperWindow : Window
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_SHOWWINDOW = 0x0040;

        private readonly Bitmap _fullScreenBmp;
        private readonly System.Drawing.Rectangle _virtualPx;

        private Canvas _canvas = null!;
        private WpfRectangle _selRect = null!;
        private bool _dragging;
        private WpfPoint _startDip;
        private WpfPoint _startScreenPx;

        public SnipResult? Result { get; private set; }

        public ScreenSnipperWindow()
        {
            _virtualPx = Forms.SystemInformation.VirtualScreen;
            int pxW = Math.Max(1, _virtualPx.Width);
            int pxH = Math.Max(1, _virtualPx.Height);

            _fullScreenBmp = new Bitmap(pxW, pxH, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(_fullScreenBmp))
            {
                g.CopyFromScreen(_virtualPx.Left, _virtualPx.Top, 0, 0, new System.Drawing.Size(pxW, pxH), CopyPixelOperation.SourceCopy);
            }

            WindowStyle = WindowStyle.None;
            AllowsTransparency = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            ShowInTaskbar = false;
            Left = SystemParameters.VirtualScreenLeft;
            Top = SystemParameters.VirtualScreenTop;
            Width = SystemParameters.VirtualScreenWidth;
            Height = SystemParameters.VirtualScreenHeight;
            Cursor = Cursors.Cross;

            BuildOverlay();
            KeyDown += OnKeyDown;
            SourceInitialized += OnSourceInitialized;
        }

        private void OnSourceInitialized(object? sender, EventArgs e)
        {
            // Force exact physical virtual screen coverage even under mixed-DPI multi-monitor setups
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd != IntPtr.Zero)
            {
                SetWindowPos(hwnd, HWND_TOPMOST, _virtualPx.Left, _virtualPx.Top, _virtualPx.Width, _virtualPx.Height, SWP_SHOWWINDOW);
            }
        }

        private void BuildOverlay()
        {
            var grid = new Grid();

            var bgImg = new System.Windows.Controls.Image
            {
                Source = ToBitmapSource(_fullScreenBmp),
                Stretch = Stretch.Fill
            };
            grid.Children.Add(bgImg);

            // Soft midnight dim veil
            grid.Children.Add(new WpfRectangle
            {
                Fill = new SolidColorBrush(WpfColor.FromArgb(105, 8, 10, 28)),
                IsHitTestVisible = false
            });

            _canvas = new Canvas { Background = WpfBrushes.Transparent };
            _selRect = new WpfRectangle
            {
                Stroke = new SolidColorBrush(WpfColor.FromRgb(180, 133, 255)),
                StrokeThickness = 2.0,
                Fill = new SolidColorBrush(WpfColor.FromArgb(36, 154, 247, 255)),
                Visibility = Visibility.Collapsed
            };
            _canvas.Children.Add(_selRect);

            var hintBorder = new Border
            {
                Background = new SolidColorBrush(WpfColor.FromArgb(220, 16, 20, 50)),
                BorderBrush = new SolidColorBrush(WpfColor.FromArgb(190, 180, 133, 255)),
                BorderThickness = new Thickness(1.2),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(14, 7, 14, 7),
                IsHitTestVisible = false
            };
            var hint = new TextBlock
            {
                Text = "✦ 拖选任意屏幕区域让 Gemini 娘帮你识别/解答 · 按 Esc 或右键取消",
                Foreground = new SolidColorBrush(WpfColor.FromRgb(238, 235, 255)),
                FontFamily = new System.Windows.Media.FontFamily("Microsoft YaHei UI, Segoe UI"),
                FontSize = 13
            };
            hintBorder.Child = hint;

            // Place hint banner centered near the top of primary screen
            double primaryOffsetX = Math.Max(0, -SystemParameters.VirtualScreenLeft);
            double primaryOffsetY = Math.Max(0, -SystemParameters.VirtualScreenTop);
            Canvas.SetLeft(hintBorder, primaryOffsetX + Math.Max(20, (SystemParameters.PrimaryScreenWidth - 450) / 2.0));
            Canvas.SetTop(hintBorder, primaryOffsetY + 24);
            _canvas.Children.Add(hintBorder);

            _canvas.MouseLeftButtonDown += OnDown;
            _canvas.MouseMove += OnMove;
            _canvas.MouseLeftButtonUp += OnUp;
            _canvas.MouseRightButtonDown += (_, _) => { DialogResult = false; Close(); };

            grid.Children.Add(_canvas);
            Content = grid;
        }

        private void OnKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                DialogResult = false;
                Close();
            }
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            _dragging = true;
            _startDip = e.GetPosition(_canvas);
            _startScreenPx = PointToScreen(e.GetPosition(this));
            Canvas.SetLeft(_selRect, _startDip.X);
            Canvas.SetTop(_selRect, _startDip.Y);
            _selRect.Width = 0;
            _selRect.Height = 0;
            _selRect.Visibility = Visibility.Visible;
            _canvas.CaptureMouse();
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!_dragging) return;
            WpfPoint cur = e.GetPosition(_canvas);
            double x = Math.Min(_startDip.X, cur.X);
            double y = Math.Min(_startDip.Y, cur.Y);
            double w = Math.Abs(cur.X - _startDip.X);
            double h = Math.Abs(cur.Y - _startDip.Y);
            Canvas.SetLeft(_selRect, x);
            Canvas.SetTop(_selRect, y);
            _selRect.Width = w;
            _selRect.Height = h;
        }

        private void OnUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragging) return;
            _dragging = false;
            _canvas.ReleaseMouseCapture();

            WpfPoint endScreenPx = PointToScreen(e.GetPosition(this));
            double pxLeft = Math.Min(_startScreenPx.X, endScreenPx.X) - _virtualPx.Left;
            double pxTop = Math.Min(_startScreenPx.Y, endScreenPx.Y) - _virtualPx.Top;
            double pxWidth = Math.Abs(endScreenPx.X - _startScreenPx.X);
            double pxHeight = Math.Abs(endScreenPx.Y - _startScreenPx.Y);

            if (pxWidth < 12 || pxHeight < 12)
            {
                DialogResult = false;
                Close();
                return;
            }

            int px = Math.Clamp((int)Math.Round(pxLeft), 0, _fullScreenBmp.Width - 1);
            int py = Math.Clamp((int)Math.Round(pxTop), 0, _fullScreenBmp.Height - 1);
            int pw = Math.Clamp((int)Math.Round(pxWidth), 1, _fullScreenBmp.Width - px);
            int ph = Math.Clamp((int)Math.Round(pxHeight), 1, _fullScreenBmp.Height - py);

            using (var crop = _fullScreenBmp.Clone(new System.Drawing.Rectangle(px, py, pw, ph), _fullScreenBmp.PixelFormat))
            {
                int outW = crop.Width, outH = crop.Height;
                if (outW > 1280 || outH > 1280)
                {
                    double sc = Math.Min(1280.0 / outW, 1280.0 / outH);
                    outW = Math.Max(1, (int)Math.Round(outW * sc));
                    outH = Math.Max(1, (int)Math.Round(outH * sc));
                }

                using var resized = (outW != crop.Width || outH != crop.Height)
                    ? new Bitmap(crop, outW, outH)
                    : (Bitmap)crop.Clone();
                using var ms = new MemoryStream();
                resized.Save(ms, ImageFormat.Jpeg);
                Result = new SnipResult
                {
                    JpegBytes = ms.ToArray(),
                    PreviewBitmap = ToBitmapSource(resized),
                    PixelWidth = outW,
                    PixelHeight = outH
                };
            }

            DialogResult = true;
            Close();
        }

        private static BitmapSource ToBitmapSource(Bitmap bmp)
        {
            using var ms = new MemoryStream();
            bmp.Save(ms, ImageFormat.Png);
            ms.Position = 0;
            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            bi.StreamSource = ms;
            bi.EndInit();
            bi.Freeze();
            return bi;
        }

        protected override void OnClosed(EventArgs e)
        {
            base.OnClosed(e);
            _fullScreenBmp.Dispose();
        }
    }
}

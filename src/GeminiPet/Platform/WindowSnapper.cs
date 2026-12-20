using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;

namespace GeminiPet.Platform
{
    [StructLayout(LayoutKind.Sequential)]
    public struct WinRect
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
        public int Width => Right - Left;
        public int Height => Bottom - Top;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WinPoint
    {
        public int X;
        public int Y;
    }

    public class SnapResult
    {
        public IntPtr TargetHwnd { get; init; }
        public double OffsetX { get; init; }
        public Rect WindowDipRect { get; init; }
    }

    /// <summary>
    /// Multi-monitor & Per-Monitor DPI aware Win32 window snapping, screen edge & fullscreen detector.
    /// </summary>
    public class WindowSnapper
    {
        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MONITORINFO
        {
            public int cbSize;
            public WinRect rcMonitor;
            public WinRect rcWork;
            public uint dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern IntPtr GetShellWindow();

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out WinRect lpRect);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetWindowTextLength(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromPoint(WinPoint pt, uint dwFlags);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO lpmi);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out WinRect pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr hMonitor, int dpiType, out uint dpiX, out uint dpiY);

        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;
        private const uint MONITOR_DEFAULTTONEAREST = 2;
        private const int MDT_EFFECTIVE_DPI = 0;

        private readonly IntPtr _selfHwnd;
        private double _dpiX;
        private double _dpiY;

        public WindowSnapper(IntPtr selfHwnd, double dpiX, double dpiY)
        {
            _selfHwnd = selfHwnd;
            UpdateWindowDpi(dpiX, dpiY);
        }

        public void UpdateWindowDpi(double dpiX, double dpiY)
        {
            _dpiX = dpiX > 0 ? dpiX : 1.0;
            _dpiY = dpiY > 0 ? dpiY : 1.0;
        }

        private (double ScaleX, double ScaleY) GetMonitorScale(IntPtr hMonitor)
        {
            try
            {
                if (hMonitor != IntPtr.Zero && GetDpiForMonitor(hMonitor, MDT_EFFECTIVE_DPI, out uint dx, out uint dy) == 0 && dx > 0 && dy > 0)
                {
                    return (dx / 96.0, dy / 96.0);
                }
            }
            catch { }
            return (_dpiX, _dpiY);
        }

        /// <summary>
        /// Returns the DIP work area of the monitor containing the specified DIP point (or the pet window).
        /// </summary>
        public Rect GetWorkAreaDipAt(double dipX, double dipY)
        {
            try
            {
                var pt = new WinPoint
                {
                    X = (int)Math.Round(dipX * _dpiX),
                    Y = (int)Math.Round(dipY * _dpiY)
                };
                IntPtr hMon = MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (GetMonitorInfo(hMon, ref mi))
                    {
                        return new Rect(
                            mi.rcWork.Left / _dpiX,
                            mi.rcWork.Top / _dpiY,
                            mi.rcWork.Width / _dpiX,
                            mi.rcWork.Height / _dpiY);
                    }
                }
            }
            catch { }
            return SystemParameters.WorkArea;
        }

        public Rect GetCurrentMonitorWorkAreaDip()
        {
            try
            {
                IntPtr hMon = MonitorFromWindow(_selfHwnd, MONITOR_DEFAULTTONEAREST);
                if (hMon != IntPtr.Zero)
                {
                    var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
                    if (GetMonitorInfo(hMon, ref mi))
                    {
                        return new Rect(
                            mi.rcWork.Left / _dpiX,
                            mi.rcWork.Top / _dpiY,
                            mi.rcWork.Width / _dpiX,
                            mi.rcWork.Height / _dpiY);
                    }
                }
            }
            catch { }
            return SystemParameters.WorkArea;
        }

        public Rect GetVirtualScreenDip()
        {
            return new Rect(
                SystemParameters.VirtualScreenLeft,
                SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth,
                SystemParameters.VirtualScreenHeight);
        }

        public bool TryGetWindowDipRect(IntPtr hWnd, out Rect dipRect)
        {
            dipRect = Rect.Empty;
            if (hWnd == IntPtr.Zero || !IsWindow(hWnd) || !IsWindowVisible(hWnd) || IsIconic(hWnd)) return false;

            int cloaked = 0;
            try { DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, Marshal.SizeOf<int>()); } catch { }
            if (cloaked != 0) return false;

            WinRect r = default;
            int hr = -1;
            try { hr = DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<WinRect>()); } catch { }
            if (hr != 0 && !GetWindowRect(hWnd, out r)) return false;

            if (r.Width < 180 || r.Height < 120) return false;

            dipRect = new Rect(r.Left / _dpiX, r.Top / _dpiY, r.Width / _dpiX, r.Height / _dpiY);
            return true;
        }

        public SnapResult? FindTopEdgeSnap(double petCenterX, double petBottomY, double snapDist)
        {
            IntPtr shell = GetShellWindow();
            SnapResult? best = null;
            double bestDist = snapDist;

            EnumWindows((hWnd, _) =>
            {
                if (hWnd == _selfHwnd || hWnd == shell) return true;
                if (GetWindowTextLength(hWnd) == 0) return true;

                var cls = new StringBuilder(64);
                GetClassName(hWnd, cls, cls.Capacity);
                string c = cls.ToString();
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" ||
                    c == "Shell_SecondaryTrayWnd" || c == "Windows.UI.Core.CoreWindow")
                {
                    return true;
                }

                if (!TryGetWindowDipRect(hWnd, out Rect rect)) return true;

                // Ensure there is room above the window on its own monitor
                Rect monWork = GetWorkAreaDipAt(rect.Left + rect.Width / 2.0, rect.Top + 10);
                if (rect.Top - monWork.Top < 25) return true;

                if (petCenterX >= rect.Left + 24 && petCenterX <= rect.Right - 24)
                {
                    double dy = Math.Abs(petBottomY - rect.Top);
                    if (dy < bestDist)
                    {
                        bestDist = dy;
                        best = new SnapResult
                        {
                            TargetHwnd = hWnd,
                            OffsetX = petCenterX - rect.Left,
                            WindowDipRect = rect
                        };
                    }
                }
                return true;
            }, IntPtr.Zero);

            return best;
        }

        /// <summary>
        /// Checks whether the active foreground window covers the ENTIRE monitor it resides on
        /// (works accurately across multi-monitor setups and mixed DPIs).
        /// Optionally only hides if the fullscreen app is on the same monitor as the pet.
        /// </summary>
        public bool IsForegroundFullscreen()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero || fg == _selfHwnd || fg == GetShellWindow()) return false;

            var cls = new StringBuilder(64);
            GetClassName(fg, cls, cls.Capacity);
            string c = cls.ToString();
            if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd")
            {
                return false;
            }

            if (!GetWindowRect(fg, out WinRect wr)) return false;

            IntPtr fgMon = MonitorFromWindow(fg, MONITOR_DEFAULTTONEAREST);
            if (fgMon == IntPtr.Zero) return false;

            // Only auto-hide when fullscreen app is on the same monitor where the pet lives!
            IntPtr petMon = MonitorFromWindow(_selfHwnd, MONITOR_DEFAULTTONEAREST);
            if (petMon != IntPtr.Zero && petMon != fgMon) return false;

            var mi = new MONITORINFO { cbSize = Marshal.SizeOf<MONITORINFO>() };
            if (!GetMonitorInfo(fgMon, ref mi)) return false;

            WinRect mr = mi.rcMonitor;
            return wr.Left <= mr.Left + 2 &&
                   wr.Top <= mr.Top + 2 &&
                   wr.Right >= mr.Right - 2 &&
                   wr.Bottom >= mr.Bottom - 2;
        }
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Media;

namespace GeminiDesktopPet
{
    public class DesktopSurface
    {
        public IntPtr Hwnd;
        public Rect Bounds;
        public bool IsTaskbar;
    }

    /// <summary>
    /// Discovers real, visible, non-cloaked top-level desktop windows in Z-order
    /// using DWM extended frame bounds so Gemini-chan can stand on top of other windows
    /// or the bottom taskbar under gravity, ride moving windows, and fall off edges.
    /// </summary>
    public class WindowSurfaceTracker
    {
        private const int GWL_EXSTYLE = -20;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;
        private const int DWMWA_CLOAKED = 14;

        private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int GetWindowLong(IntPtr hWnd, int nIndex);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out RECT pvAttribute, int cbAttribute);

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

        private readonly uint _ownPid;
        private readonly List<DesktopSurface> _cachedWindows = new List<DesktopSurface>();
        private DateTime _lastRefreshUtc = DateTime.MinValue;

        public WindowSurfaceTracker()
        {
            _ownPid = (uint)Process.GetCurrentProcess().Id;
        }

        public void RefreshIfNeeded(Visual referenceVisual, bool force)
        {
            DateTime now = DateTime.UtcNow;
            if (!force && (now - _lastRefreshUtc).TotalMilliseconds < 110) return;
            _lastRefreshUtc = now;

            _cachedWindows.Clear();

            double scaleX = 1.0;
            double scaleY = 1.0;
            if (referenceVisual != null)
            {
                PresentationSource src = PresentationSource.FromVisual(referenceVisual);
                if (src != null && src.CompositionTarget != null)
                {
                    Matrix m = src.CompositionTarget.TransformFromDevice;
                    scaleX = m.M11;
                    scaleY = m.M22;
                }
            }

            Rect work = SystemParameters.WorkArea;

            EnumWindows(delegate(IntPtr hWnd, IntPtr lParam)
            {
                if (!IsWindowVisible(hWnd) || IsIconic(hWnd)) return true;

                uint pid;
                GetWindowThreadProcessId(hWnd, out pid);
                if (pid == _ownPid) return true;

                int exStyle = GetWindowLong(hWnd, GWL_EXSTYLE);
                if ((exStyle & WS_EX_TOOLWINDOW) != 0) return true;
                if ((exStyle & WS_EX_NOACTIVATE) != 0) return true;

                // Skip cloaked Windows 10/11 UWP background apps & inactive virtual desktop windows
                int cloaked = 0;
                if (DwmGetWindowAttribute(hWnd, DWMWA_CLOAKED, out cloaked, sizeof(int)) == 0 && cloaked != 0)
                {
                    return true;
                }

                StringBuilder cls = new StringBuilder(128);
                GetClassName(hWnd, cls, cls.Capacity);
                string className = cls.ToString();
                if (className == "Progman" || className == "WorkerW" || className == "Shell_TrayWnd" ||
                    className == "Shell_SecondaryTrayWnd" || className == "Windows.UI.Core.CoreWindow" ||
                    className == "EdgeUiInputTopWndClass" || className == "DV2ControlHost")
                {
                    return true;
                }

                RECT raw;
                if (DwmGetWindowAttribute(hWnd, DWMWA_EXTENDED_FRAME_BOUNDS, out raw, Marshal.SizeOf(typeof(RECT))) != 0)
                {
                    if (!GetWindowRect(hWnd, out raw)) return true;
                }

                double left = raw.Left * scaleX;
                double top = raw.Top * scaleY;
                double right = raw.Right * scaleX;
                double bottom = raw.Bottom * scaleY;
                double width = right - left;
                double height = bottom - top;

                // Ignore tiny windows or windows completely off-screen
                if (width < 120 || height < 60) return true;
                if (right <= work.Left + 10 || left >= work.Right - 10) return true;
                if (bottom <= work.Top + 10 || top >= work.Bottom - 4) return true;

                _cachedWindows.Add(new DesktopSurface
                {
                    Hwnd = hWnd,
                    Bounds = new Rect(left, top, width, height),
                    IsTaskbar = false
                });
                return true;
            }, IntPtr.Zero);
        }

        /// <summary>
        /// Looks up the updated rect of a window the pet is currently standing on
        /// so the pet rides along smoothly when the user moves that window!
        /// </summary>
        public bool TryGetWindowBounds(IntPtr hwnd, Visual referenceVisual, out Rect bounds)
        {
            bounds = Rect.Empty;
            if (hwnd == IntPtr.Zero) return false;
            RefreshIfNeeded(referenceVisual, false);

            for (int i = 0; i < _cachedWindows.Count; i++)
            {
                if (_cachedWindows[i].Hwnd == hwnd)
                {
                    bounds = _cachedWindows[i].Bounds;
                    return true;
                }
            }
            return false;
        }

        /// <summary>
        /// Finds the highest visible, non-occluded landing surface at or below currentFootY.
        /// Falls back to the bottom of the screen work area (top of Windows Taskbar).
        /// </summary>
        public DesktopSurface FindLandingSurface(double footCenterX, double footHalfWidth, double currentFootY, double snapUpTolerance, Visual referenceVisual)
        {
            RefreshIfNeeded(referenceVisual, false);
            Rect work = SystemParameters.WorkArea;

            DesktopSurface best = new DesktopSurface
            {
                Hwnd = IntPtr.Zero,
                Bounds = new Rect(work.Left, work.Bottom, work.Width, 40),
                IsTaskbar = true
            };

            double bestY = work.Bottom;
            double footLeft = footCenterX - footHalfWidth;
            double footRight = footCenterX + footHalfWidth;

            // _cachedWindows is ordered top-to-bottom in Z-order!
            for (int i = 0; i < _cachedWindows.Count; i++)
            {
                DesktopSurface win = _cachedWindows[i];
                Rect r = win.Bounds;

                // Must have enough room above the window top so the pet isn't pushed completely off-screen
                if (r.Top < work.Top + 36) continue;
                if (r.Top >= bestY) continue;

                // Must be at or below the pet's feet (within snapUpTolerance for sticky footing)
                if (r.Top < currentFootY - snapUpTolerance) continue;

                // Check horizontal footing overlap with the window's top edge
                double overlap = Math.Min(footRight, r.Right - 8) - Math.Max(footLeft, r.Left + 8);
                if (overlap < 18) continue;

                // Check Z-order occlusion: is this window's top edge covered by a higher-Z window?
                bool occluded = false;
                double probeY = r.Top + 3;
                for (int j = 0; j < i; j++)
                {
                    Rect above = _cachedWindows[j].Bounds;
                    if (footCenterX >= above.Left && footCenterX <= above.Right &&
                        probeY >= above.Top && probeY <= above.Bottom)
                    {
                        occluded = true;
                        break;
                    }
                }
                if (occluded) continue;

                best = win;
                bestY = r.Top;
            }

            return best;
        }
    }
}

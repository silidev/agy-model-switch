using System;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;

namespace AgyModelBadge
{
    public class BadgeSnapshot
    {
        public bool IsVisible;
        public string ModelName;
        public Rectangle ButtonRect;
        public Rectangle WindowRect;
    }

    public class AgyUiaTracker
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll")]
        public static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

        [DllImport("user32.dll")]
        private static extern bool IsIconic(IntPtr hWnd);

        private IntPtr _lastFgHwnd = IntPtr.Zero;
        private uint _lastFgPid = 0;
        private bool _lastIsAntigravity = false;

        private IntPtr _cachedHwnd = IntPtr.Zero;
        private AutomationElement _cachedButton = null;
        private DateTime _lastFailedScanUtc = DateTime.MinValue;
        private static readonly TimeSpan FailedScanThrottle = TimeSpan.FromMilliseconds(500);

        public bool IsAntigravityForeground(out IntPtr hwnd)
        {
            hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero || IsIconic(hwnd)) return false;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return false;

            if (hwnd == _lastFgHwnd && pid == _lastFgPid)
            {
                return _lastIsAntigravity;
            }

            bool isAgy = false;
            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    isAgy = string.Equals(p.ProcessName, "Antigravity", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                isAgy = false;
            }

            _lastFgHwnd = hwnd;
            _lastFgPid = pid;
            _lastIsAntigravity = isAgy;
            return isAgy;
        }

        public BadgeSnapshot TryReadSnapshot(IntPtr hwnd)
        {
            var snap = new BadgeSnapshot();
            if (hwnd == IntPtr.Zero || IsIconic(hwnd)) return snap;

            RECT wr;
            if (!GetWindowRect(hwnd, out wr)) return snap;
            snap.WindowRect = new Rectangle(wr.Left, wr.Top, wr.Right - wr.Left, wr.Bottom - wr.Top);
            if (snap.WindowRect.Width <= 0 || snap.WindowRect.Height <= 0) return snap;

            if (hwnd != _cachedHwnd)
            {
                _cachedHwnd = hwnd;
                _cachedButton = null;
                _lastFailedScanUtc = DateTime.MinValue;
            }

            if (_cachedButton != null)
            {
                if (TryReadButton(_cachedButton, snap.WindowRect, snap))
                    return snap;
                _cachedButton = null;
                _lastFailedScanUtc = DateTime.MinValue;
            }

            DateTime now = DateTime.UtcNow;
            if (_lastFailedScanUtc != DateTime.MinValue && (now - _lastFailedScanUtc) < FailedScanThrottle)
                return snap;

            _cachedButton = FindModelButton(hwnd, snap.WindowRect, snap);
            if (_cachedButton == null)
            {
                _lastFailedScanUtc = now;
            }
            else
            {
                _lastFailedScanUtc = DateTime.MinValue;
            }
            return snap;
        }

        private static bool TryReadButton(AutomationElement btn, Rectangle winRect, BadgeSnapshot snap)
        {
            try
            {
                if (btn.Current.IsOffscreen) return false;

                string name = btn.Current.Name;
                string model = BadgeLogic.ParseModelName(name);
                if (string.IsNullOrEmpty(model)) return false;

                Rect r = btn.Current.BoundingRectangle;
                if (r.IsEmpty || double.IsInfinity(r.X) || r.Width <= 0 || r.Height <= 0)
                    return false;

                Rectangle btnRect = new Rectangle(
                    (int)Math.Round(r.X),
                    (int)Math.Round(r.Y),
                    (int)Math.Round(r.Width),
                    (int)Math.Round(r.Height));
                if (!BadgeLogic.IsRectInsideWindow(btnRect, winRect))
                    return false;

                snap.ModelName = model;
                snap.ButtonRect = btnRect;
                snap.IsVisible = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static AutomationElement FindModelButton(IntPtr hwnd, Rectangle winRect, BadgeSnapshot snap)
        {
            try
            {
                AutomationElement win = AutomationElement.FromHandle(hwnd);
                if (win == null) return null;

                var cond = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
                AutomationElementCollection btns = win.FindAll(TreeScope.Descendants, cond);
                foreach (AutomationElement b in btns)
                {
                    try
                    {
                        string name = b.Current.Name;
                        if (!string.IsNullOrEmpty(name) &&
                            name.StartsWith("Select model, current:", StringComparison.OrdinalIgnoreCase) &&
                            TryReadButton(b, winRect, snap))
                        {
                            return b;
                        }
                    }
                    catch
                    {
                        // Ignore transient UIA element disappearance
                    }
                }
            }
            catch
            {
                // Ignore transient UIA tree errors
            }
            return null;
        }
    }
}

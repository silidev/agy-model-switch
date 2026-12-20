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

        private IntPtr _cachedHwnd = IntPtr.Zero;
        private AutomationElement _cachedButton = null;
        private DateTime _lastScanUtc = DateTime.MinValue;
        private static readonly TimeSpan MinScanInterval = TimeSpan.FromMilliseconds(700);

        public bool IsAntigravityForeground(out IntPtr hwnd)
        {
            hwnd = GetForegroundWindow();
            if (hwnd == IntPtr.Zero) return false;

            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0) return false;

            try
            {
                using (Process p = Process.GetProcessById((int)pid))
                {
                    return string.Equals(p.ProcessName, "Antigravity", StringComparison.OrdinalIgnoreCase);
                }
            }
            catch
            {
                return false;
            }
        }

        public BadgeSnapshot TryReadSnapshot(IntPtr hwnd)
        {
            var snap = new BadgeSnapshot();
            if (hwnd == IntPtr.Zero) return snap;

            RECT wr;
            if (!GetWindowRect(hwnd, out wr)) return snap;
            snap.WindowRect = new Rectangle(wr.Left, wr.Top, wr.Right - wr.Left, wr.Bottom - wr.Top);

            if (hwnd != _cachedHwnd)
            {
                _cachedHwnd = hwnd;
                _cachedButton = null;
            }

            if (_cachedButton != null)
            {
                if (TryReadButton(_cachedButton, snap))
                    return snap;
                _cachedButton = null;
            }

            DateTime now = DateTime.UtcNow;
            if (now - _lastScanUtc < MinScanInterval)
                return snap;

            _lastScanUtc = now;
            _cachedButton = FindModelButton(hwnd);
            if (_cachedButton != null)
            {
                TryReadButton(_cachedButton, snap);
            }
            return snap;
        }

        private static bool TryReadButton(AutomationElement btn, BadgeSnapshot snap)
        {
            try
            {
                string name = btn.Current.Name;
                string model = BadgeLogic.ParseModelName(name);
                if (string.IsNullOrEmpty(model)) return false;

                Rect r = btn.Current.BoundingRectangle;
                if (r.IsEmpty || double.IsInfinity(r.X) || r.Width <= 0 || r.Height <= 0)
                    return false;

                snap.ModelName = model;
                snap.ButtonRect = new Rectangle((int)Math.Round(r.X), (int)Math.Round(r.Y), (int)Math.Round(r.Width), (int)Math.Round(r.Height));
                snap.IsVisible = true;
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static AutomationElement FindModelButton(IntPtr hwnd)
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
                            name.StartsWith("Select model, current:", StringComparison.OrdinalIgnoreCase))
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

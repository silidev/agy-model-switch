using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace AgyModelBadge
{
    public static class DirectUiaSwitcher
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int X;
            public int Y;
        }

        [DllImport("user32.dll")]
        private static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        private static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint dwFlags, uint dx, uint dy, uint dwData, UIntPtr dwExtraInfo);

        private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        private const uint MOUSEEVENTF_LEFTUP = 0x0004;
        private const string SelectorPrefix = "Select model, current:";

        private static readonly PropertyCondition ButtonCondition = new PropertyCondition(
            AutomationElement.ControlTypeProperty, ControlType.Button);
        private static readonly PropertyCondition MenuCondition = new PropertyCondition(
            AutomationElement.ControlTypeProperty, ControlType.Menu);
        private static readonly PropertyCondition MenuItemCondition = new PropertyCondition(
            AutomationElement.ControlTypeProperty, ControlType.MenuItem);
        private static readonly PropertyCondition RadioCondition = new PropertyCondition(
            AutomationElement.ControlTypeProperty, ControlType.RadioButton);

        public static SwitchResult Switch(
            IntPtr targetHwnd,
            string modelName,
            string level,
            MouseLock mouseLock)
        {
            var sw = Stopwatch.StartNew();
            var res = new SwitchResult();
            string combined = string.IsNullOrEmpty(level) ? (modelName ?? "") : (modelName + " " + level);

            if (targetHwnd == IntPtr.Zero)
            {
                res.Success = false;
                res.ExitCode = -1;
                res.Output = "No target Antigravity window handle";
                return res;
            }

            try
            {
                AutomationElement win = AutomationElement.FromHandle(targetHwnd);
                AutomationElement selBtn = FindSelectorButton(win);
                long tFind = sw.ElapsedMilliseconds;

                if (selBtn != null && ContainsIgnoreCase(SafeName(selBtn), combined))
                {
                    res.Success = true;
                    res.ExitCode = 0;
                    res.Output = "ALREADY:" + combined + " (" + tFind + "ms)";
                    return res;
                }

                AutomationElement mainMenu = FindOpenMenu(win);
                if (mainMenu == null && selBtn != null)
                {
                    mainMenu = OpenMenu(win, selBtn, mouseLock);
                }
                long tMenu = sw.ElapsedMilliseconds;

                if (mainMenu == null)
                {
                    res.Success = false;
                    res.ExitCode = 1;
                    res.Output = "Model menu did not open (" + tMenu + "ms)";
                    return res;
                }

                AutomationElement directItem = FindMenuItem(mainMenu, combined);
                if (directItem != null)
                {
                    string directName = SafeName(directItem);
                    ClickElementFast(directItem, 40, 15, mouseLock);
                    long tClick = sw.ElapsedMilliseconds;

                    if (WaitForModelActive(win, combined, 600))
                    {
                        long tDone = sw.ElapsedMilliseconds;
                        res.Success = true;
                        res.ExitCode = 0;
                        res.Output = FormatTiming("OK_DIRECT:" + directName, tFind, tMenu, tClick, tDone);
                        return res;
                    }

                    // Retry once if menu stayed open without switching
                    AutomationElement retryMenu = FindOpenMenu(win);
                    if (retryMenu != null)
                    {
                        AutomationElement retryItem = FindMenuItem(retryMenu, combined);
                        if (retryItem != null)
                        {
                            ClickElementFast(retryItem, 100, 25, mouseLock);
                            if (WaitForModelActive(win, combined, 600))
                            {
                                long tDone = sw.ElapsedMilliseconds;
                                res.Success = true;
                                res.ExitCode = 0;
                                res.Output = FormatTiming("OK_DIRECT_RETRY:" + directName, tFind, tMenu, tClick, tDone);
                                return res;
                            }
                        }
                    }

                    res.Success = false;
                    res.ExitCode = 1;
                    res.Output = "Direct click did not confirm '" + directName + "' (" + sw.ElapsedMilliseconds + "ms)";
                    return res;
                }

                // Submenu path: hover base model MenuItem, then click RadioButton for level
                if (!string.IsNullOrEmpty(level))
                {
                    AutomationElement baseItem = FindMenuItem(mainMenu, modelName);
                    if (baseItem != null)
                    {
                        string baseName = SafeName(baseItem);
                        HoverElementFast(baseItem, 80, mouseLock);
                        AutomationElement radio = WaitForRadio(win, level, 500);
                        if (radio != null)
                        {
                            string radioName = SafeName(radio);
                            ClickElementFast(radio, 40, 15, mouseLock);
                            long tClick = sw.ElapsedMilliseconds;
                            bool confirmed = WaitForModelActive(win, combined, 600);
                            long tDone = sw.ElapsedMilliseconds;
                            res.Success = true;
                            res.ExitCode = 0;
                            string tag = confirmed ? "OK_SUB:" : "OK_SUB_UNCONFIRMED:";
                            res.Output = FormatTiming(tag + baseName + " -> " + radioName, tFind, tMenu, tClick, tDone);
                            return res;
                        }
                    }
                }

                res.Success = false;
                res.ExitCode = 1;
                res.Output = "Model '" + combined + "' not found in menu (" + sw.ElapsedMilliseconds + "ms)";
                return res;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ExitCode = 1;
                res.Output = "ERR:" + ex.Message;
                return res;
            }
        }

        private static string FormatTiming(string label, long tFind, long tMenu, long tClick, long tDone)
        {
            return label + " [find=" + tFind + "ms menu=" + (tMenu - tFind) +
                "ms click=" + (tClick - tMenu) + "ms confirm=" + (tDone - tClick) +
                "ms total=" + tDone + "ms]";
        }

        private static AutomationElement OpenMenu(AutomationElement win, AutomationElement selBtn, MouseLock mouseLock)
        {
            bool expanded = false;
            try
            {
                object pat;
                if (selBtn.TryGetCurrentPattern(ExpandCollapsePattern.Pattern, out pat))
                {
                    var ec = (ExpandCollapsePattern)pat;
                    ec.Expand();
                    expanded = true;
                }
            }
            catch
            {
                expanded = false;
            }

            if (!expanded)
            {
                ClickElementFast(selBtn, 30, 15, mouseLock);
            }

            AutomationElement menu = WaitForMenu(win, 500);
            if (menu == null && expanded)
            {
                ClickElementFast(selBtn, 40, 20, mouseLock);
                menu = WaitForMenu(win, 500);
            }
            return menu;
        }

        private static AutomationElement FindSelectorButton(AutomationElement win)
        {
            AutomationElementCollection btns = win.FindAll(TreeScope.Descendants, ButtonCondition);
            foreach (AutomationElement b in btns)
            {
                string name = SafeName(b);
                if (!string.IsNullOrEmpty(name) && name.StartsWith(SelectorPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    return b;
                }
            }
            return null;
        }

        private static AutomationElement FindOpenMenu(AutomationElement win)
        {
            return win.FindFirst(TreeScope.Descendants, MenuCondition);
        }

        private static AutomationElement WaitForMenu(AutomationElement win, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                AutomationElement menu = FindOpenMenu(win);
                if (menu != null) return menu;
                Thread.Sleep(10);
            }
            return null;
        }

        private static AutomationElement FindMenuItem(AutomationElement menuRoot, string pattern)
        {
            AutomationElementCollection items = menuRoot.FindAll(TreeScope.Descendants, MenuItemCondition);
            foreach (AutomationElement item in items)
            {
                if (ContainsIgnoreCase(SafeName(item), pattern))
                {
                    return item;
                }
            }
            return null;
        }

        private static AutomationElement WaitForRadio(AutomationElement win, string levelText, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                AutomationElementCollection radios = win.FindAll(TreeScope.Descendants, RadioCondition);
                foreach (AutomationElement r in radios)
                {
                    string name = SafeName(r);
                    if (!string.IsNullOrEmpty(name) &&
                        (string.Equals(name, levelText, StringComparison.OrdinalIgnoreCase) ||
                         ContainsIgnoreCase(name, levelText)))
                    {
                        Rect rect = SafeRect(r);
                        if (IsValidRect(rect)) return r;
                    }
                }
                Thread.Sleep(15);
            }
            return null;
        }

        private static bool WaitForModelActive(AutomationElement win, string targetPattern, int timeoutMs)
        {
            var sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < timeoutMs)
            {
                Thread.Sleep(20);
                AutomationElement btn = FindSelectorButton(win);
                if (btn != null && ContainsIgnoreCase(SafeName(btn), targetPattern))
                {
                    return true;
                }
            }
            return false;
        }

        private static void HoverElementFast(AutomationElement el, int hoverMs, MouseLock mouseLock)
        {
            Rect r = SafeRect(el);
            if (!IsValidRect(r)) return;
            int cx = (int)(r.X + r.Width / 2.0);
            int cy = (int)(r.Y + r.Height / 2.0);
            if (mouseLock != null) mouseLock.Lock();
            try
            {
                SetCursorPos(cx, cy);
                if (hoverMs > 0) Thread.Sleep(hoverMs);
            }
            finally
            {
                if (mouseLock != null) mouseLock.Unlock();
            }
        }

        private static void ClickElementFast(AutomationElement el, int hoverMs, int holdMs, MouseLock mouseLock)
        {
            Rect r = SafeRect(el);
            if (!IsValidRect(r)) return;
            int cx = (int)(r.X + r.Width / 2.0);
            int cy = (int)(r.Y + r.Height / 2.0);
            POINT oldPos;
            GetCursorPos(out oldPos);
            if (mouseLock != null) mouseLock.Lock();
            try
            {
                SetCursorPos(cx, cy);
                if (hoverMs > 0) Thread.Sleep(hoverMs);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                if (holdMs > 0) Thread.Sleep(holdMs);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                SetCursorPos(oldPos.X, oldPos.Y);
            }
            finally
            {
                if (mouseLock != null) mouseLock.Unlock();
            }
        }

        private static string SafeName(AutomationElement el)
        {
            try { return el.Current.Name ?? ""; }
            catch { return ""; }
        }

        private static Rect SafeRect(AutomationElement el)
        {
            try { return el.Current.BoundingRectangle; }
            catch { return Rect.Empty; }
        }

        private static bool IsValidRect(Rect r)
        {
            return !r.IsEmpty && !double.IsInfinity(r.X) && r.Width > 0 && r.Height > 0;
        }

        private static bool ContainsIgnoreCase(string haystack, string needle)
        {
            if (string.IsNullOrEmpty(haystack) || string.IsNullOrEmpty(needle)) return false;
            return haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}

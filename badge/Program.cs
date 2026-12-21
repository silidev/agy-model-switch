using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace AgyModelBadge
{
    internal static class Program
    {
        private const string MutexName = "Local\\AgyModelBadge_SingleInstance";
        private const string StopEventName = "Local\\AgyModelBadge_StopEvent";
        private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
        private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

        private delegate void WinEventDelegate(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

        [DllImport("user32.dll")]
        private static extern IntPtr SetWinEventHook(
            uint eventMin, uint eventMax, IntPtr hmodWinEventProc,
            WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

        [DllImport("user32.dll")]
        private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

        private const int IdlePollIntervalMs = 1000;
        private const int TransientMissGraceMs = 1500;
        private const long MaxLogBytes = 65536;

        private static string _configPath = "";
        private static string _logPath = "";
        private static DateTime _lastConfigWriteUtc = DateTime.MinValue;
        private static BadgeConfig _config;
        private static AgyUiaTracker _tracker;
        private static UsageTracker _usageTracker;
        private static ModelSwitcher _switcher;
        private static BadgeForm _form;
        private static System.Windows.Forms.Timer _pollTimer;
        private static EventWaitHandle _stopEvent;
        private static WinEventDelegate _winEventDelegate;

        private static bool _isRefreshing = false;
        private static IntPtr _lastVisibleHwnd = IntPtr.Zero;
        private static DateTime _lastSuccessUtc = DateTime.MinValue;
        private static BadgeSnapshot _lastValidSnap = null;
        private static string _lastModelName = "";
        private static string _lastLoggedState = "";
        private static int _dragOffsetX = 0;
        private static int _dragOffsetY = 0;

        [STAThread]
        static void Main(string[] args)
        {
            if (HasFlag(args, "--stop"))
            {
                SignalStop();
                return;
            }

            _configPath = GetArgValue(args, "--config");
            if (string.IsNullOrEmpty(_configPath))
            {
                _configPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "badge-config.json");
            }
            _logPath = Path.Combine(
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "agy-model-switch"),
                "badge.log");

            bool createdNew;
            using (var mutex = new Mutex(true, MutexName, out createdNew))
            {
                if (!createdNew) return;

                using (_stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName))
                {
                    AgyUiaTracker.SetProcessDPIAware();
                    Application.EnableVisualStyles();
                    Application.SetCompatibleTextRenderingDefault(false);

                    _config = BadgeConfig.Load(_configPath);
                    _lastConfigWriteUtc = GetWriteTimeUtc(_configPath);
                    _tracker = new AgyUiaTracker();
                    _usageTracker = new UsageTracker();
                    _switcher = new ModelSwitcher();
                    _form = new BadgeForm();
                    _form.QuickSwitchClicked += OnQuickSwitchClicked;
                    _form.DragMoved += OnDragMoved;
                    _form.DragResetRequested += OnDragResetRequested;

                    _pollTimer = new System.Windows.Forms.Timer();
                    _pollTimer.Interval = _config.PollIntervalMs;
                    _pollTimer.Tick += OnTick;
                    _pollTimer.Start();

                    _winEventDelegate = OnForegroundChanged;
                    IntPtr hook = SetWinEventHook(
                        EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                        IntPtr.Zero, _winEventDelegate, 0, 0, WINEVENT_OUTOFCONTEXT);

                    LogTransition("START", "pid=" + Process.GetCurrentProcess().Id);
                    RefreshNow();
                    Application.Run();

                    LogTransition("STOP", "exit");
                    if (hook != IntPtr.Zero) UnhookWinEvent(hook);
                    _pollTimer.Stop();
                    _pollTimer.Dispose();
                    _form.Dispose();
                }
            }
        }

        private static void SignalStop()
        {
            try
            {
                using (EventWaitHandle ev = EventWaitHandle.OpenExisting(StopEventName))
                {
                    ev.Set();
                }
            }
            catch
            {
                // Not running
            }
        }

        private static void OnForegroundChanged(
            IntPtr hWinEventHook, uint eventType, IntPtr hwnd,
            int idObject, int idChild, uint dwEventThread, uint dwmsEventTime)
        {
            RefreshNow();
        }

        private static void OnTick(object sender, EventArgs e)
        {
            if (_stopEvent != null && _stopEvent.WaitOne(0))
            {
                Application.ExitThread();
                return;
            }
            RefreshNow();
        }

        private static void RefreshNow()
        {
            if (_isRefreshing) return;
            if (_form != null && _form.IsDragging) return;
            _isRefreshing = true;
            try
            {
                if (_stopEvent != null && _stopEvent.WaitOne(0))
                {
                    Application.ExitThread();
                    return;
                }

                ReloadConfigIfChanged();

                if (!_config.Enabled)
                {
                    HideAndClear("disabled");
                    SetTimerInterval(IdlePollIntervalMs);
                    return;
                }

                IntPtr fgHwnd;
                if (!_tracker.IsAntigravityForeground(out fgHwnd))
                {
                    HideAndClear("not-foreground");
                    SetTimerInterval(IdlePollIntervalMs);
                    return;
                }

                SetTimerInterval(_config.PollIntervalMs);

                BadgeSnapshot snap = _tracker.TryReadSnapshot(fgHwnd);
                if (snap.IsVisible && !string.IsNullOrEmpty(snap.ModelName))
                {
                    _lastVisibleHwnd = fgHwnd;
                    _lastSuccessUtc = DateTime.UtcNow;
                    _lastValidSnap = snap;
                }
                else if (BadgeLogic.ShouldHoldLastSnapshot(fgHwnd == _lastVisibleHwnd, _lastSuccessUtc, DateTime.UtcNow, TransientMissGraceMs) &&
                         _lastValidSnap != null)
                {
                    snap = _lastValidSnap;
                }
                else
                {
                    HideAndClear("uia-miss");
                    return;
                }

                _lastModelName = snap.ModelName;
                BadgeStyle style = BadgeLogic.ResolveStyle(_config, snap.ModelName);
                string modelText = BadgeLogic.FormatDisplayText(style, snap.ModelName);
                string usageText = _usageTracker.GetUsageText(snap.ModelName, _config, _configPath);
                string displayText = UsageLogic.CombineUsageAndModel(usageText, modelText, _config.UsageSeparator);
                float fontSize = (float)_config.FontSize;
                OverlayLayout layout = _form.MeasureOverlay(
                    displayText,
                    fontSize,
                    _config.ShowQuickSwitch ? _config.QuickSwitchItems : null);
                Rectangle bounds = BadgeLogic.ComputeBounds(
                    _config.Position, snap.ButtonRect, snap.WindowRect,
                    layout.TotalSize, _config.OffsetX + _dragOffsetX, _config.OffsetY + _dragOffsetY);

                bool zOrderRestored = _form.UpdateView(
                    displayText, snap.ModelName, style, layout, bounds, _config.Opacity, fontSize, fgHwnd);
                LogTransition("SHOW", displayText);
                if (zOrderRestored)
                {
                    LogEvent("ZORDER_RESTORED", "hwnd=" + fgHwnd);
                }
            }
            catch (Exception ex)
            {
                LogEvent("ERROR", ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                _isRefreshing = false;
            }
        }

        private static void OnDragMoved(int dx, int dy)
        {
            _dragOffsetX += dx;
            _dragOffsetY += dy;
            LogEvent("DRAG_OFFSET", _dragOffsetX + "," + _dragOffsetY);
        }

        private static void OnDragResetRequested()
        {
            _dragOffsetX = 0;
            _dragOffsetY = 0;
            LogEvent("DRAG_RESET", "0,0");
            RefreshNow();
        }

        private static void OnQuickSwitchClicked(int itemIndex, QuickSwitchItem item)
        {
            if (item == null || _switcher == null || _switcher.IsBusy) return;

            if (QuickSwitchLogic.IsActionItem(item))
            {
                if (string.Equals(item.Action, "archive", StringComparison.OrdinalIgnoreCase))
                {
                    RunArchiveAction(itemIndex);
                }
                return;
            }

            if (QuickSwitchLogic.IsItemActive(item, _lastModelName)) return;

            string scriptPath = ModelSwitcher.ResolveScriptPath(_configPath);
            if (string.IsNullOrEmpty(scriptPath))
            {
                LogEvent("SWITCH_ERR", "Switch-AgyModel.ps1 not found");
                return;
            }

            _form.SetSwitchingIndex(itemIndex);
            LogEvent("SWITCH_START", item.Model + " " + item.Level);

            bool started = _switcher.TriggerSwitch(scriptPath, item, _lastVisibleHwnd, delegate(SwitchResult res)
            {
                CompleteActionResult("SWITCH_OK", "SWITCH_ERR", res);
            });

            if (!started)
            {
                _form.SetSwitchingIndex(-1);
            }
        }

        private static void RunArchiveAction(int itemIndex)
        {
            LogEvent("ARCHIVE_START", "hwnd=" + _lastVisibleHwnd + " hotkey=Ctrl+Alt+A");
            SwitchResult res = _switcher.SendArchiveHotkey(_lastVisibleHwnd);
            LogEvent(res.Success ? "ARCHIVE_OK" : "ARCHIVE_ERR", res.Output ?? ("exit=" + res.ExitCode));
            RefreshNow();
        }

        private static void CompleteActionResult(string okTag, string errTag, SwitchResult res)
        {
            try
            {
                if (_form != null && !_form.IsDisposed && _form.IsHandleCreated)
                {
                    _form.BeginInvoke(new Action(delegate
                    {
                        _form.SetSwitchingIndex(-1);
                        LogEvent(res.Success ? okTag : errTag, res.Output ?? ("exit=" + res.ExitCode));
                        RefreshNow();
                    }));
                }
            }
            catch
            {
                // Ignore UI shutdown race
            }
        }

        private static void HideAndClear(string reason)
        {
            _lastValidSnap = null;
            _lastVisibleHwnd = IntPtr.Zero;
            _lastSuccessUtc = DateTime.MinValue;
            _lastModelName = "";
            _form.HideBadge();
            LogTransition("HIDE (" + reason + ")", reason);
        }

        private static void SetTimerInterval(int intervalMs)
        {
            if (_pollTimer != null)
            {
                if (_pollTimer.Interval != intervalMs) _pollTimer.Interval = intervalMs;
                if (!_pollTimer.Enabled) _pollTimer.Start();
            }
        }

        private static void LogTransition(string stateKey, string detail)
        {
            if (_lastLoggedState == stateKey) return;
            _lastLoggedState = stateKey;
            LogEvent(stateKey, detail);
        }

        private static void LogEvent(string tag, string detail)
        {
            try
            {
                if (string.IsNullOrEmpty(_logPath)) return;
                string dir = Path.GetDirectoryName(_logPath);
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(_logPath))
                {
                    var fi = new FileInfo(_logPath);
                    if (fi.Length > MaxLogBytes)
                    {
                        File.WriteAllText(_logPath, "");
                    }
                }
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + " [" + tag + "] " + (detail ?? "") + Environment.NewLine;
                File.AppendAllText(_logPath, line);
            }
            catch
            {
                // Ignore logging errors
            }
        }

        private static void ReloadConfigIfChanged()
        {
            DateTime writeUtc = GetWriteTimeUtc(_configPath);
            if (writeUtc != _lastConfigWriteUtc)
            {
                _lastConfigWriteUtc = writeUtc;
                _config = BadgeConfig.Load(_configPath);
                if (_pollTimer != null && _pollTimer.Interval != _config.PollIntervalMs)
                {
                    _pollTimer.Interval = _config.PollIntervalMs;
                }
            }
        }

        private static DateTime GetWriteTimeUtc(string path)
        {
            try { return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue; }
            catch { return DateTime.MinValue; }
        }

        private static bool HasFlag(string[] args, string flag)
        {
            if (args == null) return false;
            foreach (string a in args)
            {
                if (string.Equals(a, flag, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        private static string GetArgValue(string[] args, string key)
        {
            if (args == null) return "";
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], key, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return "";
        }
    }
}

using System;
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

        private static string _configPath = "";
        private static DateTime _lastConfigWriteUtc = DateTime.MinValue;
        private static BadgeConfig _config;
        private static AgyUiaTracker _tracker;
        private static UsageTracker _usageTracker;
        private static BadgeForm _form;
        private static System.Windows.Forms.Timer _pollTimer;
        private static EventWaitHandle _stopEvent;
        private static WinEventDelegate _winEventDelegate;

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
                    _form = new BadgeForm();

                    _pollTimer = new System.Windows.Forms.Timer();
                    _pollTimer.Interval = _config.PollIntervalMs;
                    _pollTimer.Tick += OnTick;

                    _winEventDelegate = OnForegroundChanged;
                    IntPtr hook = SetWinEventHook(
                        EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND,
                        IntPtr.Zero, _winEventDelegate, 0, 0, WINEVENT_OUTOFCONTEXT);

                    RefreshNow();
                    Application.Run();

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
            if (_stopEvent != null && _stopEvent.WaitOne(0))
            {
                Application.ExitThread();
                return;
            }

            ReloadConfigIfChanged();

            if (!_config.Enabled)
            {
                _form.HideBadge();
                _pollTimer.Stop();
                return;
            }

            IntPtr fgHwnd;
            if (!_tracker.IsAntigravityForeground(out fgHwnd))
            {
                _form.HideBadge();
                _pollTimer.Stop();
                return;
            }

            if (!_pollTimer.Enabled) _pollTimer.Start();

            BadgeSnapshot snap = _tracker.TryReadSnapshot(fgHwnd);
            if (!snap.IsVisible || string.IsNullOrEmpty(snap.ModelName))
            {
                _form.HideBadge();
                return;
            }

            BadgeStyle style = BadgeLogic.ResolveStyle(_config, snap.ModelName);
            string modelText = BadgeLogic.FormatDisplayText(style, snap.ModelName);
            string usageText = _usageTracker.GetUsageText(snap.ModelName, _config, _configPath);
            string displayText = UsageLogic.CombineUsageAndModel(usageText, modelText, _config.UsageSeparator);
            float fontSize = (float)_config.FontSize;
            Size badgeSize = _form.MeasureBadge(displayText, fontSize);
            Rectangle bounds = BadgeLogic.ComputeBounds(
                _config.Position, snap.ButtonRect, snap.WindowRect,
                badgeSize, _config.OffsetX, _config.OffsetY);

            _form.UpdateView(displayText, style, bounds, _config.Opacity, fontSize);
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

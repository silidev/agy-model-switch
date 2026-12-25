using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace AgyModelBadge
{
    public class SwitchResult
    {
        public bool Success;
        public string Output;
        public int ExitCode;
    }

    public class ModelSwitcher
    {
        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        private const uint KEYEVENTF_KEYUP = 0x0002;

        private int _isBusy = 0;
        private readonly MouseLock _mouseLock = new MouseLock();

        public bool IsBusy
        {
            get { return Interlocked.CompareExchange(ref _isBusy, 0, 0) != 0; }
        }

        public static string ResolveScriptPath(string configPath)
        {
            if (!string.IsNullOrEmpty(configPath))
            {
                string dir = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    string candidate = Path.Combine(dir, "Switch-AgyModel.ps1");
                    if (File.Exists(candidate)) return candidate;
                }
            }

            string baseCandidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Switch-AgyModel.ps1");
            if (File.Exists(baseCandidate)) return baseCandidate;
            return "";
        }

        public SwitchResult SendActionHotkey(IntPtr targetHwnd, string action)
        {
            var res = new SwitchResult();
            ActionHotkey hotkey = QuickSwitchLogic.ResolveActionHotkey(action);
            if (hotkey == null)
            {
                res.Success = false;
                res.ExitCode = -1;
                res.Output = "Unsupported action: " + (action ?? "");
                return res;
            }

            if (targetHwnd == IntPtr.Zero)
            {
                res.Success = false;
                res.ExitCode = -1;
                res.Output = "No target Antigravity window handle";
                return res;
            }

            try
            {
                if (GetForegroundWindow() != targetHwnd)
                {
                    SetForegroundWindow(targetHwnd);
                    Thread.Sleep(40);
                }

                for (int i = 0; i < hotkey.Modifiers.Length; i++)
                {
                    keybd_event(hotkey.Modifiers[i], 0, 0, UIntPtr.Zero);
                }
                keybd_event(hotkey.Key, 0, 0, UIntPtr.Zero);
                Thread.Sleep(25);
                keybd_event(hotkey.Key, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                for (int i = hotkey.Modifiers.Length - 1; i >= 0; i--)
                {
                    keybd_event(hotkey.Modifiers[i], 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
                }

                res.Success = true;
                res.ExitCode = 0;
                res.Output = "OK: sent " + hotkey.Label;
            }
            catch (Exception ex)
            {
                res.Success = false;
                res.ExitCode = -1;
                res.Output = ex.Message;
            }
            return res;
        }

        public bool TriggerSwitch(
            string scriptPath,
            QuickSwitchItem item,
            IntPtr targetHwnd,
            Action<SwitchResult> onCompleted)
        {
            if (item == null) return false;
            if (Interlocked.CompareExchange(ref _isBusy, 1, 0) != 0)
                return false;

            string model = item.Model ?? "";
            string level = item.Level ?? "";

            ThreadPool.QueueUserWorkItem(delegate
            {
                SwitchResult res;
                try
                {
                    res = DirectUiaSwitcher.Switch(targetHwnd, model, level, _mouseLock);
                }
                catch (Exception ex)
                {
                    res = new SwitchResult();
                    res.Success = false;
                    res.ExitCode = -1;
                    res.Output = "ERR:" + ex.Message;
                }
                finally
                {
                    _mouseLock.Unlock();
                    Interlocked.Exchange(ref _isBusy, 0);
                }

                if (onCompleted != null)
                {
                    onCompleted(res);
                }
            });

            return true;
        }

        private bool RunScriptAsync(
            string scriptPath,
            string extraArgs,
            string logFileName,
            string label,
            Action<SwitchResult> onCompleted)
        {
            if (Interlocked.CompareExchange(ref _isBusy, 1, 0) != 0)
                return false;

            _mouseLock.Lock();

            ThreadPool.QueueUserWorkItem(delegate
            {
                var res = new SwitchResult();
                string logFile = Path.Combine(Path.GetTempPath(), logFileName);
                try
                {
                    try { if (File.Exists(logFile)) File.Delete(logFile); }
                    catch { }

                    var sb = new StringBuilder();
                    sb.Append("-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File \"");
                    sb.Append(scriptPath);
                    sb.Append("\"");
                    sb.Append(extraArgs ?? "");
                    sb.Append(" -LogFile \"");
                    sb.Append(logFile);
                    sb.Append("\"");

                    var psi = new ProcessStartInfo();
                    psi.FileName = "powershell.exe";
                    psi.Arguments = sb.ToString();
                    psi.CreateNoWindow = true;
                    psi.UseShellExecute = false;
                    psi.WindowStyle = ProcessWindowStyle.Hidden;

                    using (Process p = Process.Start(psi))
                    {
                        if (p == null)
                        {
                            res.Success = false;
                            res.ExitCode = -1;
                            res.Output = "Failed to start powershell.exe";
                        }
                        else if (!p.WaitForExit(15000))
                        {
                            try { p.Kill(); }
                            catch { }
                            res.Success = false;
                            res.ExitCode = -1;
                            res.Output = label + " timed out after 15s";
                        }
                        else
                        {
                            res.ExitCode = p.ExitCode;
                            res.Success = (p.ExitCode == 0);
                            try
                            {
                                res.Output = File.Exists(logFile) ? File.ReadAllText(logFile, Encoding.UTF8).Trim() : "";
                            }
                            catch
                            {
                                res.Output = "";
                            }
                        }
                    }
                }
                catch (Exception ex)
                {
                    res.Success = false;
                    res.ExitCode = -1;
                    res.Output = ex.Message;
                }
                finally
                {
                    _mouseLock.Unlock();
                    Interlocked.Exchange(ref _isBusy, 0);
                }

                if (onCompleted != null)
                {
                    onCompleted(res);
                }
            });

            return true;
        }
    }
}

using System;
using System.Diagnostics;
using System.IO;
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
        private int _isBusy = 0;

        public bool IsBusy
        {
            get { return Interlocked.CompareExchange(ref _isBusy, 0, 0) != 0; }
        }

        public static string ResolveScriptPath(string configPath)
        {
            return ResolveSiblingScript(configPath, "Switch-AgyModel.ps1");
        }

        public static string ResolveArchiveScriptPath(string configPath)
        {
            return ResolveSiblingScript(configPath, "Archive-AgyConversation.ps1");
        }

        private static string ResolveSiblingScript(string configPath, string fileName)
        {
            if (!string.IsNullOrEmpty(configPath))
            {
                string dir = Path.GetDirectoryName(configPath);
                if (!string.IsNullOrEmpty(dir))
                {
                    string candidate = Path.Combine(dir, fileName);
                    if (File.Exists(candidate)) return candidate;
                }
            }

            string baseCandidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, fileName);
            if (File.Exists(baseCandidate)) return baseCandidate;
            return "";
        }

        public bool TriggerArchive(
            string scriptPath,
            IntPtr targetHwnd,
            Action<SwitchResult> onCompleted)
        {
            if (string.IsNullOrEmpty(scriptPath) || !File.Exists(scriptPath))
                return false;

            var sb = new StringBuilder();
            long hwndVal = targetHwnd != IntPtr.Zero ? targetHwnd.ToInt64() : 0;
            if (hwndVal > 0)
            {
                sb.Append(" -WindowHandle \"");
                sb.Append(hwndVal.ToString());
                sb.Append("\"");
            }
            return RunScriptAsync(scriptPath, sb.ToString(), "agy-archive-conversation.log", "Archive-AgyConversation.ps1", onCompleted);
        }

        public bool TriggerSwitch(
            string scriptPath,
            QuickSwitchItem item,
            IntPtr targetHwnd,
            Action<SwitchResult> onCompleted)
        {
            if (string.IsNullOrEmpty(scriptPath) || !File.Exists(scriptPath) || item == null)
                return false;

            string model = item.Model ?? "";
            string level = item.Level ?? "";
            long hwndVal = targetHwnd != IntPtr.Zero ? targetHwnd.ToInt64() : 0;

            var sb = new StringBuilder();
            sb.Append(" -ModelName \"");
            sb.Append(model.Replace("\"", "\\\""));
            sb.Append("\"");
            if (!string.IsNullOrEmpty(level))
            {
                sb.Append(" -Level \"");
                sb.Append(level.Replace("\"", "\\\""));
                sb.Append("\"");
            }
            if (hwndVal > 0)
            {
                sb.Append(" -WindowHandle \"");
                sb.Append(hwndVal.ToString());
                sb.Append("\"");
            }
            return RunScriptAsync(scriptPath, sb.ToString(), "agy-model-switch.log", "Switch-AgyModel.ps1", onCompleted);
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

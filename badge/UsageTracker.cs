using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace AgyModelBadge
{
    public class UsageGroupSnapshot
    {
        public string GroupName;
        public double WeeklyFraction;
        public DateTime MeasuredAtUtc;
    }

    public static class UsageLogic
    {
        public static string FormatUsagePercent(double remainingFraction, double decimalThreshold)
        {
            double pct = remainingFraction * 100.0;
            if (double.IsNaN(pct) || double.IsInfinity(pct)) return "";
            if (pct <= 0.0) return "0%";
            if (pct >= 100.0) pct = 100.0;

            double roundedTenths = Math.Round(pct, 1, MidpointRounding.AwayFromZero);
            if (roundedTenths < decimalThreshold)
            {
                if (roundedTenths <= 0.0) return "<0.1%";
                return roundedTenths.ToString("0.0", CultureInfo.InvariantCulture) + "%";
            }

            int whole = (int)Math.Round(pct, 0, MidpointRounding.AwayFromZero);
            return whole.ToString(CultureInfo.InvariantCulture) + "%";
        }

        public static string CombineUsageAndModel(string usageText, string modelText, string separator)
        {
            bool hasUsage = !string.IsNullOrEmpty(usageText);
            bool hasModel = !string.IsNullOrEmpty(modelText);
            if (!hasUsage) return modelText ?? "";
            if (!hasModel) return usageText;
            string sep = separator ?? " \u00B7 ";
            return usageText + sep + modelText;
        }

        public static string ResolveStatePath(string configuredPath, string configFilePath)
        {
            if (!string.IsNullOrEmpty(configuredPath))
            {
                return Environment.ExpandEnvironmentVariables(configuredPath);
            }

            string configDir = !string.IsNullOrEmpty(configFilePath)
                ? Path.GetDirectoryName(Path.GetFullPath(configFilePath))
                : AppDomain.CurrentDomain.BaseDirectory;

            string siblingCandidate = Path.GetFullPath(
                Path.Combine(configDir, "..", "antigravity-quota-hook", ".state", "quota-state.json"));
            if (File.Exists(siblingCandidate)) return siblingCandidate;

            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string pluginCandidate = Path.Combine(
                Path.Combine(
                    Path.Combine(
                        Path.Combine(
                            Path.Combine(userProfile, ".gemini"),
                            "config"),
                        "plugins"),
                    "antigravity-quota-hook"),
                Path.Combine(".state", "quota-state.json"));
            if (File.Exists(pluginCandidate)) return pluginCandidate;

            return siblingCandidate;
        }

        public static Dictionary<string, UsageGroupSnapshot> ParseQuotaStateJson(string json)
        {
            var result = new Dictionary<string, UsageGroupSnapshot>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(json)) return result;

            try
            {
                var ser = new JavaScriptSerializer();
                var root = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("groups")) return result;

                var groups = root["groups"] as Dictionary<string, object>;
                if (groups == null) return result;

                foreach (KeyValuePair<string, object> kv in groups)
                {
                    var g = kv.Value as Dictionary<string, object>;
                    if (g == null) continue;

                    string groupName = GetString(g, "groupName");
                    if (string.IsNullOrEmpty(groupName)) groupName = kv.Key;

                    var weekly = g.ContainsKey("weekly") ? g["weekly"] as Dictionary<string, object> : null;
                    double frac;
                    if (weekly == null || !TryGetDouble(weekly, "remainingFraction", out frac)) continue;

                    DateTime measuredAtUtc = ParseIsoUtc(GetString(g, "measuredAt"));
                    result[groupName] = new UsageGroupSnapshot
                    {
                        GroupName = groupName,
                        WeeklyFraction = frac,
                        MeasuredAtUtc = measuredAtUtc
                    };
                }
            }
            catch
            {
                // Ignore malformed state JSON
            }
            return result;
        }

        public static Dictionary<string, UsageGroupSnapshot> ParseAgyUsageJson(string json, DateTime measuredAtUtc)
        {
            var result = new Dictionary<string, UsageGroupSnapshot>(StringComparer.OrdinalIgnoreCase);
            if (string.IsNullOrEmpty(json)) return result;

            try
            {
                var ser = new JavaScriptSerializer();
                var root = ser.DeserializeObject(json) as Dictionary<string, object>;
                if (root == null || !root.ContainsKey("command")) return result;

                var cmd = root["command"] as Dictionary<string, object>;
                if (cmd == null || !cmd.ContainsKey("data")) return result;

                var data = cmd["data"] as Dictionary<string, object>;
                if (data == null || !data.ContainsKey("groups")) return result;

                var groups = data["groups"] as IEnumerable;
                if (groups == null) return result;

                foreach (object item in groups)
                {
                    var g = item as Dictionary<string, object>;
                    if (g == null) continue;

                    string groupName = GetString(g, "name");
                    if (string.IsNullOrEmpty(groupName)) continue;

                    var buckets = g.ContainsKey("buckets") ? g["buckets"] as IEnumerable : null;
                    if (buckets == null) continue;

                    foreach (object bItem in buckets)
                    {
                        var b = bItem as Dictionary<string, object>;
                        if (b == null) continue;
                        if (!string.Equals(GetString(b, "window"), "weekly", StringComparison.OrdinalIgnoreCase))
                            continue;

                        double frac;
                        if (!TryGetDouble(b, "remaining_fraction", out frac)) continue;

                        result[groupName] = new UsageGroupSnapshot
                        {
                            GroupName = groupName,
                            WeeklyFraction = frac,
                            MeasuredAtUtc = measuredAtUtc
                        };
                        break;
                    }
                }
            }
            catch
            {
                // Ignore malformed CLI output
            }
            return result;
        }

        public static double? SelectWeeklyFraction(Dictionary<string, UsageGroupSnapshot> groups, string modelName)
        {
            UsageGroupSnapshot snap = SelectGroupSnapshot(groups, modelName);
            return snap != null ? (double?)snap.WeeklyFraction : null;
        }

        public static UsageGroupSnapshot SelectGroupSnapshot(Dictionary<string, UsageGroupSnapshot> groups, string modelName)
        {
            if (groups == null || groups.Count == 0) return null;

            bool wantsThirdParty = !string.IsNullOrEmpty(modelName) &&
                (modelName.IndexOf("claude", StringComparison.OrdinalIgnoreCase) >= 0 ||
                 modelName.IndexOf("gpt", StringComparison.OrdinalIgnoreCase) >= 0);

            if (wantsThirdParty)
            {
                foreach (UsageGroupSnapshot snap in groups.Values)
                {
                    if (!string.IsNullOrEmpty(snap.GroupName) &&
                        (snap.GroupName.IndexOf("claude", StringComparison.OrdinalIgnoreCase) >= 0 ||
                         snap.GroupName.IndexOf("gpt", StringComparison.OrdinalIgnoreCase) >= 0))
                    {
                        return snap;
                    }
                }
            }

            UsageGroupSnapshot first = null;
            foreach (UsageGroupSnapshot snap in groups.Values)
            {
                if (first == null) first = snap;
                if (!string.IsNullOrEmpty(snap.GroupName) &&
                    snap.GroupName.IndexOf("gemini", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return snap;
                }
            }
            return first;
        }

        private static string GetString(Dictionary<string, object> d, string key)
        {
            object val;
            if (!d.TryGetValue(key, out val) || val == null) return "";
            return Convert.ToString(val, CultureInfo.InvariantCulture);
        }

        private static bool TryGetDouble(Dictionary<string, object> d, string key, out double result)
        {
            result = 0.0;
            object val;
            if (!d.TryGetValue(key, out val) || val == null) return false;
            try
            {
                result = Convert.ToDouble(val, CultureInfo.InvariantCulture);
                return !double.IsNaN(result) && !double.IsInfinity(result);
            }
            catch
            {
                return false;
            }
        }

        private static DateTime ParseIsoUtc(string iso)
        {
            if (string.IsNullOrEmpty(iso)) return DateTime.MinValue;
            DateTime dt;
            if (DateTime.TryParse(
                iso,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                out dt))
            {
                return dt;
            }
            return DateTime.MinValue;
        }
    }

    public class UsageTracker
    {
        private readonly object _lock = new object();
        private readonly Dictionary<string, UsageGroupSnapshot> _groups =
            new Dictionary<string, UsageGroupSnapshot>(StringComparer.OrdinalIgnoreCase);
        private DateTime _lastStateWriteUtc = DateTime.MinValue;
        private DateTime _lastCliAttemptUtc = DateTime.MinValue;
        private bool _cliPollInFlight = false;

        public string GetUsageText(string modelName, BadgeConfig cfg, string configFilePath)
        {
            if (cfg == null || !cfg.ShowUsage) return "";

            string statePath = UsageLogic.ResolveStatePath(cfg.UsageStatePath, configFilePath);
            RefreshFromStateFileIfChanged(statePath);

            UsageGroupSnapshot selected;
            bool shouldTriggerCli = false;
            int pollMinutes = Math.Max(1, cfg.UsagePollMinutes);
            DateTime nowUtc = DateTime.UtcNow;

            lock (_lock)
            {
                selected = UsageLogic.SelectGroupSnapshot(_groups, modelName);
                bool missingOrStale = selected == null ||
                    selected.MeasuredAtUtc == DateTime.MinValue ||
                    (nowUtc - selected.MeasuredAtUtc) > TimeSpan.FromMinutes(pollMinutes);

                if (missingOrStale && !_cliPollInFlight)
                {
                    TimeSpan cooldown = _groups.Count == 0
                        ? TimeSpan.FromSeconds(60)
                        : TimeSpan.FromMinutes(pollMinutes);
                    if (nowUtc - _lastCliAttemptUtc >= cooldown)
                    {
                        _cliPollInFlight = true;
                        _lastCliAttemptUtc = nowUtc;
                        shouldTriggerCli = true;
                    }
                }
            }

            if (shouldTriggerCli)
            {
                ThreadPool.QueueUserWorkItem(PollCliInBackground);
            }

            if (selected == null) return "";
            return UsageLogic.FormatUsagePercent(selected.WeeklyFraction, cfg.UsageDecimalThreshold);
        }

        private void RefreshFromStateFileIfChanged(string statePath)
        {
            if (string.IsNullOrEmpty(statePath)) return;
            DateTime writeUtc;
            try
            {
                if (!File.Exists(statePath)) return;
                writeUtc = File.GetLastWriteTimeUtc(statePath);
            }
            catch
            {
                return;
            }

            lock (_lock)
            {
                if (writeUtc == _lastStateWriteUtc) return;
            }

            try
            {
                string json = File.ReadAllText(statePath, Encoding.UTF8);
                Dictionary<string, UsageGroupSnapshot> parsed = UsageLogic.ParseQuotaStateJson(json);
                lock (_lock)
                {
                    _lastStateWriteUtc = writeUtc;
                    MergeGroupsLocked(parsed);
                }
            }
            catch
            {
                // Ignore transient file read errors while hook is writing
            }
        }

        private void PollCliInBackground(object state)
        {
            try
            {
                var psi = new ProcessStartInfo("agy", "usage --json");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;

                using (Process proc = Process.Start(psi))
                {
                    if (proc == null) return;
                    string stdout = proc.StandardOutput.ReadToEnd();
                    if (!proc.WaitForExit(15000))
                    {
                        try { proc.Kill(); } catch { }
                        return;
                    }
                    if (proc.ExitCode != 0) return;

                    Dictionary<string, UsageGroupSnapshot> parsed =
                        UsageLogic.ParseAgyUsageJson(stdout, DateTime.UtcNow);
                    lock (_lock)
                    {
                        MergeGroupsLocked(parsed);
                    }
                }
            }
            catch
            {
                // Ignore CLI fallback failures (e.g. agy not on PATH)
            }
            finally
            {
                lock (_lock)
                {
                    _cliPollInFlight = false;
                }
            }
        }

        private void MergeGroupsLocked(Dictionary<string, UsageGroupSnapshot> incoming)
        {
            if (incoming == null) return;
            foreach (KeyValuePair<string, UsageGroupSnapshot> kv in incoming)
            {
                UsageGroupSnapshot existing;
                if (!_groups.TryGetValue(kv.Key, out existing) ||
                    kv.Value.MeasuredAtUtc >= existing.MeasuredAtUtc)
                {
                    _groups[kv.Key] = kv.Value;
                }
            }
        }
    }
}

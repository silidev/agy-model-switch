using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Web.Script.Serialization;

namespace AgyModelBadge
{
    public class BadgeRule
    {
        public string Match { get; set; }
        public string BgColor { get; set; }
        public string FgColor { get; set; }
        public string BorderColor { get; set; }
        public string Prefix { get; set; }
        public string Label { get; set; }
    }

    public class BadgeStyle
    {
        public Color BgColor;
        public Color FgColor;
        public Color BorderColor;
        public string Prefix;
        public string Label;
    }

    public class BadgeConfig
    {
        public bool Enabled { get; set; }
        public string Position { get; set; }
        public int OffsetX { get; set; }
        public int OffsetY { get; set; }
        public double FontSize { get; set; }
        public double Opacity { get; set; }
        public int PollIntervalMs { get; set; }
        public bool ShowUsage { get; set; }
        public string UsageStatePath { get; set; }
        public double UsageDecimalThreshold { get; set; }
        public int UsagePollMinutes { get; set; }
        public string UsageSeparator { get; set; }
        public bool ShowQuickSwitch { get; set; }
        public List<QuickSwitchItem> QuickSwitchItems { get; set; }
        public List<BadgeRule> Rules { get; set; }

        public static BadgeConfig CreateDefault()
        {
            var cfg = new BadgeConfig();
            cfg.Enabled = true;
            cfg.Position = "right";
            cfg.OffsetX = 10;
            cfg.OffsetY = 0;
            cfg.FontSize = 10.5;
            cfg.Opacity = 0.94;
            cfg.PollIntervalMs = 350;
            cfg.ShowUsage = true;
            cfg.UsageStatePath = "";
            cfg.UsageDecimalThreshold = 3.0;
            cfg.UsagePollMinutes = 5;
            cfg.UsageSeparator = " \u00B7 ";
            cfg.ShowQuickSwitch = true;
            cfg.QuickSwitchItems = QuickSwitchLogic.CreateDefaultItems();
            cfg.Rules = new List<BadgeRule>
            {
                NewRule("Orchestrator", "#5B4B8A", "#F8FAFC", "#C4B5FD", "", "Orchestrator"),
                NewRule("Helium Low", "#475569", "#F8FAFC", "#94A3B8", "", "Flash Low"),
                NewRule("Helium Medium", "#3B6EA5", "#F8FAFC", "#93C5FD", "", "Flash Medium"),
                NewRule("Neon", "#8C6239", "#F8FAFC", "#D6B28D", "", ""),
                NewRule("Carbon", "#2E4A7D", "#F8FAFC", "#93B4E8", "", ""),
                NewRule("", "#334155", "#F8FAFC", "#94A3B8", "", "")
            };
            return cfg;
        }

        private static BadgeRule NewRule(string match, string bg, string fg, string border, string prefix, string label)
        {
            var r = new BadgeRule();
            r.Match = match;
            r.BgColor = bg;
            r.FgColor = fg;
            r.BorderColor = border;
            r.Prefix = prefix;
            r.Label = label;
            return r;
        }

        public static BadgeConfig Load(string path)
        {
            var cfg = CreateDefault();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                return cfg;

            try
            {
                string json = File.ReadAllText(path);
                var ser = new JavaScriptSerializer();
                var raw = ser.Deserialize<Dictionary<string, object>>(json);
                if (raw == null) return cfg;

                if (raw.ContainsKey("enabled")) cfg.Enabled = Convert.ToBoolean(raw["enabled"]);
                if (raw.ContainsKey("position") && raw["position"] != null) cfg.Position = Convert.ToString(raw["position"]);
                if (raw.ContainsKey("offsetX")) cfg.OffsetX = Convert.ToInt32(raw["offsetX"]);
                if (raw.ContainsKey("offsetY")) cfg.OffsetY = Convert.ToInt32(raw["offsetY"]);
                if (raw.ContainsKey("fontSize")) cfg.FontSize = Math.Max(7.0, Math.Min(28.0, Convert.ToDouble(raw["fontSize"])));
                if (raw.ContainsKey("opacity")) cfg.Opacity = Math.Max(0.2, Math.Min(1.0, Convert.ToDouble(raw["opacity"])));
                if (raw.ContainsKey("pollIntervalMs")) cfg.PollIntervalMs = Math.Max(100, Math.Min(5000, Convert.ToInt32(raw["pollIntervalMs"])));
                if (raw.ContainsKey("showUsage")) cfg.ShowUsage = Convert.ToBoolean(raw["showUsage"]);
                if (raw.ContainsKey("usageStatePath") && raw["usageStatePath"] != null) cfg.UsageStatePath = Convert.ToString(raw["usageStatePath"]);
                if (raw.ContainsKey("usageDecimalThreshold")) cfg.UsageDecimalThreshold = Math.Max(0.0, Math.Min(100.0, Convert.ToDouble(raw["usageDecimalThreshold"])));
                if (raw.ContainsKey("usagePollMinutes")) cfg.UsagePollMinutes = Math.Max(1, Math.Min(60, Convert.ToInt32(raw["usagePollMinutes"])));
                if (raw.ContainsKey("usageSeparator") && raw["usageSeparator"] != null) cfg.UsageSeparator = Convert.ToString(raw["usageSeparator"]);
                if (raw.ContainsKey("showQuickSwitch")) cfg.ShowQuickSwitch = Convert.ToBoolean(raw["showQuickSwitch"]);

                if (raw.ContainsKey("quickSwitchItems") && raw["quickSwitchItems"] is object[])
                {
                    var parsedItems = QuickSwitchLogic.ParseItems((object[])raw["quickSwitchItems"]);
                    if (parsedItems.Count > 0) cfg.QuickSwitchItems = parsedItems;
                }

                if (raw.ContainsKey("rules") && raw["rules"] is object[])
                {
                    var parsed = ParseRules((object[])raw["rules"]);
                    if (parsed.Count > 0) cfg.Rules = parsed;
                }
            }
            catch
            {
                return CreateDefault();
            }
            return cfg;
        }

        private static List<BadgeRule> ParseRules(object[] items)
        {
            var list = new List<BadgeRule>();
            foreach (object item in items)
            {
                var d = item as Dictionary<string, object>;
                if (d == null) continue;
                var r = new BadgeRule();
                r.Match = d.ContainsKey("match") && d["match"] != null ? Convert.ToString(d["match"]) : "";
                r.BgColor = d.ContainsKey("bgColor") && d["bgColor"] != null ? Convert.ToString(d["bgColor"]) : "#334155";
                r.FgColor = d.ContainsKey("fgColor") && d["fgColor"] != null ? Convert.ToString(d["fgColor"]) : "#F8FAFC";
                r.BorderColor = d.ContainsKey("borderColor") && d["borderColor"] != null ? Convert.ToString(d["borderColor"]) : "#94A3B8";
                r.Prefix = d.ContainsKey("prefix") && d["prefix"] != null ? Convert.ToString(d["prefix"]) : "";
                r.Label = d.ContainsKey("label") && d["label"] != null ? Convert.ToString(d["label"]) : "";
                list.Add(r);
            }
            return list;
        }
    }

    public static class BadgeLogic
    {
        private const string Prefix = "Select model, current:";

        public static string ParseModelName(string buttonName)
        {
            if (string.IsNullOrEmpty(buttonName)) return "";
            if (!buttonName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)) return "";

            string rest = buttonName.Substring(Prefix.Length).Trim();
            int dotIdx = rest.IndexOf(". ", StringComparison.Ordinal);
            if (dotIdx >= 0)
            {
                rest = rest.Substring(0, dotIdx).Trim();
            }
            return rest;
        }

        public static BadgeStyle ResolveStyle(BadgeConfig cfg, string modelName)
        {
            BadgeRule fallback = null;
            if (cfg != null && cfg.Rules != null)
            {
                foreach (BadgeRule r in cfg.Rules)
                {
                    if (string.IsNullOrEmpty(r.Match))
                    {
                        if (fallback == null) fallback = r;
                        continue;
                    }
                    if (!string.IsNullOrEmpty(modelName) && MatchesAllTokens(modelName, r.Match))
                    {
                        return ToStyle(r);
                    }
                }
            }
            if (fallback != null) return ToStyle(fallback);

            var def = new BadgeStyle();
            def.BgColor = ColorTranslator.FromHtml("#334155");
            def.FgColor = ColorTranslator.FromHtml("#F8FAFC");
            def.BorderColor = ColorTranslator.FromHtml("#94A3B8");
            def.Prefix = "";
            def.Label = "";
            return def;
        }

        public static bool MatchesAllTokens(string modelName, string matchPattern)
        {
            string[] tokens = matchPattern.Split(new char[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length == 0) return false;
            foreach (string token in tokens)
            {
                if (modelName.IndexOf(token, StringComparison.OrdinalIgnoreCase) < 0)
                    return false;
            }
            return true;
        }

        public static string FormatDisplayText(BadgeStyle style, string modelName)
        {
            if (style != null && !string.IsNullOrEmpty(style.Label))
                return style.Label;
            if (style != null && !string.IsNullOrEmpty(style.Prefix))
                return style.Prefix + " " + modelName;
            return modelName ?? "";
        }

        private static BadgeStyle ToStyle(BadgeRule r)
        {
            var s = new BadgeStyle();
            s.BgColor = SafeColor(r.BgColor, "#334155");
            s.FgColor = SafeColor(r.FgColor, "#F8FAFC");
            s.BorderColor = SafeColor(r.BorderColor, "#94A3B8");
            s.Prefix = r.Prefix ?? "";
            s.Label = r.Label ?? "";
            return s;
        }

        private static Color SafeColor(string html, string fallback)
        {
            try { return ColorTranslator.FromHtml(html); }
            catch { return ColorTranslator.FromHtml(fallback); }
        }

        public static Rectangle ComputeBounds(
            string position,
            Rectangle btnRect,
            Rectangle winRect,
            Size badgeSize,
            int offsetX,
            int offsetY)
        {
            string pos = string.IsNullOrEmpty(position) ? "right" : position.Trim().ToLowerInvariant();
            int x;
            int y;

            if (pos == "titlebar")
            {
                x = winRect.Left + (winRect.Width - badgeSize.Width) / 2 + offsetX;
                y = winRect.Top + 8 + offsetY;
            }
            else if (pos == "overlay")
            {
                x = btnRect.Left + (btnRect.Width - badgeSize.Width) / 2 + offsetX;
                y = btnRect.Top + (btnRect.Height - badgeSize.Height) / 2 + offsetY;
            }
            else if (pos == "above")
            {
                x = btnRect.Left + offsetX;
                y = btnRect.Top - badgeSize.Height - 6 + offsetY;
            }
            else
            {
                x = btnRect.Right + offsetX;
                y = btnRect.Top + (btnRect.Height - badgeSize.Height) / 2 + offsetY;
                if (x + badgeSize.Width > winRect.Right - 16)
                {
                    x = btnRect.Left + offsetX;
                    y = btnRect.Top - badgeSize.Height - 6 + offsetY;
                }
            }

            if (x < winRect.Left + 8) x = winRect.Left + 8;
            if (y < winRect.Top + 8) y = winRect.Top + 8;
            return new Rectangle(x, y, badgeSize.Width, badgeSize.Height);
        }

        public static bool IsRectInsideWindow(Rectangle btnRect, Rectangle winRect)
        {
            if (btnRect.Width <= 0 || btnRect.Height <= 0) return false;
            if (winRect.Width <= 0 || winRect.Height <= 0) return false;
            Rectangle overlap = Rectangle.Intersect(btnRect, winRect);
            return overlap.Width > 0 && overlap.Height > 0;
        }

        public static bool ShouldHoldLastSnapshot(bool sameWindow, DateTime lastSuccessUtc, DateTime nowUtc, int graceMs)
        {
            if (!sameWindow || lastSuccessUtc == DateTime.MinValue || graceMs <= 0) return false;
            double elapsedMs = (nowUtc - lastSuccessUtc).TotalMilliseconds;
            return elapsedMs >= 0 && elapsedMs <= graceMs;
        }
    }
}

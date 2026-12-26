using System;
using System.Collections.Generic;
using System.Drawing;

namespace AgyModelBadge
{
    public class QuickSwitchItem
    {
        public string Type { get; set; }
        public string Text { get; set; }
        public string Action { get; set; }
        public string Model { get; set; }
        public string Level { get; set; }
        public string Match { get; set; }
        public string AccentColor { get; set; }
        public int GapBefore { get; set; }
    }

    public class LayoutElement
    {
        public QuickSwitchItem Item;
        public int ItemIndex;
        public bool IsBadge;
        public bool IsButton;
        public Rectangle Bounds;
    }

    public class OverlayLayout
    {
        public Rectangle GripRect;
        public Rectangle BadgeRect;
        public List<LayoutElement> Elements;
        public Size TotalSize;
    }

    public class ActionHotkey
    {
        public byte[] Modifiers;
        public byte Key;
        public string Label;
    }

    public static class QuickSwitchLogic
    {
        public const int GripWidth = 14;
        public const int GripGapAfter = 4;

        private const byte VK_SHIFT = 0x10;
        private const byte VK_CONTROL = 0x11;
        private const byte VK_MENU = 0x12;
        private const byte VK_A = 0x41;
        private const byte VK_P = 0x50;

        public static ActionHotkey ResolveActionHotkey(string action)
        {
            string normalized = (action ?? "").Trim().ToLowerInvariant();
            if (normalized == "archive")
            {
                var hk = new ActionHotkey();
                hk.Modifiers = new byte[] { VK_CONTROL, VK_MENU };
                hk.Key = VK_A;
                hk.Label = "Ctrl+Alt+A";
                return hk;
            }
            if (normalized == "unpin" || normalized == "pin")
            {
                var hk = new ActionHotkey();
                hk.Modifiers = new byte[] { VK_MENU, VK_SHIFT };
                hk.Key = VK_P;
                hk.Label = "Alt+Shift+P";
                return hk;
            }
            return null;
        }

        public static List<QuickSwitchItem> CreateDefaultItems()
        {
            return new List<QuickSwitchItem>
            {
                NewLabel("Flash:", 10),
                NewButton("Low", "Gemini Helium", "Low", "Helium Low", "#94A3B8", 5),
                NewButton("Med", "Gemini Helium", "Medium", "Helium Medium", "#93C5FD", 4),
                NewButton("Orchestrator", "Orchestrator", "Gemini Neon Medium", "Orchestrator", "#C4B5FD", 8),
                NewButton("Sonnet", "Claude Sonnet 5.5", "Medium", "Sonnet", "#FDBA74", 8),
                NewAction("Archive", "archive", "#FBBF24", 8)
            };
        }

        private static QuickSwitchItem NewAction(string text, string action, string accentColor, int gapBefore)
        {
            var item = new QuickSwitchItem();
            item.Type = "action";
            item.Text = text;
            item.Action = action;
            item.Model = "";
            item.Level = "";
            item.Match = "";
            item.AccentColor = accentColor;
            item.GapBefore = gapBefore;
            return item;
        }

        private static QuickSwitchItem NewLabel(string text, int gapBefore)
        {
            var item = new QuickSwitchItem();
            item.Type = "label";
            item.Text = text;
            item.Action = "";
            item.Model = "";
            item.Level = "";
            item.Match = "";
            item.AccentColor = "";
            item.GapBefore = gapBefore;
            return item;
        }

        private static QuickSwitchItem NewButton(
            string text, string model, string level, string match, string accentColor, int gapBefore)
        {
            var item = new QuickSwitchItem();
            item.Type = "button";
            item.Text = text;
            item.Action = "";
            item.Model = model;
            item.Level = level;
            item.Match = match;
            item.AccentColor = accentColor;
            item.GapBefore = gapBefore;
            return item;
        }

        public static List<QuickSwitchItem> ParseItems(object[] items)
        {
            var list = new List<QuickSwitchItem>();
            if (items == null) return list;

            foreach (object obj in items)
            {
                var d = obj as Dictionary<string, object>;
                if (d == null) continue;

                var item = new QuickSwitchItem();
                item.Type = GetString(d, "type", "button");
                item.Text = GetString(d, "text", "");
                item.Action = GetString(d, "action", "");
                item.Model = GetString(d, "model", "");
                item.Level = GetString(d, "level", "");
                item.Match = GetString(d, "match", "");
                item.AccentColor = GetString(d, "accentColor", "#94A3B8");
                item.GapBefore = GetInt(d, "gapBefore", 4);
                if (!string.IsNullOrEmpty(item.Text))
                {
                    list.Add(item);
                }
            }
            return list;
        }

        private static string GetString(Dictionary<string, object> d, string key, string fallback)
        {
            if (d.ContainsKey(key) && d[key] != null)
                return Convert.ToString(d[key]);
            return fallback;
        }

        private static int GetInt(Dictionary<string, object> d, string key, int fallback)
        {
            if (d.ContainsKey(key) && d[key] != null)
            {
                try { return Convert.ToInt32(d[key]); }
                catch { return fallback; }
            }
            return fallback;
        }

        public static bool IsActionItem(QuickSwitchItem item)
        {
            if (item == null) return false;
            return string.Equals(item.Type, "action", StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrEmpty(item.Action);
        }

        public static bool IsItemActive(QuickSwitchItem item, string currentModelName)
        {
            if (item == null || string.IsNullOrEmpty(currentModelName)) return false;
            if (!string.Equals(item.Type, "button", StringComparison.OrdinalIgnoreCase)) return false;
            if (string.IsNullOrEmpty(item.Match)) return false;
            return BadgeLogic.MatchesAllTokens(currentModelName, item.Match);
        }

        public static OverlayLayout ComputeLayout(
            Size badgeSize,
            List<QuickSwitchItem> items,
            Func<string, bool, Size> measureText)
        {
            var layout = new OverlayLayout();
            layout.Elements = new List<LayoutElement>();

            int badgeW = Math.Max(1, badgeSize.Width);
            int badgeH = Math.Max(1, badgeSize.Height);
            layout.GripRect = new Rectangle(1, 1, GripWidth, badgeH);
            int badgeX = 1 + GripWidth + GripGapAfter;
            layout.BadgeRect = new Rectangle(badgeX, 1, badgeW, badgeH);

            var badgeElem = new LayoutElement();
            badgeElem.Item = null;
            badgeElem.ItemIndex = -1;
            badgeElem.IsBadge = true;
            badgeElem.IsButton = false;
            badgeElem.Bounds = layout.BadgeRect;
            layout.Elements.Add(badgeElem);

            int curX = badgeX + badgeW;
            int maxH = badgeH;

            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    QuickSwitchItem item = items[i];
                    if (item == null || string.IsNullOrEmpty(item.Text)) continue;

                    bool isButton = !string.Equals(item.Type, "label", StringComparison.OrdinalIgnoreCase);
                    int gap = Math.Max(0, item.GapBefore);
                    curX += gap;

                    Size textSz = measureText != null ? measureText(item.Text, isButton) : new Size(40, 16);
                    int elemW = isButton ? (textSz.Width + 16) : (textSz.Width + 2);
                    int elemH = isButton ? Math.Min(badgeH, Math.Max(20, textSz.Height + 8)) : (textSz.Height + 2);
                    int elemY = 1 + (badgeH - elemH) / 2;
                    if (elemY < 1) elemY = 1;

                    var rect = new Rectangle(curX, elemY, elemW, elemH);
                    var elem = new LayoutElement();
                    elem.Item = item;
                    elem.ItemIndex = i;
                    elem.IsBadge = false;
                    elem.IsButton = isButton;
                    elem.Bounds = rect;
                    layout.Elements.Add(elem);

                    curX += elemW;
                    if (elemH > maxH) maxH = elemH;
                }
            }

            layout.TotalSize = new Size(curX + 1, maxH + 2);
            return layout;
        }

        public static bool HitTestGrip(OverlayLayout layout, Point clientPoint)
        {
            if (layout == null || layout.GripRect.Width <= 0 || layout.GripRect.Height <= 0)
                return false;
            return layout.GripRect.Contains(clientPoint);
        }

        public static int HitTestButton(OverlayLayout layout, Point clientPoint)
        {
            if (layout == null || layout.Elements == null) return -1;
            foreach (LayoutElement elem in layout.Elements)
            {
                if (elem.IsButton && elem.Bounds.Contains(clientPoint))
                {
                    return elem.ItemIndex;
                }
            }
            return -1;
        }
    }
}

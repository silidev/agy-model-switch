using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AgyModelBadge
{
    public class BadgeForm : Form
    {
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_LAYERED = 0x00080000;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private const int WM_NCHITTEST = 0x0084;
        private const int WM_MOUSEACTIVATE = 0x0021;
        private const int HTTRANSPARENT = -1;
        private const int HTCLIENT = 1;
        private const int MA_NOACTIVATE = 3;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint GW_HWNDPREV = 3;

        private const byte AC_SRC_OVER = 0x00;
        private const byte AC_SRC_ALPHA = 0x01;
        private const int ULW_ALPHA = 0x00000002;

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct SIZE
        {
            public int cx;
            public int cy;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct BLENDFUNCTION
        {
            public byte BlendOp;
            public byte BlendFlags;
            public byte SourceConstantAlpha;
            public byte AlphaFormat;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UpdateLayeredWindow(
            IntPtr hwnd, IntPtr hdcDst, ref POINT pptDst, ref SIZE psize,
            IntPtr hdcSrc, ref POINT pptSrc, int crKey, ref BLENDFUNCTION pblend, int dwFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteDC(IntPtr hdc);

        [DllImport("gdi32.dll")]
        private static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        private static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        public event Action<int, QuickSwitchItem> QuickSwitchClicked;
        public event Action<int, int> DragMoved;
        public event Action DragResetRequested;

        private string _text = "";
        private string _currentModelName = "";
        private Color _bgColor = Color.FromArgb(51, 65, 85);
        private Color _fgColor = Color.White;
        private Color _borderColor = Color.FromArgb(148, 163, 184);
        private Font _badgeFont;
        private Font _qsFont;
        private Font _qsLabelFont;
        private float _fontSize = 10.5f;
        private double _opacity = 0.94;
        private Rectangle _lastBounds = Rectangle.Empty;
        private OverlayLayout _layout = null;

        private int _hoverIndex = -1;
        private int _pressedIndex = -1;
        private int _switchingIndex = -1;
        private bool _gripHover = false;
        private bool _isDragging = false;
        private Point _dragStartScreen = Point.Empty;
        private Point _dragStartFormPos = Point.Empty;

        public bool IsDragging
        {
            get { return _isDragging; }
        }

        public BadgeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            EnsureFonts(_fontSize);
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_MOUSEACTIVATE)
            {
                m.Result = new IntPtr(MA_NOACTIVATE);
                return;
            }
            if (m.Msg == WM_NCHITTEST)
            {
                if (_isDragging)
                {
                    m.Result = new IntPtr(HTCLIENT);
                    return;
                }
                int lp = m.LParam.ToInt32();
                int sx = (short)(lp & 0xFFFF);
                int sy = (short)((lp >> 16) & 0xFFFF);
                Point clientPt = PointToClient(new Point(sx, sy));
                bool hitGrip = QuickSwitchLogic.HitTestGrip(_layout, clientPt);
                int hitBtn = hitGrip ? -1 : QuickSwitchLogic.HitTestButton(_layout, clientPt);
                m.Result = new IntPtr((hitGrip || hitBtn >= 0) ? HTCLIENT : HTTRANSPARENT);
                return;
            }
            base.WndProc(ref m);
        }

        public OverlayLayout MeasureOverlay(string text, float fontSize, List<QuickSwitchItem> quickItems)
        {
            EnsureFonts(fontSize);
            Size badgeTextSz = MeasureGdiPlusText(text ?? "", _badgeFont);
            Size badgeSize = new Size(badgeTextSz.Width + 24, badgeTextSz.Height + 10);

            return QuickSwitchLogic.ComputeLayout(badgeSize, quickItems, delegate(string itemText, bool isButton)
            {
                Font f = isButton ? _qsFont : _qsLabelFont;
                return MeasureGdiPlusText(itemText, f);
            });
        }

        private static Size MeasureGdiPlusText(string text, Font font)
        {
            if (string.IsNullOrEmpty(text)) return new Size(0, (int)Math.Ceiling(font.GetHeight()));
            using (var bmp = new Bitmap(1, 1, PixelFormat.Format32bppPArgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                using (StringFormat fmt = CreateTextFormat())
                {
                    SizeF sz = g.MeasureString(text, font, new PointF(0, 0), fmt);
                    return new Size((int)Math.Ceiling(sz.Width), (int)Math.Ceiling(sz.Height));
                }
            }
        }

        private static StringFormat CreateTextFormat()
        {
            var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
            fmt.FormatFlags |= StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces;
            return fmt;
        }

        public bool UpdateView(
            string text,
            string currentModelName,
            BadgeStyle style,
            OverlayLayout layout,
            Rectangle bounds,
            double opacity,
            float fontSize,
            IntPtr targetHwnd)
        {
            EnsureFonts(fontSize);

            bool needsRepaint =
                !Visible ||
                _text != text ||
                _currentModelName != (currentModelName ?? "") ||
                _bgColor != style.BgColor ||
                _fgColor != style.FgColor ||
                _borderColor != style.BorderColor ||
                Math.Abs(_opacity - opacity) > 0.005 ||
                _lastBounds != bounds ||
                _layout == null ||
                _layout.TotalSize != layout.TotalSize ||
                (_layout.Elements != null ? _layout.Elements.Count : 0) != (layout.Elements != null ? layout.Elements.Count : 0);

            _text = text;
            _currentModelName = currentModelName ?? "";
            _bgColor = style.BgColor;
            _fgColor = style.FgColor;
            _borderColor = style.BorderColor;
            _opacity = opacity;
            _layout = layout;
            _lastBounds = bounds;

            if (!Visible)
            {
                Bounds = bounds;
                Show();
                SetWindowPos(Handle, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                RenderLayered();
                return false;
            }

            if (needsRepaint)
            {
                Bounds = bounds;
                SetWindowPos(Handle, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
                RenderLayered();
                return false;
            }

            if (!IsWindowVisible(Handle) || (targetHwnd != IntPtr.Zero && !IsAboveWindow(Handle, targetHwnd)))
            {
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                return true;
            }

            return false;
        }

        public void SetSwitchingIndex(int idx)
        {
            if (_switchingIndex == idx) return;
            _switchingIndex = idx;
            if (Visible && _layout != null) RenderLayered();
        }

        public void HideBadge()
        {
            _isDragging = false;
            _gripHover = false;
            Capture = false;
            _hoverIndex = -1;
            _pressedIndex = -1;
            _switchingIndex = -1;
            if (Visible) Hide();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_isDragging)
            {
                Point curScreen = Cursor.Position;
                int nx = _dragStartFormPos.X + (curScreen.X - _dragStartScreen.X);
                int ny = _dragStartFormPos.Y + (curScreen.Y - _dragStartScreen.Y);
                if (nx != _lastBounds.X || ny != _lastBounds.Y)
                {
                    _lastBounds.X = nx;
                    _lastBounds.Y = ny;
                    SetWindowPos(Handle, HWND_TOPMOST, nx, ny, 0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
                }
                return;
            }

            bool gripHit = QuickSwitchLogic.HitTestGrip(_layout, e.Location);
            int hit = gripHit ? -1 : QuickSwitchLogic.HitTestButton(_layout, e.Location);
            Cursor = gripHit ? Cursors.SizeAll : (hit >= 0 ? Cursors.Hand : Cursors.Default);
            if (gripHit != _gripHover || hit != _hoverIndex)
            {
                _gripHover = gripHit;
                _hoverIndex = hit;
                if (Visible && _layout != null) RenderLayered();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_isDragging) return;
            Cursor = Cursors.Default;
            if (_gripHover || _hoverIndex != -1 || _pressedIndex != -1)
            {
                _gripHover = false;
                _hoverIndex = -1;
                _pressedIndex = -1;
                if (Visible && _layout != null) RenderLayered();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;

            if (QuickSwitchLogic.HitTestGrip(_layout, e.Location))
            {
                if (e.Clicks >= 2)
                {
                    if (DragResetRequested != null) DragResetRequested();
                    return;
                }
                _isDragging = true;
                _gripHover = true;
                _dragStartScreen = Cursor.Position;
                _dragStartFormPos = new Point(_lastBounds.X, _lastBounds.Y);
                Capture = true;
                Cursor = Cursors.SizeAll;
                if (Visible && _layout != null) RenderLayered();
                return;
            }

            int hit = QuickSwitchLogic.HitTestButton(_layout, e.Location);
            if (hit != _pressedIndex)
            {
                _pressedIndex = hit;
                if (Visible && _layout != null) RenderLayered();
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left) return;

            if (_isDragging)
            {
                _isDragging = false;
                Capture = false;
                Point curScreen = Cursor.Position;
                int dx = curScreen.X - _dragStartScreen.X;
                int dy = curScreen.Y - _dragStartScreen.Y;
                if ((dx != 0 || dy != 0) && DragMoved != null)
                {
                    DragMoved(dx, dy);
                }
                if (Visible && _layout != null) RenderLayered();
                return;
            }

            int hit = QuickSwitchLogic.HitTestButton(_layout, e.Location);
            int downIdx = _pressedIndex;
            _pressedIndex = -1;
            if (Visible && _layout != null) RenderLayered();

            if (downIdx >= 0 && hit == downIdx && _layout != null && _layout.Elements != null)
            {
                QuickSwitchItem clickedItem = null;
                foreach (LayoutElement el in _layout.Elements)
                {
                    if (el.IsButton && el.ItemIndex == hit)
                    {
                        clickedItem = el.Item;
                        break;
                    }
                }
                if (clickedItem != null && QuickSwitchClicked != null)
                {
                    QuickSwitchClicked(hit, clickedItem);
                }
            }
        }

        private void RenderLayered()
        {
            if (_layout == null || _lastBounds.Width <= 0 || _lastBounds.Height <= 0 || !IsHandleCreated)
                return;

            using (var bmp = new Bitmap(_lastBounds.Width, _lastBounds.Height, PixelFormat.Format32bppPArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

                    using (StringFormat centerFmt = CreateCenteredFormat())
                    using (StringFormat typoFmt = CreateTextFormat())
                    {
                        DrawGrip(g, _layout.GripRect);
                        DrawPill(g, _layout.BadgeRect, 11, _bgColor, _borderColor, 1.5f);
                        RectangleF badgeTextRect = new RectangleF(
                            _layout.BadgeRect.X, _layout.BadgeRect.Y,
                            _layout.BadgeRect.Width, _layout.BadgeRect.Height);
                        using (var fgBrush = new SolidBrush(_fgColor))
                        {
                            g.DrawString(_text ?? "", _badgeFont, fgBrush, badgeTextRect, centerFmt);
                        }

                        if (_layout.Elements != null)
                        {
                            foreach (LayoutElement el in _layout.Elements)
                            {
                                if (el.IsBadge || el.Item == null) continue;
                                if (el.IsButton)
                                {
                                    DrawQuickButton(g, el, centerFmt);
                                }
                                else
                                {
                                    DrawFloatingLabel(g, el, typoFmt);
                                }
                            }
                        }
                    }
                }

                ApplyLayeredBitmap(bmp);
            }
        }

        private void DrawGrip(Graphics g, Rectangle bounds)
        {
            if (bounds.Width <= 0 || bounds.Height <= 0) return;

            bool active = _isDragging || _gripHover;
            Color bg = active ? Color.FromArgb(230, 51, 65, 85) : Color.FromArgb(165, 30, 41, 59);
            Color border = active ? Color.FromArgb(235, 147, 197, 253) : Color.FromArgb(140, 71, 85, 105);
            Color dotColor = active ? Color.FromArgb(255, 248, 250, 252) : Color.FromArgb(215, 148, 163, 184);

            DrawPill(g, bounds, 6, bg, border, active ? 1.2f : 1.0f);

            const float dotSize = 2.4f;
            const float colGap = 4.2f;
            const float rowGap = 4.5f;
            float cx = bounds.X + bounds.Width / 2f;
            float cy = bounds.Y + bounds.Height / 2f;

            using (var dotBrush = new SolidBrush(dotColor))
            {
                for (int row = -1; row <= 1; row++)
                {
                    float dy = cy + row * rowGap - dotSize / 2f;
                    g.FillEllipse(dotBrush, cx - colGap / 2f - dotSize / 2f, dy, dotSize, dotSize);
                    g.FillEllipse(dotBrush, cx + colGap / 2f - dotSize / 2f, dy, dotSize, dotSize);
                }
            }
        }

        private void DrawFloatingLabel(Graphics g, LayoutElement el, StringFormat fmt)
        {
            float tx = el.Bounds.X + 1;
            float ty = el.Bounds.Y + 1;
            using (var shadowBrush = new SolidBrush(Color.FromArgb(200, 15, 23, 42)))
            using (var textBrush = new SolidBrush(Color.FromArgb(235, 226, 232, 240)))
            {
                g.DrawString(el.Item.Text, _qsLabelFont, shadowBrush, new PointF(tx + 1f, ty + 1f), fmt);
                g.DrawString(el.Item.Text, _qsLabelFont, textBrush, new PointF(tx, ty), fmt);
            }
        }

        private void DrawQuickButton(Graphics g, LayoutElement el, StringFormat centerFmt)
        {
            bool isActive = QuickSwitchLogic.IsItemActive(el.Item, _currentModelName);
            bool isHover = (_hoverIndex == el.ItemIndex);
            bool isPressed = (_pressedIndex == el.ItemIndex);
            bool isSwitching = (_switchingIndex == el.ItemIndex);

            Color accent = SafeColor(el.Item.AccentColor, "#94A3B8");
            Color bg;
            Color border;
            Color fg;

            if (isSwitching || isPressed)
            {
                bg = BlendColor(accent, Color.FromArgb(30, 41, 59), 0.45f);
                border = Color.White;
                fg = Color.White;
            }
            else if (isActive)
            {
                bg = BlendColor(accent, Color.FromArgb(30, 41, 59), 0.38f);
                border = accent;
                fg = Color.White;
            }
            else if (isHover)
            {
                bg = Color.FromArgb(245, 51, 65, 85);
                border = accent;
                fg = Color.FromArgb(248, 250, 252);
            }
            else
            {
                bg = Color.FromArgb(230, 30, 41, 59);
                border = Color.FromArgb(220, 71, 85, 105);
                fg = Color.FromArgb(226, 232, 240);
            }

            DrawPill(g, el.Bounds, 7, bg, border, (isActive || isHover || isSwitching) ? 1.5f : 1.0f);

            RectangleF textRect = new RectangleF(el.Bounds.X, el.Bounds.Y, el.Bounds.Width, el.Bounds.Height);
            using (var fgBrush = new SolidBrush(fg))
            {
                g.DrawString(el.Item.Text, _qsFont, fgBrush, textRect, centerFmt);
            }
        }

        private static void DrawPill(Graphics g, Rectangle bounds, int radius, Color bg, Color border, float borderWidth)
        {
            Rectangle rect = new Rectangle(bounds.X, bounds.Y, Math.Max(1, bounds.Width - 1), Math.Max(1, bounds.Height - 1));
            using (GraphicsPath path = CreateRoundRect(rect, radius))
            using (var bgBrush = new SolidBrush(bg))
            using (var pen = new Pen(border, borderWidth))
            {
                g.FillPath(bgBrush, path);
                g.DrawPath(pen, path);
            }
        }

        private static StringFormat CreateCenteredFormat()
        {
            var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
            fmt.Alignment = StringAlignment.Center;
            fmt.LineAlignment = StringAlignment.Center;
            fmt.FormatFlags |= StringFormatFlags.NoWrap;
            return fmt;
        }

        private void ApplyLayeredBitmap(Bitmap bmp)
        {
            IntPtr screenDc = GetDC(IntPtr.Zero);
            IntPtr memDc = IntPtr.Zero;
            IntPtr hBitmap = IntPtr.Zero;
            IntPtr oldBitmap = IntPtr.Zero;
            try
            {
                memDc = CreateCompatibleDC(screenDc);
                hBitmap = bmp.GetHbitmap(Color.FromArgb(0));
                oldBitmap = SelectObject(memDc, hBitmap);

                var topPos = new POINT { x = _lastBounds.X, y = _lastBounds.Y };
                var size = new SIZE { cx = bmp.Width, cy = bmp.Height };
                var srcPos = new POINT { x = 0, y = 0 };
                byte alpha = (byte)Math.Max(20, Math.Min(255, (int)Math.Round(_opacity * 255.0)));
                var blend = new BLENDFUNCTION
                {
                    BlendOp = AC_SRC_OVER,
                    BlendFlags = 0,
                    SourceConstantAlpha = alpha,
                    AlphaFormat = AC_SRC_ALPHA
                };

                UpdateLayeredWindow(Handle, screenDc, ref topPos, ref size, memDc, ref srcPos, 0, ref blend, ULW_ALPHA);
            }
            finally
            {
                if (oldBitmap != IntPtr.Zero && memDc != IntPtr.Zero) SelectObject(memDc, oldBitmap);
                if (hBitmap != IntPtr.Zero) DeleteObject(hBitmap);
                if (memDc != IntPtr.Zero) DeleteDC(memDc);
                if (screenDc != IntPtr.Zero) ReleaseDC(IntPtr.Zero, screenDc);
            }
        }

        private static Color SafeColor(string html, string fallback)
        {
            try { return ColorTranslator.FromHtml(html); }
            catch { return ColorTranslator.FromHtml(fallback); }
        }

        private static Color BlendColor(Color fg, Color bg, float fgWeight)
        {
            int r = (int)Math.Round(fg.R * fgWeight + bg.R * (1f - fgWeight));
            int gr = (int)Math.Round(fg.G * fgWeight + bg.G * (1f - fgWeight));
            int b = (int)Math.Round(fg.B * fgWeight + bg.B * (1f - fgWeight));
            return Color.FromArgb(245, Math.Max(0, Math.Min(255, r)), Math.Max(0, Math.Min(255, gr)), Math.Max(0, Math.Min(255, b)));
        }

        private static bool IsAboveWindow(IntPtr badgeHwnd, IntPtr targetHwnd)
        {
            IntPtr cur = targetHwnd;
            for (int i = 0; i < 64 && cur != IntPtr.Zero; i++)
            {
                cur = GetWindow(cur, GW_HWNDPREV);
                if (cur == badgeHwnd) return true;
            }
            return false;
        }

        private void EnsureFonts(float fontSize)
        {
            if (Math.Abs(_fontSize - fontSize) < 0.05f && _badgeFont != null && _qsFont != null && _qsLabelFont != null)
                return;

            _fontSize = fontSize;
            DisposeFonts();
            _badgeFont = new Font("Segoe UI", _fontSize, FontStyle.Bold, GraphicsUnit.Point);
            float qsSize = Math.Max(7.5f, _fontSize - 1.0f);
            _qsFont = new Font("Segoe UI", qsSize, FontStyle.Bold, GraphicsUnit.Point);
            _qsLabelFont = new Font("Segoe UI", qsSize, FontStyle.Regular, GraphicsUnit.Point);
        }

        private void DisposeFonts()
        {
            if (_badgeFont != null) { _badgeFont.Dispose(); _badgeFont = null; }
            if (_qsFont != null) { _qsFont.Dispose(); _qsFont = null; }
            if (_qsLabelFont != null) { _qsLabelFont.Dispose(); _qsLabelFont = null; }
        }

        private static GraphicsPath CreateRoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            if (d <= 0)
            {
                path.AddRectangle(r);
                return path;
            }
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) DisposeFonts();
            base.Dispose(disposing);
        }
    }
}

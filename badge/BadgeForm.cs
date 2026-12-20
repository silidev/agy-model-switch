using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace AgyModelBadge
{
    public class BadgeForm : Form
    {
        private const int WS_EX_TRANSPARENT = 0x00000020;
        private const int WS_EX_TOOLWINDOW = 0x00000080;
        private const int WS_EX_TOPMOST = 0x00000008;
        private const int WS_EX_NOACTIVATE = 0x08000000;

        private static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        private const uint SWP_NOSIZE = 0x0001;
        private const uint SWP_NOMOVE = 0x0002;
        private const uint SWP_NOACTIVATE = 0x0010;
        private const uint SWP_SHOWWINDOW = 0x0040;
        private const uint GW_HWNDPREV = 3;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(
            IntPtr hWnd, IntPtr hWndInsertAfter, int X, int Y, int cx, int cy, uint uFlags);

        [DllImport("user32.dll")]
        private static extern IntPtr GetWindow(IntPtr hWnd, uint uCmd);

        [DllImport("user32.dll")]
        private static extern bool IsWindowVisible(IntPtr hWnd);

        private string _text = "";
        private Color _bgColor = Color.FromArgb(51, 65, 85);
        private Color _fgColor = Color.White;
        private Color _borderColor = Color.FromArgb(148, 163, 184);
        private Font _font;
        private float _fontSize = 10.5f;
        private Rectangle _lastBounds = Rectangle.Empty;

        public BadgeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            DoubleBuffered = true;
            StartPosition = FormStartPosition.Manual;
            _font = new Font("Segoe UI", _fontSize, FontStyle.Bold, GraphicsUnit.Point);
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
                cp.ExStyle |= WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_TOPMOST;
                return cp;
            }
        }

        public Size MeasureBadge(string text, float fontSize)
        {
            EnsureFont(fontSize);
            Size textSize = TextRenderer.MeasureText(
                text ?? "",
                _font,
                new Size(int.MaxValue, int.MaxValue),
                TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            return new Size(textSize.Width + 24, textSize.Height + 10);
        }

        public bool UpdateView(string text, BadgeStyle style, Rectangle bounds, double opacity, float fontSize, IntPtr targetHwnd)
        {
            EnsureFont(fontSize);
            bool visualChanged =
                _text != text ||
                _bgColor != style.BgColor ||
                _fgColor != style.FgColor ||
                _borderColor != style.BorderColor;

            bool boundsChanged = _lastBounds != bounds;

            _text = text;
            _bgColor = style.BgColor;
            _fgColor = style.FgColor;
            _borderColor = style.BorderColor;
            Opacity = opacity;

            bool zOrderRestored = false;
            if (!Visible)
            {
                if (boundsChanged)
                {
                    _lastBounds = bounds;
                    UpdateRoundedRegion(bounds.Size);
                }
                Show();
                SetWindowPos(Handle, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }
            else if (boundsChanged)
            {
                _lastBounds = bounds;
                UpdateRoundedRegion(bounds.Size);
                SetWindowPos(Handle, HWND_TOPMOST, bounds.X, bounds.Y, bounds.Width, bounds.Height, SWP_NOACTIVATE | SWP_SHOWWINDOW);
            }
            else if (!IsWindowVisible(Handle) || (targetHwnd != IntPtr.Zero && !IsAboveWindow(Handle, targetHwnd)))
            {
                SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOMOVE | SWP_NOSIZE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
                zOrderRestored = true;
            }

            if (visualChanged || boundsChanged)
            {
                Invalidate();
            }
            return zOrderRestored;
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

        public void HideBadge()
        {
            if (Visible) Hide();
        }

        private void EnsureFont(float fontSize)
        {
            if (Math.Abs(_fontSize - fontSize) < 0.05f && _font != null) return;
            _fontSize = fontSize;
            if (_font != null) _font.Dispose();
            _font = new Font("Segoe UI", _fontSize, FontStyle.Bold, GraphicsUnit.Point);
        }

        private void UpdateRoundedRegion(Size size)
        {
            using (GraphicsPath path = CreateRoundRect(new Rectangle(0, 0, size.Width, size.Height), 12))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle rect = new Rectangle(0, 0, Width - 1, Height - 1);
            using (GraphicsPath path = CreateRoundRect(rect, 11))
            using (SolidBrush bgBrush = new SolidBrush(_bgColor))
            using (Pen borderPen = new Pen(_borderColor, 1.5f))
            {
                e.Graphics.FillPath(bgBrush, path);
                e.Graphics.DrawPath(borderPen, path);
            }

            TextRenderer.DrawText(
                e.Graphics,
                _text,
                _font,
                new Rectangle(0, 0, Width, Height),
                _fgColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }

        private static GraphicsPath CreateRoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            if (d > r.Width) d = r.Width;
            if (d > r.Height) d = r.Height;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _font != null)
            {
                _font.Dispose();
                _font = null;
            }
            base.Dispose(disposing);
        }
    }
}

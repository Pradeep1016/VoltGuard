using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace VoltGuard
{
    public class RoundedCard : Panel
    {
        public Color FillColor { get; set; }
        public Color BorderColor { get; set; }
        public float CornerRadius { get; set; }
        public float BorderWidth { get; set; }

        public RoundedCard()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FillColor = Theme.BgCard;
            BorderColor = Theme.BorderSubtle;
            CornerRadius = 12f;
            BorderWidth = 1f;
            BackColor = Theme.BgWindow;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgWindow);

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundedRect(rect, CornerRadius))
            using (SolidBrush brush = new SolidBrush(FillColor))
            {
                g.FillPath(brush, path);
                if (BorderWidth > 0)
                {
                    using (Pen pen = new Pen(BorderColor, BorderWidth))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }
        }
    }

    public class ModernButton : Control
    {
        private bool _hover = false;
        private bool _down = false;

        public Color ButtonColor { get; set; }
        public Color HoverColor { get; set; }
        public Color BorderColor { get; set; }
        public bool IsPrimary { get; set; }
        public float CornerRadius { get; set; }

        public ModernButton()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand;
            Font = Theme.FontSemiBold(9.2f);
            ForeColor = Theme.TextPrimary;
            ButtonColor = Theme.BgCardHover;
            HoverColor = Color.FromArgb(40, 54, 72);
            BorderColor = Theme.BorderBright;
            CornerRadius = 8f;
            Size = new Size(130, 34);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgCard);

            Color fill = IsPrimary ? Theme.AccentEmerald : ButtonColor;
            if (!Enabled) fill = Color.FromArgb(40, 48, 58);
            else if (_down) fill = ControlPaint.Dark(fill, 0.08f);
            else if (_hover) fill = IsPrimary ? Theme.AccentEmeraldSoft : HoverColor;

            Color textCol = IsPrimary ? Color.FromArgb(8, 22, 16) : ForeColor;
            if (!Enabled) textCol = Theme.TextMuted;

            RectangleF rect = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundedRect(rect, CornerRadius))
            using (SolidBrush br = new SolidBrush(fill))
            {
                g.FillPath(br, path);
                if (!IsPrimary)
                {
                    using (Pen pen = new Pen(_hover ? Theme.AccentEmerald : BorderColor, 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            TextRenderer.DrawText(g, Text, Font, ClientRectangle, textCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    public class ModernToggle : Control
    {
        private bool _checked = false;
        private bool _hover = false;

        public event EventHandler CheckedChanged;

        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked != value)
                {
                    _checked = value;
                    Invalidate();
                    if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
                }
            }
        }

        public ModernToggle()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Cursor = Cursors.Hand;
            Size = new Size(44, 24);
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnClick(EventArgs e)
        {
            if (Enabled) Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgCard);

            RectangleF track = new RectangleF(1f, 2f, Width - 2f, Height - 4f);
            float radius = track.Height / 2f;
            Color trackColor = _checked
                ? (_hover ? Theme.AccentEmeraldSoft : Theme.AccentEmerald)
                : (_hover ? Color.FromArgb(62, 76, 94) : Color.FromArgb(46, 58, 74));

            using (GraphicsPath path = Theme.RoundedRect(track, radius))
            using (SolidBrush br = new SolidBrush(trackColor))
            {
                g.FillPath(br, path);
            }

            float knobSize = track.Height - 6f;
            float knobX = _checked ? (track.Right - knobSize - 3f) : (track.Left + 3f);
            RectangleF knob = new RectangleF(knobX, track.Top + 3f, knobSize, knobSize);
            using (SolidBrush kb = new SolidBrush(Color.White))
            {
                g.FillEllipse(kb, knob);
            }
        }
    }

    public class NavTabButton : Control
    {
        private bool _hover = false;
        private bool _selected = false;

        public string Glyph { get; set; }
        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        public NavTabButton()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            Font = Theme.FontSemiBold(9.8f);
            Size = new Size(176, 42);
            Glyph = "•";
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgSidebar);

            RectangleF rect = new RectangleF(6f, 2f, Width - 12f, Height - 4f);
            if (_selected || _hover)
            {
                Color bg = _selected ? Color.FromArgb(26, 42, 48) : Color.FromArgb(24, 32, 42);
                using (GraphicsPath path = Theme.RoundedRect(rect, 8f))
                using (SolidBrush br = new SolidBrush(bg))
                {
                    g.FillPath(br, path);
                }
            }

            if (_selected)
            {
                RectangleF bar = new RectangleF(6f, 11f, 3.5f, Height - 22f);
                using (GraphicsPath bp = Theme.RoundedRect(bar, 2f))
                using (SolidBrush br = new SolidBrush(Theme.AccentEmerald))
                {
                    g.FillPath(br, bp);
                }
            }

            Color fg = _selected ? Theme.TextPrimary : (_hover ? Color.FromArgb(215, 224, 234) : Theme.TextSecondary);
            Color iconCol = _selected ? Theme.AccentEmeraldSoft : Theme.TextMuted;

            Rectangle iconRect = new Rectangle(18, 0, 26, Height);
            TextRenderer.DrawText(g, Glyph, Theme.FontBold(11f), iconRect, iconCol,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            Rectangle textRect = new Rectangle(46, 0, Width - 56, Height);
            TextRenderer.DrawText(g, Text, Font, textRect, fg,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        }
    }

    public class ProfileCard : Control
    {
        private bool _hover = false;
        private bool _selected = false;

        public PowerProfile Profile { get; set; }
        public string Title { get; set; }
        public string Subtitle { get; set; }
        public string Specs { get; set; }
        public Color AccentColor { get; set; }

        public bool Selected
        {
            get { return _selected; }
            set { _selected = value; Invalidate(); }
        }

        public ProfileCard()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            Cursor = Cursors.Hand;
            Size = new Size(210, 118);
            AccentColor = Theme.AccentEmerald;
            Title = "";
            Subtitle = "";
            Specs = "";
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgWindow);

            RectangleF rect = new RectangleF(1f, 1f, Width - 2.5f, Height - 2.5f);
            Color fill = _selected
                ? Color.FromArgb(24, 36, 44)
                : (_hover ? Theme.BgCardHover : Theme.BgCard);
            Color border = _selected ? AccentColor : (_hover ? Theme.BorderBright : Theme.BorderSubtle);

            using (GraphicsPath path = Theme.RoundedRect(rect, 12f))
            using (SolidBrush br = new SolidBrush(fill))
            {
                g.FillPath(br, path);
                if (_selected)
                {
                    using (SolidBrush tint = new SolidBrush(Color.FromArgb(22, AccentColor)))
                    {
                        g.FillPath(tint, path);
                    }
                }
                using (Pen pen = new Pen(border, _selected ? 1.8f : 1f))
                {
                    g.DrawPath(pen, path);
                }
            }

            // Status dot + ACTIVE badge
            using (SolidBrush dot = new SolidBrush(_selected ? AccentColor : Color.FromArgb(80, AccentColor)))
            {
                g.FillEllipse(dot, 15, 19, 9, 9);
            }

            int titleRightPad = 14;
            if (_selected)
            {
                RectangleF badge = new RectangleF(Width - 62, 13, 49, 19);
                using (GraphicsPath bp = Theme.RoundedRect(badge, 9f))
                using (SolidBrush bb = new SolidBrush(Color.FromArgb(44, AccentColor)))
                {
                    g.FillPath(bb, bp);
                }
                TextRenderer.DrawText(g, "ACTIVE", Theme.FontBold(6.8f), Rectangle.Round(badge),
                    AccentColor, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                titleRightPad = 68;
            }

            TextRenderer.DrawText(g, Title, Theme.FontBold(10.6f),
                new Rectangle(30, 11, Width - 30 - titleRightPad, 24), Theme.TextPrimary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            TextRenderer.DrawText(g, Subtitle, Theme.FontRegular(8.4f),
                new Rectangle(15, 40, Width - 28, 46), Theme.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);

            TextRenderer.DrawText(g, Specs, Theme.FontSemiBold(7.7f),
                new Rectangle(15, Height - 28, Width - 28, 20),
                _selected ? AccentColor : Theme.TextMuted,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    public class BatteryGauge : Control
    {
        public int Percent { get; set; }
        public bool IsCharging { get; set; }
        public bool OnAcPower { get; set; }
        public bool HasBattery { get; set; }
        public string CenterSubtext { get; set; }
        public Color RingColor { get; set; }

        public BatteryGauge()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size(190, 190);
            HasBattery = true;
            Percent = 0;
            CenterSubtext = "Reading...";
            RingColor = Theme.AccentEmerald;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgCard);

            int pad = 16;
            int dia = Math.Min(Width, Height) - (pad * 2);
            RectangleF arcRect = new RectangleF((Width - dia) / 2f, (Height - dia) / 2f, dia, dia);

            // Track ring
            using (Pen trackPen = new Pen(Color.FromArgb(36, 48, 62), 14f))
            {
                trackPen.StartCap = LineCap.Round;
                trackPen.EndCap = LineCap.Round;
                g.DrawEllipse(trackPen, arcRect);
            }

            // Progress arc
            float pct = HasBattery ? Math.Max(0, Math.Min(100, Percent)) : 100f;
            float sweep = (pct / 100f) * 360f;
            if (sweep > 0.5f)
            {
                using (Pen glowPen = new Pen(Color.FromArgb(40, RingColor), 22f))
                {
                    glowPen.StartCap = LineCap.Round;
                    glowPen.EndCap = LineCap.Round;
                    g.DrawArc(glowPen, arcRect, -90f, sweep);
                }
                using (Pen valPen = new Pen(RingColor, 13f))
                {
                    valPen.StartCap = LineCap.Round;
                    valPen.EndCap = LineCap.Round;
                    g.DrawArc(valPen, arcRect, -90f, sweep);
                }
            }

            string mainTxt = HasBattery ? (Percent + "%") : "AC";
            TextRenderer.DrawText(g, mainTxt, Theme.FontBold(25f),
                new Rectangle(0, Height / 2 - 36, Width, 42),
                Theme.TextPrimary, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);

            TextRenderer.DrawText(g, CenterSubtext, Theme.FontSemiBold(8.2f),
                new Rectangle(24, Height / 2 + 8, Width - 48, 22),
                IsCharging ? Theme.AccentEmeraldSoft : Theme.TextSecondary,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

            if (IsCharging)
            {
                TextRenderer.DrawText(g, "⚡ CHARGING", Theme.FontBold(7.5f),
                    new Rectangle(0, Height / 2 + 34, Width, 18),
                    Theme.AccentCyan, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
            else if (OnAcPower)
            {
                TextRenderer.DrawText(g, "PLUGGED IN", Theme.FontBold(7.5f),
                    new Rectangle(0, Height / 2 + 34, Width, 18),
                    Theme.AccentCyan, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }
    }

    public class SparklineChart : Control
    {
        private List<double> _values = new List<double>();
        public Color LineColor { get; set; }
        public double BaselineWatts { get; set; }
        public string Caption { get; set; }

        public SparklineChart()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            LineColor = Theme.AccentEmerald;
            Caption = "Live Power Draw (Watts)";
            Size = new Size(340, 115);
        }

        public void SetData(IList<double> values, double baselineWatts)
        {
            _values = new List<double>(values);
            BaselineWatts = baselineWatts;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Parent != null ? Parent.BackColor : Theme.BgCard);

            float topPad = 24f;
            float bottomPad = 12f;
            float leftPad = 6f;
            float rightPad = 46f;
            float plotW = Width - leftPad - rightPad;
            float plotH = Height - topPad - bottomPad;
            if (plotW < 20 || plotH < 20) return;

            // Header caption
            double latest = _values.Count > 0 ? _values[_values.Count - 1] : 0.0;
            TextRenderer.DrawText(g, Caption, Theme.FontSemiBold(8.5f),
                new Rectangle(4, 2, Width - 100, 18), Theme.TextSecondary,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
            TextRenderer.DrawText(g, latest > 0.1 ? string.Format("{0:0.0} W", latest) : "-- W",
                Theme.FontBold(9f), new Rectangle(Width - 96, 2, 92, 18), LineColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter);

            double maxVal = 15.0;
            for (int i = 0; i < _values.Count; i++)
            {
                if (_values[i] > maxVal) maxVal = _values[i];
            }
            if (BaselineWatts > maxVal) maxVal = BaselineWatts;
            maxVal = Math.Ceiling(maxVal * 1.15 / 5.0) * 5.0;
            if (maxVal < 10.0) maxVal = 10.0;

            // Horizontal subtle grid lines
            using (Pen gridPen = new Pen(Color.FromArgb(35, 50, 66), 1f))
            {
                for (int i = 0; i <= 2; i++)
                {
                    float gy = topPad + (plotH * i / 2f);
                    g.DrawLine(gridPen, leftPad, gy, leftPad + plotW, gy);
                    double lbl = maxVal * (1.0 - (i / 2.0));
                    TextRenderer.DrawText(g, string.Format("{0:0}W", lbl), Theme.FontRegular(7f),
                        new Rectangle((int)(leftPad + plotW + 4), (int)(gy - 7), 40, 14),
                        Theme.TextMuted, TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                }
            }

            // Optional baseline dashed line
            if (BaselineWatts > 0.5 && BaselineWatts <= maxVal)
            {
                float by = topPad + plotH - (float)((BaselineWatts / maxVal) * plotH);
                using (Pen bp = new Pen(Color.FromArgb(140, Theme.AccentCyan), 1f))
                {
                    bp.DashStyle = DashStyle.Dash;
                    g.DrawLine(bp, leftPad, by, leftPad + plotW, by);
                }
            }

            if (_values.Count < 2)
            {
                TextRenderer.DrawText(g, "Collecting power readings...", Theme.FontRegular(8f),
                    new Rectangle((int)leftPad, (int)topPad, (int)plotW, (int)plotH),
                    Theme.TextMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            PointF[] pts = new PointF[_values.Count];
            for (int i = 0; i < _values.Count; i++)
            {
                float x = leftPad + (plotW * i / (_values.Count - 1));
                float y = topPad + plotH - (float)((Math.Min(_values[i], maxVal) / maxVal) * plotH);
                pts[i] = new PointF(x, y);
            }

            // Filled gradient area
            using (GraphicsPath area = new GraphicsPath())
            {
                area.AddLine(pts[0].X, topPad + plotH, pts[0].X, pts[0].Y);
                area.AddLines(pts);
                area.AddLine(pts[pts.Length - 1].X, pts[pts.Length - 1].Y, pts[pts.Length - 1].X, topPad + plotH);
                area.CloseFigure();

                using (LinearGradientBrush fill = new LinearGradientBrush(
                    new RectangleF(leftPad, topPad, plotW, plotH),
                    Color.FromArgb(75, LineColor),
                    Color.FromArgb(5, LineColor),
                    LinearGradientMode.Vertical))
                {
                    g.FillPath(fill, area);
                }
            }

            // Crisp line stroke
            using (Pen lp = new Pen(LineColor, 2f))
            {
                lp.LineJoin = LineJoin.Round;
                g.DrawLines(lp, pts);
            }
        }
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace VoltGuard
{
    public static class Theme
    {
        // Deep charcoal / midnight slate palette (Fluent Dark inspired)
        public static readonly Color BgWindow = Color.FromArgb(13, 18, 24);
        public static readonly Color BgSidebar = Color.FromArgb(17, 23, 31);
        public static readonly Color BgCard = Color.FromArgb(22, 30, 40);
        public static readonly Color BgCardHover = Color.FromArgb(28, 38, 50);
        public static readonly Color BgInput = Color.FromArgb(16, 22, 29);

        public static readonly Color BorderSubtle = Color.FromArgb(39, 52, 68);
        public static readonly Color BorderBright = Color.FromArgb(56, 75, 98);

        public static readonly Color TextPrimary = Color.FromArgb(239, 244, 248);
        public static readonly Color TextSecondary = Color.FromArgb(152, 168, 186);
        public static readonly Color TextMuted = Color.FromArgb(105, 121, 139);

        public static readonly Color AccentEmerald = Color.FromArgb(16, 185, 129);
        public static readonly Color AccentEmeraldSoft = Color.FromArgb(52, 211, 153);
        public static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);
        public static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
        public static readonly Color AccentRed = Color.FromArgb(239, 68, 68);
        public static readonly Color AccentIndigo = Color.FromArgb(129, 140, 248);

        public static Color GetProfileColor(PowerProfile p)
        {
            switch (p)
            {
                case PowerProfile.Eco: return AccentEmerald;
                case PowerProfile.Deep: return AccentAmber;
                case PowerProfile.Ultra: return AccentRed;
                default: return AccentCyan;
            }
        }

        public static Font FontRegular(float size)
        {
            return new Font("Segoe UI", size * 1.33f, FontStyle.Regular, GraphicsUnit.Pixel);
        }

        public static Font FontBold(float size)
        {
            return new Font("Segoe UI", size * 1.33f, FontStyle.Bold, GraphicsUnit.Pixel);
        }

        public static Font FontSemiBold(float size)
        {
            try
            {
                return new Font("Segoe UI Semibold", size * 1.33f, FontStyle.Regular, GraphicsUnit.Pixel);
            }
            catch
            {
                return new Font("Segoe UI", size * 1.33f, FontStyle.Bold, GraphicsUnit.Pixel);
            }
        }

        public static GraphicsPath RoundedRect(RectangleF rect, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2f;
            if (d > rect.Width) d = rect.Width;
            if (d > rect.Height) d = rect.Height;
            if (d <= 0.5f)
            {
                path.AddRectangle(rect);
                return path;
            }
            path.AddArc(rect.X, rect.Y, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static string FormatMinutes(int totalMinutes)
        {
            if (totalMinutes < 0) return "--";
            int hrs = totalMinutes / 60;
            int mins = totalMinutes % 60;
            if (hrs > 0) return string.Format("{0}h {1}m", hrs, mins);
            return string.Format("{0}m", mins);
        }
    }
}

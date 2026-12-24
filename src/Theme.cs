using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace PCBoost
{
    internal static class Theme
    {
        public static readonly Color TextPrimary = Color.FromArgb(240, 247, 255);
        public static readonly Color TextSecondary = Color.FromArgb(143, 168, 196);
        public static readonly Color TextMuted = Color.FromArgb(118, 143, 172);
        public static readonly Color Accent = Color.FromArgb(94, 234, 212);
        public static readonly Color Sky = Color.FromArgb(56, 189, 248);
        public static readonly Color Warning = Color.FromArgb(251, 191, 36);
        public static readonly Color Danger = Color.FromArgb(252, 165, 165);

        public static GraphicsPath RoundedRect(RectangleF rectangle, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            if (radius <= 0.01f)
            {
                path.AddRectangle(rectangle);
                return path;
            }
            float diameter = Math.Min(radius * 2f, Math.Min(rectangle.Width, rectangle.Height));
            path.AddArc(rectangle.X, rectangle.Y, diameter, diameter, 180f, 90f);
            path.AddArc(rectangle.Right - diameter, rectangle.Y, diameter, diameter, 270f, 90f);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0f, 90f);
            path.AddArc(rectangle.X, rectangle.Bottom - diameter, diameter, diameter, 90f, 90f);
            path.CloseFigure();
            return path;
        }

        public static void DrawBolt(Graphics graphics, float centerX, float centerY, float size, Color color)
        {
            float[,] normalized = new float[,]
            {
                { 0.64f, 0.02f },
                { 0.07f, 0.56f },
                { 0.41f, 0.56f },
                { 0.29f, 0.98f },
                { 0.93f, 0.40f },
                { 0.58f, 0.40f },
                { 0.73f, 0.02f }
            };
            PointF[] points = new PointF[normalized.GetLength(0)];
            for (int i = 0; i < points.Length; i++)
            {
                points[i] = new PointF(
                    centerX + (normalized[i, 0] - 0.5f) * size,
                    centerY + (normalized[i, 1] - 0.5f) * size);
            }
            using (SolidBrush brush = new SolidBrush(color))
            {
                graphics.FillPolygon(brush, points);
            }
        }

        public static string FormatBytes(long bytes)
        {
            if (bytes <= 0) return "0 B";
            if (bytes < 1024) return bytes.ToString(CultureInfo.InvariantCulture) + " B";
            string[] units = new string[] { "KB", "MB", "GB", "TB" };
            double value = bytes;
            int unit = -1;
            do
            {
                value /= 1024.0;
                unit++;
            }
            while (value >= 1024.0 && unit < units.Length - 1);
            return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + units[unit];
        }
    }
}

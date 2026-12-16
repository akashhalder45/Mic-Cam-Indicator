using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace WpfApp1
{
    public static class TrayIconRenderer
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Icon CreateIcon(
            IndicatorShape shape,
            IndicatorColor colorChoice,
            bool isActive,
            double breathFactor,
            double rgbHue)
        {
            const int size = 32;
            using var bitmap = new Bitmap(size, size);
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            if (!isActive)
            {
                // Greyed out, no glow
                var greyFill = Color.FromArgb(200, 110, 110, 110);
                var greyBorder = Color.FromArgb(220, 75, 75, 75);
                DrawShape(g, shape, new RectangleF(3, 3, 26, 26), greyFill, greyBorder, 1.5f);
            }
            else
            {
                Color baseColor = GetColor(colorChoice, rgbHue);

                // Breathing intensity: keep RGB brighter so it never looks dark
                double minIntensity = colorChoice == IndicatorColor.RGB ? 0.55 : 0.25;
                double intensity = minIntensity + (1.0 - minIntensity) * Math.Clamp(breathFactor, 0.0, 1.0);

                // Outer glow layers
                int glowAlpha1 = (int)(55 * intensity);
                int glowAlpha2 = (int)(110 * intensity);
                var glowColor1 = Color.FromArgb(glowAlpha1, baseColor);
                var glowColor2 = Color.FromArgb(glowAlpha2, baseColor);

                DrawShape(g, shape, new RectangleF(0.5f, 0.5f, 31, 31), glowColor1, null, 0);
                DrawShape(g, shape, new RectangleF(1.5f, 1.5f, 29, 29), glowColor2, null, 0);

                // Core shape with breathing brightness
                int r = (int)(baseColor.R * intensity);
                int gr = (int)(baseColor.G * intensity);
                int b = (int)(baseColor.B * intensity);
                var coreColor = Color.FromArgb(255, Math.Clamp(r, 0, 255), Math.Clamp(gr, 0, 255), Math.Clamp(b, 0, 255));
                var highlightBorder = Color.FromArgb((int)(200 * intensity), 255, 255, 255);

                DrawShape(g, shape, new RectangleF(3, 3, 26, 26), coreColor, highlightBorder, 1.0f);
            }

            IntPtr hIcon = bitmap.GetHicon();
            try
            {
                using var tempIcon = Icon.FromHandle(hIcon);
                return (Icon)tempIcon.Clone();
            }
            finally
            {
                DestroyIcon(hIcon);
            }
        }

        private static void DrawShape(
            Graphics g,
            IndicatorShape shape,
            RectangleF bounds,
            Color fillColor,
            Color? borderColor,
            float borderWidth)
        {
            using var brush = new SolidBrush(fillColor);
            using var pen = borderColor.HasValue ? new Pen(borderColor.Value, borderWidth) : null;

            switch (shape)
            {
                case IndicatorShape.Circle:
                    g.FillEllipse(brush, bounds);
                    if (pen != null)
                        g.DrawEllipse(pen, bounds);
                    break;

                case IndicatorShape.Square:
                    g.FillRectangle(brush, bounds);
                    if (pen != null)
                        g.DrawRectangle(pen, bounds.X, bounds.Y, bounds.Width, bounds.Height);
                    break;

                case IndicatorShape.Triangle:
                    var points = new[]
                    {
                        new PointF(bounds.X + bounds.Width / 2f, bounds.Y),
                        new PointF(bounds.Right, bounds.Bottom),
                        new PointF(bounds.X, bounds.Bottom)
                    };
                    g.FillPolygon(brush, points);
                    if (pen != null)
                        g.DrawPolygon(pen, points);
                    break;
            }
        }

        private static Color GetColor(IndicatorColor colorChoice, double rgbHue)
        {
            return colorChoice switch
            {
                IndicatorColor.Red => Color.FromArgb(255, 48, 48),
                IndicatorColor.Green => Color.FromArgb(40, 220, 80),
                IndicatorColor.Blue => Color.FromArgb(50, 140, 255),
                IndicatorColor.Yellow => Color.FromArgb(255, 215, 30),
                IndicatorColor.RGB => HsvToColor(rgbHue % 360.0, 0.80, 1.0),
                _ => Color.FromArgb(255, 48, 48)
            };
        }

        private static Color HsvToColor(double hue, double saturation, double value)
        {
            int hi = Convert.ToInt32(Math.Floor(hue / 60)) % 6;
            double f = hue / 60 - Math.Floor(hue / 60);

            value *= 255;
            int v = Convert.ToInt32(value);
            int p = Convert.ToInt32(value * (1 - saturation));
            int q = Convert.ToInt32(value * (1 - f * saturation));
            int t = Convert.ToInt32(value * (1 - (1 - f) * saturation));

            return hi switch
            {
                0 => Color.FromArgb(255, v, t, p),
                1 => Color.FromArgb(255, q, v, p),
                2 => Color.FromArgb(255, p, v, t),
                3 => Color.FromArgb(255, p, q, v),
                4 => Color.FromArgb(255, t, p, v),
                _ => Color.FromArgb(255, v, p, q)
            };
        }
    }
}


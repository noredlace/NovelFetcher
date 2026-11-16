using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.Versioning;

namespace WebScrape
{
    /// <summary>
    /// Draws a simple text cover (PNG): novel name, volume, chapter range and author.
    /// Uses System.Drawing, which only works on Windows.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static class CoverGenerator
    {
        private const int Width = 1200;
        private const int Height = 1800;

        public static byte[] CreatePng(string novelName, string author, int volume, int firstChapter, int lastChapter)
        {
            using var bitmap = new Bitmap(Width, Height);
            using var g = Graphics.FromImage(bitmap);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            // Background: a dark gradient whose hue comes from the novel name, so each series keeps its own colour.
            var hue = (Math.Abs(StableHash(novelName)) % 360) / 360.0;
            var top = FromHsl(hue, 0.45, 0.28);
            var bottom = FromHsl(hue, 0.50, 0.10);
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, Width, Height), top, bottom, LinearGradientMode.Vertical))
            {
                g.FillRectangle(bg, 0, 0, Width, Height);
            }

            using var accent = new Pen(Color.FromArgb(200, 255, 255, 255), 4);
            var margin = 110;
            g.DrawRectangle(new Pen(Color.FromArgb(70, 255, 255, 255), 3), 50, 50, Width - 100, Height - 100);

            var center = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            using var white = new SolidBrush(Color.White);
            using var soft = new SolidBrush(Color.FromArgb(215, 255, 255, 255));

            // Volume label near the top.
            using (var volFont = new Font("Segoe UI", 52, FontStyle.Bold, GraphicsUnit.Pixel))
            {
                g.DrawString($"VOLUME {volume}", volFont, soft, new RectangleF(margin, 170, Width - 2 * margin, 90), center);
            }
            g.DrawLine(accent, Width / 2 - 120, 290, Width / 2 + 120, 290);

            // Novel name: as large as fits in the title box, wrapped onto several lines.
            var titleBox = new RectangleF(margin, 360, Width - 2 * margin, 820);
            using (var titleFont = FitFont(g, novelName, "Georgia", FontStyle.Bold, titleBox, 150, 60))
            {
                g.DrawString(novelName, titleFont, white, titleBox, center);
            }

            g.DrawLine(accent, Width / 2 - 120, 1260, Width / 2 + 120, 1260);

            using (var chFont = new Font("Segoe UI", 64, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                g.DrawString($"Chapters {firstChapter} – {lastChapter}", chFont, white, new RectangleF(margin, 1300, Width - 2 * margin, 110), center);
            }

            using (var authorFont = new Font("Segoe UI", 56, FontStyle.Italic, GraphicsUnit.Pixel))
            {
                g.DrawString(author, authorFont, soft, new RectangleF(margin, 1560, Width - 2 * margin, 100), center);
            }

            using var ms = new MemoryStream();
            bitmap.Save(ms, ImageFormat.Png);
            return ms.ToArray();
        }

        /// <summary>Largest font size (stepping down) at which the text fits inside the box.</summary>
        private static Font FitFont(Graphics g, string text, string family, FontStyle style, RectangleF box, int maxSize, int minSize)
        {
            for (var size = maxSize; size > minSize; size -= 4)
            {
                var font = new Font(family, size, style, GraphicsUnit.Pixel);
                var measured = g.MeasureString(text, font, (int)box.Width);
                if (measured.Height <= box.Height && measured.Width <= box.Width) { return font; }
                font.Dispose();
            }
            return new Font(family, minSize, style, GraphicsUnit.Pixel);
        }

        /// <summary>Deterministic string hash (string.GetHashCode changes between runs).</summary>
        private static int StableHash(string s)
        {
            unchecked
            {
                var hash = 17;
                foreach (var c in s) { hash = hash * 31 + c; }
                return hash;
            }
        }

        private static Color FromHsl(double h, double s, double l)
        {
            double r, g, b;
            if (s == 0) { r = g = b = l; }
            else
            {
                var q = l < 0.5 ? l * (1 + s) : l + s - l * s;
                var p = 2 * l - q;
                r = HueToRgb(p, q, h + 1.0 / 3);
                g = HueToRgb(p, q, h);
                b = HueToRgb(p, q, h - 1.0 / 3);
            }
            return Color.FromArgb((int)(r * 255), (int)(g * 255), (int)(b * 255));
        }

        private static double HueToRgb(double p, double q, double t)
        {
            if (t < 0) t += 1;
            if (t > 1) t -= 1;
            if (t < 1.0 / 6) return p + (q - p) * 6 * t;
            if (t < 1.0 / 2) return q;
            if (t < 2.0 / 3) return p + (q - p) * (2.0 / 3 - t) * 6;
            return p;
        }
    }
}

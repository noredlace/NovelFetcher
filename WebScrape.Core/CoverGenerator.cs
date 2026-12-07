using System.Text;
using SkiaSharp;

namespace WebScrape
{
    /// <summary>
    /// Draws a simple text cover (PNG, 1200x1800): volume, novel name, chapter range and author on a dark gradient
    /// whose colour comes from the novel name, so each series keeps its own colour.
    /// SkiaSharp + embedded DejaVu fonts, so it works the same on Windows, Linux and Docker.
    /// </summary>
    public static class CoverGenerator
    {
        public const int Width = 1200;
        public const int Height = 1800;
        private const float Margin = 110;

        private static readonly Lazy<SKTypeface> Sans = new(() => LoadFont("DejaVuSans.ttf"));
        private static readonly Lazy<SKTypeface> SansBold = new(() => LoadFont("DejaVuSans-Bold.ttf"));
        private static readonly Lazy<SKTypeface> SansItalic = new(() => LoadFont("DejaVuSans-Oblique.ttf"));
        private static readonly Lazy<SKTypeface> SerifBold = new(() => LoadFont("DejaVuSerif-Bold.ttf"));

        public static byte[] CreatePng(string novelName, string author, int volume, int firstChapter, int lastChapter)
        {
            using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul));
            var canvas = surface.Canvas;

            // Background gradient; hue from the novel name.
            var hue = Math.Abs(StableHash(novelName)) % 360;
            using (var background = new SKPaint())
            {
                background.Shader = SKShader.CreateLinearGradient(
                    new SKPoint(0, 0), new SKPoint(0, Height),
                    new[] { SKColor.FromHsl(hue, 45, 28), SKColor.FromHsl(hue, 50, 10) },
                    null, SKShaderTileMode.Clamp);
                canvas.DrawRect(0, 0, Width, Height, background);
            }

            using var frame = new SKPaint { Color = new SKColor(255, 255, 255, 70), Style = SKPaintStyle.Stroke, StrokeWidth = 3, IsAntialias = true };
            canvas.DrawRect(50, 50, Width - 100, Height - 100, frame);

            using var accent = new SKPaint { Color = new SKColor(255, 255, 255, 200), StrokeWidth = 4, IsAntialias = true };
            using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
            using var soft = new SKPaint { Color = new SKColor(255, 255, 255, 215), IsAntialias = true };

            DrawCentered(canvas, $"VOLUME {volume}", SansBold.Value, 52, soft, 240);
            canvas.DrawLine(Width / 2f - 120, 290, Width / 2f + 120, 290, accent);

            // Novel name: as large as fits in the title box, wrapped onto several lines.
            DrawTitle(canvas, Printable(novelName, SerifBold.Value), SerifBold.Value, white, new SKRect(Margin, 360, Width - Margin, 1180));

            canvas.DrawLine(Width / 2f - 120, 1260, Width / 2f + 120, 1260, accent);
            DrawCentered(canvas, $"Chapters {firstChapter} – {lastChapter}", Sans.Value, 64, white, 1378);
            DrawCentered(canvas, Printable(author, SansItalic.Value), SansItalic.Value, 56, soft, 1630);

            using var image = surface.Snapshot();
            using var png = image.Encode(SKEncodedImageFormat.Png, 100);
            return png.ToArray();
        }

        /// <summary>One line, centred horizontally, shrunk if it's wider than the space between the margins.</summary>
        private static void DrawCentered(SKCanvas canvas, string text, SKTypeface typeface, float size, SKPaint paint, float baseline)
        {
            using var font = new SKFont(typeface, size);
            var maxWidth = Width - 2 * Margin;
            var width = font.MeasureText(text);
            if (width > maxWidth) { font.Size = size * maxWidth / width; }
            canvas.DrawText(text, Width / 2f, baseline, SKTextAlign.Center, font, paint);
        }

        /// <summary>Largest size (stepping down from 150 to 60) at which the wrapped title fits the box, drawn centred.</summary>
        private static void DrawTitle(SKCanvas canvas, string title, SKTypeface typeface, SKPaint paint, SKRect box)
        {
            using var font = new SKFont(typeface, 150);
            List<string> lines = new();
            for (var size = 150f; size >= 60; size -= 4)
            {
                font.Size = size;
                lines = WrapText(title, font, box.Width);
                if (lines.Count * LineHeight(font) <= box.Height && lines.All(l => font.MeasureText(l) <= box.Width)) { break; }
            }

            var lineHeight = LineHeight(font);
            var top = box.MidY - lines.Count * lineHeight / 2;
            for (var i = 0; i < lines.Count; i++)
            {
                // Baseline sits ~80% down each line box.
                canvas.DrawText(lines[i], box.MidX, top + i * lineHeight + lineHeight * 0.8f, SKTextAlign.Center, font, paint);
            }
        }

        private static float LineHeight(SKFont font) => font.Size * 1.2f;

        /// <summary>Greedy word wrap. A single word wider than the box stays on its own line (the size loop shrinks it).</summary>
        public static List<string> WrapText(string text, SKFont font, float maxWidth)
        {
            var lines = new List<string>();
            var current = "";
            foreach (var word in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                var candidate = current.Length == 0 ? word : current + " " + word;
                if (current.Length > 0 && font.MeasureText(candidate) > maxWidth)
                {
                    lines.Add(current);
                    current = word;
                }
                else
                {
                    current = candidate;
                }
            }
            if (current.Length > 0) { lines.Add(current); }
            return lines;
        }

        /// <summary>
        /// Drops characters the font can't draw (they'd show as boxes), e.g. Korean in "엄청난 (Tremendous)",
        /// then tidies what's left: "( Tremendous)" -> "Tremendous". Returns "" if nothing drawable is left
        /// (a blank line beats a row of boxes).
        /// </summary>
        public static string Printable(string text, SKTypeface typeface)
        {
            using var font = new SKFont(typeface);
            var kept = new StringBuilder();
            foreach (var rune in text.EnumerateRunes())
            {
                if (Rune.IsWhiteSpace(rune) || font.ContainsGlyph(rune.Value)) { kept.Append(rune.ToString()); }
            }
            var result = kept.ToString().Replace("()", "").Trim();
            if (result.StartsWith('(') && result.EndsWith(')')) { result = result[1..^1].Trim(); }
            result = string.Join(' ', result.Split(' ', StringSplitOptions.RemoveEmptyEntries));
            return result;
        }

        private static SKTypeface LoadFont(string fileName)
        {
            using var stream = typeof(CoverGenerator).Assembly.GetManifestResourceStream("Fonts." + fileName)
                ?? throw new InvalidOperationException($"Embedded font Fonts.{fileName} is missing.");
            return SKTypeface.FromStream(stream) ?? throw new InvalidOperationException($"Couldn't load font {fileName}.");
        }

        /// <summary>Deterministic string hash (string.GetHashCode changes between runs), so a novel's colour never changes.</summary>
        private static int StableHash(string s)
        {
            unchecked
            {
                var hash = 17;
                foreach (var c in s) { hash = hash * 31 + c; }
                return hash;
            }
        }
    }
}

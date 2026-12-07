using SkiaSharp;
using WebScrape;

namespace WebScrape.Tests;

/// <summary>
/// Cover drawing (SkiaSharp + embedded fonts). These also run in CI on Linux, which is the check that covers
/// work outside Windows (native library + fonts without any installed system fonts).
/// </summary>
public class CoverGeneratorTests
{
    private static SKBitmap Decode(byte[] png) =>
        SKBitmap.Decode(png) ?? throw new InvalidOperationException("Not a decodable image.");

    [Fact]
    public void CreatesA1200x1800Png()
    {
        var png = CoverGenerator.CreatePng("Magic Academy's Genius Blinker", "Eunmilhi", 1, 1, 100);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
        using var bitmap = Decode(png);
        Assert.Equal(CoverGenerator.Width, bitmap.Width);
        Assert.Equal(CoverGenerator.Height, bitmap.Height);
    }

    [Fact]
    public void SameNovel_SameColour_DifferentNovel_DifferentColour()
    {
        using var a1 = Decode(CoverGenerator.CreatePng("Absolute Regression", "Jang Young Hun", 1, 1, 100));
        using var a2 = Decode(CoverGenerator.CreatePng("Absolute Regression", "Jang Young Hun", 9, 801, 900));
        using var b = Decode(CoverGenerator.CreatePng("Magic Academy's Genius Blinker", "Eunmilhi", 1, 1, 100));
        // A background pixel inside the frame, away from any text.
        Assert.Equal(a1.GetPixel(80, 120), a2.GetPixel(80, 120));
        Assert.NotEqual(a1.GetPixel(80, 120), b.GetPixel(80, 120));
    }

    [Theory]
    [InlineData("Is It Bad That the Main Character’s a Roleplayer?", "해인설 (???)")]
    [InlineData("A Regressors Tale of Cultivation", "엄청난 (Tremendous)")]
    [InlineData("The Lone SF Transmigrator in the Otherworld Forum: An Extremely Long Title That Has To Wrap A Lot", "Unknown")]
    [InlineData("Infinite Mage", "김치우 (Kim ChiWoo)")]
    [InlineData("", "")]
    public void AwkwardTitlesAndAuthors_StillProduceACover(string title, string author)
    {
        using var bitmap = Decode(CoverGenerator.CreatePng(title, author, 12, 1101, 1200));
        Assert.Equal(CoverGenerator.Width, bitmap.Width);
    }

    [Theory]
    [InlineData("엄청난 (Tremendous)", "Tremendous")]
    [InlineData("김치우 (Kim ChiWoo)", "Kim ChiWoo")]
    [InlineData("Eunmilhi", "Eunmilhi")]
    [InlineData("Jang Young Hun", "Jang Young Hun")]
    [InlineData("Character’s – “quoted”", "Character’s – “quoted”")]
    [InlineData("김치우", "")] // nothing drawable: blank, not a row of boxes
    public void Printable_DropsCharactersTheFontCantDraw(string input, string expected)
    {
        using var typeface = SKTypeface.FromStream(
            typeof(CoverGenerator).Assembly.GetManifestResourceStream("Fonts.DejaVuSans.ttf")!);
        Assert.Equal(expected, CoverGenerator.Printable(input, typeface));
    }

    [Fact]
    public void WrapText_BreaksOnWordsWithinTheWidth()
    {
        using var typeface = SKTypeface.FromStream(
            typeof(CoverGenerator).Assembly.GetManifestResourceStream("Fonts.DejaVuSerif-Bold.ttf")!);
        using var font = new SKFont(typeface, 100);
        const string title = "The Lone SF Transmigrator in the Otherworld Forum";
        var lines = CoverGenerator.WrapText(title, font, 980);
        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(font.MeasureText(l) <= 980, $"'{l}' is too wide"));
        Assert.Equal(title, string.Join(" ", lines)); // no words lost or reordered
    }

    [Fact]
    public void AllEmbeddedFontsAreThere()
    {
        var names = typeof(CoverGenerator).Assembly.GetManifestResourceNames();
        foreach (var font in new[] { "DejaVuSans.ttf", "DejaVuSans-Bold.ttf", "DejaVuSans-Oblique.ttf", "DejaVuSerif-Bold.ttf" })
        {
            Assert.Contains("Fonts." + font, names);
        }
    }

    /// <summary>Set COVER_PREVIEW_DIR to write sample covers there for a visual check (skipped otherwise).</summary>
    [Fact]
    public void WritePreviews_WhenRequested()
    {
        var dir = Environment.GetEnvironmentVariable("COVER_PREVIEW_DIR");
        if (string.IsNullOrEmpty(dir)) { return; }
        File.WriteAllBytes(Path.Combine(dir, "long.png"),
            CoverGenerator.CreatePng("Is It Bad That the Main Character’s a Roleplayer?", "해인설 (???)", 3, 201, 300));
        File.WriteAllBytes(Path.Combine(dir, "korean-author.png"),
            CoverGenerator.CreatePng("A Regressors Tale of Cultivation", "엄청난 (Tremendous)", 10, 901, 1000));
    }
}

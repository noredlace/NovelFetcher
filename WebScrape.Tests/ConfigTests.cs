using WebScrape;

namespace WebScrape.Tests;

public class ChapterNumberTests
{
    [Theory]
    [InlineData("Chapter 1 Prologue", 1)]
    [InlineData("Chapter 501", 501)]
    [InlineData("Chapter 12. Some Name", 12)]
    [InlineData("chapter12", 12)]
    [InlineData("Chapter 786: Even No Matter How Busy", 786)]
    [InlineData("42 - The Title", 42)]
    [InlineData("Chapter 3\nThe Martial God's Fortuitous Encounter", 3)] // penguin-squad header: number line + h1
    public void ParsesTheChapterNumber(string title, int expected)
    {
        Assert.Equal(expected, NovelStore.ParseChapterNumber(title));
    }

    [Theory]
    [InlineData("Prologue")]
    [InlineData("Side Story: The Festival")]
    [InlineData("")]
    public void NoNumber_ReturnsNull(string title)
    {
        Assert.Null(NovelStore.ParseChapterNumber(title));
    }
}

public class VolumeTests
{
    [Theory]
    [InlineData(1, 0)]
    [InlineData(100, 0)]
    [InlineData(101, 1)]
    [InlineData(882, 8)]
    [InlineData(0, 0)] // a chapter 0 (e.g. a numbered prologue) goes in volume 1
    public void BucketOf(int chapter, int bucket)
    {
        Assert.Equal(bucket, EpubBuilder.BucketOf(chapter));
    }

    [Theory]
    [InlineData(0, 1, 100)]
    [InlineData(8, 801, 900)]
    public void RangeOf(int bucket, int first, int last)
    {
        Assert.Equal((first, last), EpubBuilder.RangeOf(bucket));
    }

    private static List<ChapterRecord> Saved(params int[] numbers) => numbers.Select(n => new ChapterRecord { Number = n }).ToList();

    [Fact]
    public void ChapterZero_IsBuiltIntoVolumeOne()
    {
        // Bug found 2026-12-07 on Asura Scans: chapter 0 was put in bucket 0 but filtered out by the 1 - 100 range,
        // so a prologue numbered 0 never made it into an EPUB (and a volume with only chapter 0 wasn't built at all).
        Assert.Equal(new[] { 0 }, EpubBuilder.ChaptersIn(Saved(0), 0).Select(c => c.Number));
        Assert.Equal(new[] { 0, 1, 2 }, EpubBuilder.ChaptersIn(Saved(2, 0, 1, 101), 0).Select(c => c.Number));
        Assert.Equal(new[] { 101 }, EpubBuilder.ChaptersIn(Saved(2, 0, 1, 101), 1).Select(c => c.Number));
    }

    [Fact]
    public void Fullness_DescribesThePartAndTheWhole()
    {
        var day = new DateTime(2026, 12, 7);
        Assert.Equal("Chapters 501–503 of 501–600 (3 of 100). Last updated 2026-12-07.",
            EpubBuilder.Fullness(Saved(501, 502, 503), 5, day));
        Assert.Equal("Chapters 1–100 (complete, 100 chapters). Last updated 2026-12-07.",
            EpubBuilder.Fullness(Saved(Enumerable.Range(1, 100).ToArray()), 0, day));
        Assert.Equal("Chapters 0–100 (complete, 101 chapters). Last updated 2026-12-07.",
            EpubBuilder.Fullness(Saved(Enumerable.Range(0, 101).ToArray()), 0, day));
        Assert.Equal("Chapters 0–0 of 1–100 (1 of 100). Last updated 2026-12-07.",
            EpubBuilder.Fullness(Saved(0), 0, day));
    }
}

public class SiteProfileTests
{
    [Fact]
    public void EveryStockSite_HasTheRequiredXPaths()
    {
        var sites = TestConfig.StockSites();
        Assert.NotEmpty(sites.Stock);
        foreach (var (site, profile) in sites.Stock)
        {
            Assert.False(string.IsNullOrWhiteSpace(profile.TitleXPath), $"{site} TitleXPath");
            Assert.False(string.IsNullOrWhiteSpace(profile.BodyXPath), $"{site} BodyXPath");
            Assert.False(string.IsNullOrWhiteSpace(profile.NextButtonXPath), $"{site} NextButtonXPath");
            Assert.True(SiteVersion.IsValid(profile.Version), $"{site} Version {profile.Version} isn't a yyyyMMdd date");
        }
    }

    [Fact]
    public void Profile_FillsEmptySettings()
    {
        var profile = TestConfig.StockSites().Effective("JadeScrolls");
        var novel = new Novel { NovelIdentifier = "t", Site = "JadeScrolls" };
        novel.ApplySiteProfile(profile);
        Assert.Equal(profile.TitleXPath, novel.TitleXPath);
        Assert.Equal(profile.BodyXPath, novel.BodyXPath);
        Assert.Equal(profile.NextButtonXPath, novel.NextButtonXPath);
        Assert.Equal(profile.LockedSelector, novel.LockedSelector);
    }

    [Fact]
    public void ValuesSetOnTheNovel_WinOverTheProfile()
    {
        var profile = TestConfig.StockSites().Effective("Fenrirealm");
        var novel = new Novel
        {
            NovelIdentifier = "t",
            Site = "Fenrirealm",
            TitleXPath = "//h1",
            ExcludedSelectors = new[] { ".mine" },
        };
        novel.ApplySiteProfile(profile);
        Assert.Equal("//h1", novel.TitleXPath);
        Assert.Equal(new[] { ".mine" }, novel.ExcludedSelectors);
        Assert.Equal(profile.BodyXPath, novel.BodyXPath);
    }

    [Theory]
    [InlineData(20261206, true, "2026-12-06")]
    [InlineData(20260230, false, "20260230")] // no 30 February
    [InlineData(1, false, "1")]
    [InlineData(261206, false, "261206")]     // yyMMdd isn't accepted
    public void SiteVersions_AreyyyyMMddDates(int version, bool valid, string formatted)
    {
        Assert.Equal(valid, SiteVersion.IsValid(version));
        Assert.Equal(formatted, SiteVersion.Format(version));
    }

    [Fact]
    public void SiteNames_AreCaseInsensitive()
    {
        Assert.True(TestConfig.StockSites().HasSite("fenrirealm"));
    }
}

public class NovelListTests
{
    private static readonly List<Novel> Novels = TestConfig.StockNovels();

    [Fact]
    public void NovelIdentifiers_AreUnique()
    {
        // The identifier is the folder under novels/; two novels sharing one would mix their chapters.
        var duplicates = Novels.Select(n => n.NovelIdentifier).Where(id => id != "")
            .GroupBy(id => id).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.Empty(duplicates);
    }

    [Fact]
    public void EveryRealNovel_HasXPathsAfterProfilesApply()
    {
        foreach (var novel in Novels.Where(n => n.NovelIdentifier != ""))
        {
            Assert.False(string.IsNullOrWhiteSpace(novel.TitleXPath), $"{novel.NovelIdentifier} TitleXPath");
            Assert.False(string.IsNullOrWhiteSpace(novel.BodyXPath), $"{novel.NovelIdentifier} BodyXPath");
            Assert.False(string.IsNullOrWhiteSpace(novel.NextButtonXPath), $"{novel.NovelIdentifier} NextButtonXPath");
        }
    }

    [Fact]
    public void EnabledNovels_HaveAUrlAndALoop()
    {
        foreach (var novel in Novels.Where(n => n.IsEnabled))
        {
            Assert.StartsWith("https://", novel.URL);
            Assert.True(novel.Loop > 0, $"{novel.NovelIdentifier} Loop");
        }
    }
}

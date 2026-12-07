using System.Runtime.Versioning;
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

[SupportedOSPlatform("windows")]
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
}

public class SiteProfileTests
{
    [Fact]
    public void EverySite_HasAProfileWithTheRequiredXPaths()
    {
        foreach (var site in Enum.GetValues<Site>().Where(s => s != Site.None))
        {
            Assert.True(SiteProfiles.All.TryGetValue(site, out var profile), $"No profile for {site}");
            Assert.False(string.IsNullOrWhiteSpace(profile!.TitleXPath), $"{site} TitleXPath");
            Assert.False(string.IsNullOrWhiteSpace(profile.BodyXPath), $"{site} BodyXPath");
            Assert.False(string.IsNullOrWhiteSpace(profile.NextButtonXPath), $"{site} NextButtonXPath");
        }
    }

    [Fact]
    public void Profile_FillsEmptySettings()
    {
        var novel = new Novel { NovelIdentifier = "t", Site = Site.JadeScrolls };
        novel.ApplySiteProfile();
        var profile = SiteProfiles.All[Site.JadeScrolls];
        Assert.Equal(profile.TitleXPath, novel.TitleXPath);
        Assert.Equal(profile.BodyXPath, novel.BodyXPath);
        Assert.Equal(profile.NextButtonXPath, novel.NextButtonXPath);
        Assert.Equal(profile.LockedSelector, novel.LockedSelector);
    }

    [Fact]
    public void ValuesSetOnTheNovel_WinOverTheProfile()
    {
        var novel = new Novel
        {
            NovelIdentifier = "t",
            Site = Site.Fenrirealm,
            TitleXPath = "//h1",
            ExcludedSelectors = new[] { ".mine" },
        };
        novel.ApplySiteProfile();
        Assert.Equal("//h1", novel.TitleXPath);
        Assert.Equal(new[] { ".mine" }, novel.ExcludedSelectors);
        Assert.Equal(SiteProfiles.All[Site.Fenrirealm].BodyXPath, novel.BodyXPath);
    }

    [Fact]
    public void SiteNone_ChangesNothing()
    {
        var novel = new Novel { NovelIdentifier = "t" };
        novel.ApplySiteProfile();
        Assert.Equal("", novel.TitleXPath);
        Assert.Empty(novel.ExcludedSelectors);
    }
}

public class NovelCollectionTests
{
    private static readonly List<Novel> Novels = new NovelCollection().Novels;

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

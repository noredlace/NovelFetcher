using System.Text.RegularExpressions;
using WebScrape;

namespace WebScrape.Tests;

/// <summary>
/// Loading placeholders and near-empty chapters (spike S1, ADR 0005): fenrirealm first fills the chapter area with a
/// "Verifying access…" spinner, which ChapterWait accepted as the chapter and saved as a 21-char stub.
/// </summary>
public class NotReadyTests
{
    /// <summary>What fenrirealm's chapter area contained while loading (captured by spike S1, trimmed).</summary>
    private const string FenrirealmLoadingBody =
        "<div class=\"flex min-h-32 items-center justify-center py-8 text-sm text-muted-foreground\">" +
        "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"24\" height=\"24\" viewBox=\"0 0 24 24\" " +
        "class=\"lucide-icon lucide lucide-loader-circle mr-2 h-4 w-4 animate-spin\">" +
        "<path d=\"M21 12a9 9 0 1 1-6.219-8.56\"></path></svg> Verifying access…</div>";

    [Fact]
    public void Fenrirealm_HasANotReadySelector_ThatMatchesTheCapturedSpinner()
    {
        var selector = TestConfig.StockSites().Stock["Fenrirealm"].NotReadySelector;
        Assert.False(string.IsNullOrWhiteSpace(selector));

        // The selector is a single class (".name"); check an element in the captured markup has that class.
        var match = Regex.Match(selector, @"^\.([\w-]+)$");
        Assert.True(match.Success, $"Expected a single-class selector, got '{selector}'. Update this test if that changed.");
        var classes = Regex.Matches(FenrirealmLoadingBody, "class=\"([^\"]*)\"")
            .SelectMany(m => m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains(match.Groups[1].Value, classes);
    }

    [Fact]
    public void Profile_FillsNotReadySelector_AndTheNovelCanOverrideIt()
    {
        var profile = TestConfig.StockSites().Effective("Fenrirealm");
        var fromProfile = new Novel { NovelIdentifier = "t", Site = "Fenrirealm" };
        fromProfile.ApplySiteProfile(profile);
        Assert.Equal(profile.NotReadySelector, fromProfile.NotReadySelector);

        var overridden = new Novel { NovelIdentifier = "t", Site = "Fenrirealm", NotReadySelector = ".my-spinner" };
        overridden.ApplySiteProfile(profile);
        Assert.Equal(".my-spinner", overridden.NotReadySelector);
    }

    [Fact]
    public void JadeScrolls_HasNoNotReadySelector()
    {
        // Nothing seen there yet; an empty selector means the check is skipped.
        Assert.Equal("", TestConfig.StockSites().Stock["JadeScrolls"].NotReadySelector);
    }

    [Fact]
    public void SnapshotScript_ChecksTheNotReadySelector()
    {
        // The selector is passed as arguments[2] and checked inside the body element only.
        Assert.Contains("arguments[2]", ChapterWait.SnapshotScript);
        Assert.Contains("body.querySelector(arguments[2])", ChapterWait.SnapshotScript);
    }

    [Theory]
    [InlineData(21, true)]     // the stub spike S1 saved
    [InlineData(499, true)]
    [InlineData(500, false)]
    [InlineData(8901, false)]  // a normal chapter
    public void NearEmptyChapters_StopTheRun(int visibleChars, bool tooShort)
    {
        Assert.Equal(tooShort, new Novel().IsTooShort(visibleChars));
    }

    [Fact]
    public void MinChapterTextLengthZero_TurnsTheCheckOff()
    {
        Assert.False(new Novel { MinChapterTextLength = 0 }.IsTooShort(0));
    }

    [Fact]
    public void EveryConfiguredNovel_StillUsesTheDefaultMinimum()
    {
        // Nobody has opted out yet; if one does, it should be a deliberate per-novel change.
        Assert.All(TestConfig.StockNovels(), n => Assert.Equal(500, n.MinChapterTextLength));
    }
}

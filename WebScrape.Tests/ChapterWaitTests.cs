using WebScrape;

namespace WebScrape.Tests;

public class ChapterWaitTests
{
    private static readonly PageSnapshot Chapter1 = new("Chapter 1 Prologue", 9000, 111);
    private static readonly PageSnapshot Chapter2 = new("Chapter 2 Flash (1)", 14000, 222);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(250);

    /// <summary>Runs WaitForChapter against a scripted page and a fake clock (no real sleeping).</summary>
    private static (WaitResult Result, int Reads, TimeSpan Waited) Run(PageSnapshot? previous, params PageSnapshot?[] pages)
    {
        var reads = 0;
        var clock = TimeSpan.Zero;
        // After the scripted reads run out, the page keeps showing the last one.
        PageSnapshot? Read() => pages[Math.Min(reads++, pages.Length - 1)];
        var result = ChapterWait.WaitForChapter(Read, previous, Timeout, Poll, d => clock += d, () => clock);
        return (result, reads, clock);
    }

    /// <summary>Like Run, plus a locked check that turns true from the `lockedFromRead`-th read on (1-based; 0 = never).</summary>
    private static (WaitResult Result, TimeSpan Waited) RunWithLock(PageSnapshot? previous, int lockedFromRead, params PageSnapshot?[] pages)
    {
        var reads = 0;
        var clock = TimeSpan.Zero;
        PageSnapshot? Read() => pages[Math.Min(reads++, pages.Length - 1)];
        var result = ChapterWait.WaitForChapter(Read, previous, Timeout, Poll, d => clock += d, () => clock,
            isLocked: () => lockedFromRead > 0 && reads >= lockedFromRead);
        return (result, clock);
    }

    [Fact]
    public void ALockedPageWithNoChapterText_StopsTheWaitAtOnce_InsteadOfTimingOut()
    {
        // Asura: after Next, the old chapter goes away and an unlock screen (no title, no paragraphs) appears.
        var (result, waited) = RunWithLock(Chapter1, lockedFromRead: 3, Chapter1, null, null);
        Assert.Equal(WaitOutcome.Locked, result.Outcome);
        Assert.Null(result.Snapshot);
        Assert.True(waited < TimeSpan.FromSeconds(1), $"waited {waited}");
    }

    [Fact]
    public void ALockedTeaser_IsLocked_WithItsTitle()
    {
        // Jadescrolls: a locked chapter shows its title and a short teaser.
        var teaser = new PageSnapshot("Chapter 503 Trial", 100, 9);
        var (result, _) = RunWithLock(Chapter1, lockedFromRead: 1, teaser, teaser);
        Assert.Equal(WaitOutcome.Locked, result.Outcome);
        Assert.Equal(teaser, result.Snapshot);
    }

    [Fact]
    public void ALockedMarker_DoesntCountWhileTheOldChapterIsStillShown()
    {
        // Right after Next the page we left is still there; a match then isn't about the next chapter yet.
        var (result, _) = RunWithLock(Chapter1, lockedFromRead: 1, Chapter1, Chapter1, Chapter2, Chapter2);
        Assert.Equal(WaitOutcome.Locked, result.Outcome);
        Assert.Equal(Chapter2, result.Snapshot); // only once the new page showed
    }

    [Fact]
    public void WithoutALockedCheck_ANeverLoadingPage_IsStillMissing()
    {
        var (result, waited) = RunWithLock(Chapter1, lockedFromRead: 0, new PageSnapshot?[] { null });
        Assert.Equal(WaitOutcome.Missing, result.Outcome);
        Assert.True(waited >= Timeout);
    }

    [Theory]
    [InlineData("Chapter 121 - The Price", 120, "chapter 121 'Chapter 121 - The Price' is locked (u).")]
    [InlineData(null, 120, "chapter 121 is locked (u).")]
    [InlineData(null, null, "the next chapter is locked (u).")]
    public void TheLockedMessage_NamesTheChapter(string? title, int? previous, string start) =>
        Assert.StartsWith(start, Novel.LockedMessage(title == null ? null : new PageSnapshot(title, 10, 1), previous, "u"));

    [Fact]
    public void TheBrowserFailedMessage_KeepsTheFirstLineAndSaysWhereTheNextRunResumes()
    {
        var ex = new OpenQA.Selenium.WebDriverException("request timed out after 60 seconds.\n ---> inner stack");
        var msg = Novel.BrowserFailedMessage(ex, new NovelState { LastChapterNumber = 412, LastChapterUrl = "u" });
        Assert.Equal("the browser stopped responding (request timed out after 60 seconds.); the next run resumes after chapter 412.", msg);
        Assert.Contains("starts from the beginning", Novel.BrowserFailedMessage(ex, new NovelState()));
    }

    [Fact]
    public void FirstPage_ReadyOnceTheSameSnapshotIsSeenTwice()
    {
        var (result, reads, _) = Run(null, null, null, Chapter1, Chapter1);
        Assert.Equal(WaitOutcome.Ready, result.Outcome);
        Assert.Equal(Chapter1, result.Snapshot);
        Assert.Equal(4, reads);
    }

    [Fact]
    public void AfterNext_WaitsWhileTheOldChapterIsStillShown()
    {
        // Fenrirealm/jadescrolls swap content in place: right after the click the old chapter is still there.
        var (result, reads, waited) = Run(Chapter1, Chapter1, Chapter1, Chapter1, Chapter2, Chapter2);
        Assert.Equal(WaitOutcome.Ready, result.Outcome);
        Assert.Equal(Chapter2, result.Snapshot);
        Assert.Equal(5, reads);
        Assert.Equal(Poll * 4, waited); // ~1s, not a fixed 5s
    }

    [Fact]
    public void HalfSwappedPage_IsNotReadUntilItSettles()
    {
        var titleOnly = Chapter2 with { BodyLength = Chapter1.BodyLength, BodyHash = Chapter1.BodyHash };
        var growing = Chapter2 with { BodyLength = 7000, BodyHash = 5 };
        var (result, _, _) = Run(Chapter1, titleOnly, growing, Chapter2, Chapter2);
        Assert.Equal(WaitOutcome.Ready, result.Outcome);
        Assert.Equal(Chapter2, result.Snapshot);
    }

    [Fact]
    public void NextDidNothing_ReportsUnchangedAfterTheTimeout()
    {
        var (result, _, waited) = Run(Chapter1, Chapter1);
        Assert.Equal(WaitOutcome.Unchanged, result.Outcome);
        Assert.Equal(Chapter1, result.Snapshot);
        Assert.True(waited >= Timeout);
    }

    [Fact]
    public void NextStartedLoadingButNeverFinished_IsMissing_NotUnchanged()
    {
        // Fenrirealm 2026-12-11: after Next the page left chapter 892 and stayed on the loading spinner (the snapshot reads
        // null while it shows). That used to end as Unchanged, i.e. "Up to date", hiding a chapter that didn't load.
        var (result, _, waited) = Run(Chapter1, Chapter1, Chapter1, null);
        Assert.Equal(WaitOutcome.Missing, result.Outcome);
        Assert.Null(result.Snapshot);
        Assert.True(waited >= Timeout);
    }

    [Fact]
    public void TheNotLoadedMessage_SaysWhenTheLoadingPlaceholderIsStillShowing()
    {
        var stuck = Novel.NotLoadedMessage("https://fenrirealm.com/series/absolute-regression/893", stillLoading: true, ".lucide-loader-circle");
        Assert.Contains("/893 was still loading after 30s", stuck);
        Assert.Contains("'.lucide-loader-circle'", stuck);
        Assert.Contains("next run tries again", stuck);

        Assert.Equal("couldn't find the chapter title/text on https://x/1 within 30s.", Novel.NotLoadedMessage("https://x/1", stillLoading: false, ""));
    }

    [Fact]
    public void ThePageReport_SaysWhichCheckFailed()
    {
        var report = PageReport.From(new Dictionary<string, object?>
        {
            ["readyState"] = "interactive", ["pageTitle"] = "Absolute Regression - Chapter 893 - Fenrir Realm",
            ["titleText"] = null, ["bodyTextLength"] = 0L, ["notReady"] = false, ["textStart"] = "Just a moment...",
        });

        Assert.Equal("page still loading (readyState 'interactive'); tab title 'Absolute Regression - Chapter 893 - Fenrir Realm'; "
            + "title XPath: no match; body XPath: 0 chars of text; page text starts 'Just a moment...'", report.Describe());
    }

    [Fact]
    public void ThePageReport_NamesTheTitleAndThePlaceholder_AndShortensLongText()
    {
        var report = PageReport.From(new Dictionary<string, object?>
        {
            ["readyState"] = "complete", ["pageTitle"] = "T", ["titleText"] = "Chapter 893\n·Drive", ["bodyTextLength"] = -1L,
            ["notReady"] = true, ["textStart"] = new string('x', 300),
        });

        var line = report.Describe();
        Assert.StartsWith("page loaded; tab title 'T'; title XPath: 'Chapter 893 ·Drive'; body XPath: no match; loading placeholder showing; ", line);
        Assert.EndsWith("...'", line);
        Assert.Equal("page loaded; tab title ''; title XPath: no match; body XPath: no match; no visible text",
            PageReport.From(new Dictionary<string, object?> { ["readyState"] = "complete" }).Describe());
        Assert.Equal("page still loading (readyState ''); tab title ''; title XPath: no match; body XPath: no match; no visible text",
            PageReport.From(null).Describe());
    }

    [Theory]
    [InlineData(WaitOutcome.Missing, "https://f/series/ar/893", "https://f/series/ar/892", true)]
    [InlineData(WaitOutcome.Missing, "https://f/series/ar/892/", "https://f/series/ar/892", false)] // didn't go anywhere
    [InlineData(WaitOutcome.Missing, "https://f/series/ar/1", null, false)]                          // first page, no Next clicked
    [InlineData(WaitOutcome.Unchanged, "https://f/series/ar/893", "https://f/series/ar/892", false)]
    [InlineData(WaitOutcome.Ready, "https://f/series/ar/893", "https://f/series/ar/892", false)]
    [InlineData(WaitOutcome.Locked, "https://f/auth/login", "https://f/series/ar/894", false)]
    public void AChapterThatDidntLoadAfterNext_IsOpenedDirectlyOnce(WaitOutcome outcome, string current, string? previous, bool reload) =>
        Assert.Equal(reload, Novel.ShouldReloadAfterNext(outcome, current, previous));

    [Fact]
    public void ABriefBlankWhileStillOnTheOldChapter_IsStillUnchanged()
    {
        var (result, _, _) = Run(Chapter1, Chapter1, null, Chapter1);
        Assert.Equal(WaitOutcome.Unchanged, result.Outcome);
        Assert.Equal(Chapter1, result.Snapshot);
    }

    [Fact]
    public void TitleOrBodyNeverAppears_ReportsMissing()
    {
        var (result, _, _) = Run(Chapter1, (PageSnapshot?)null);
        Assert.Equal(WaitOutcome.Missing, result.Outcome);
        Assert.Null(result.Snapshot);
    }

    [Fact]
    public void NewChapterSeenOnlyOnceAtTheTimeout_StillCountsAsReady()
    {
        // Keeps changing every poll (e.g. a live-updating element): take the latest rather than give up.
        var counter = 0;
        var clock = TimeSpan.Zero;
        var result = ChapterWait.WaitForChapter(
            () => Chapter2 with { BodyHash = counter++ }, Chapter1, Timeout, Poll, d => clock += d, () => clock);
        Assert.Equal(WaitOutcome.Ready, result.Outcome);
    }

    [Fact]
    public void SameTitleDifferentBody_IsNotANewChapter()
    {
        Assert.False(ChapterWait.IsDifferentChapter(Chapter1 with { BodyHash = 999 }, Chapter1));
    }

    [Fact]
    public void DifferentTitleSameBody_IsNotANewChapter()
    {
        Assert.False(ChapterWait.IsDifferentChapter(Chapter1 with { Title = "Chapter 2" }, Chapter1));
    }

    [Fact]
    public void EmptyTitle_ComparesBodyOnly()
    {
        var previous = new PageSnapshot("", 100, 1);
        Assert.True(ChapterWait.IsDifferentChapter(new PageSnapshot("", 120, 2), previous));
        Assert.False(ChapterWait.IsDifferentChapter(previous, previous));
    }

    [Fact]
    public void PolitenessDelay_IsBetween1point5And3Seconds()
    {
        var random = new Random(42);
        for (var i = 0; i < 1000; i++)
        {
            var delay = ChapterWait.PolitenessDelay(random);
            Assert.InRange(delay.TotalMilliseconds, 1500, 3000);
        }
    }
}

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

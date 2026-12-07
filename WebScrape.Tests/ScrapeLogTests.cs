using WebScrape;

namespace WebScrape.Tests;

/// <summary>
/// Run logging (phase 1b): Core reports through IScrapeLog instead of writing to the console, so the web UI can show
/// the same lines later. The console format must stay exactly what the scraper always printed.
/// </summary>
public class ScrapeLogTests
{
    [Theory]
    [InlineData(LogLevel.Info, "Saved 10 new chapter(s): 502 - 511.", "[GW] Saved 10 new chapter(s): 502 - 511.")]
    [InlineData(LogLevel.Warning, "no chapter number in title 'Side Story'; numbering it 12.", "[GW] WARNING: no chapter number in title 'Side Story'; numbering it 12.")]
    [InlineData(LogLevel.Stopped, "chapter 503 'Chapter 503' is locked (url). Nothing saved for it.", "[GW] STOPPED: chapter 503 'Chapter 503' is locked (url). Nothing saved for it.")]
    public void ConsoleFormat_IsUnchanged(LogLevel level, string message, string expected)
    {
        Assert.Equal(expected, new LogLine(DateTimeOffset.Now, "GW", level, message).ToString());
    }

    [Fact]
    public void LineWithoutANovel_HasNoBrackets()
    {
        Assert.Equal("WARNING: x", new LogLine(DateTimeOffset.Now, "", LogLevel.Warning, "x").ToString());
    }

    [Fact]
    public void Helpers_SetTheLevel()
    {
        var log = new CollectingScrapeLog();
        log.Info("A", "one");
        log.Warn("A", "two");
        log.Stop("B", "three");
        log.For("C")("four");

        Assert.Equal(new[] { LogLevel.Info, LogLevel.Warning, LogLevel.Stopped, LogLevel.Info }, log.Lines.Select(l => l.Level));
        Assert.Equal(new[] { "A", "A", "B", "C" }, log.Lines.Select(l => l.Novel));
    }

    [Fact]
    public void CollectingLog_IsSafeForNovelsRunningInParallel()
    {
        var log = new CollectingScrapeLog();
        Parallel.For(0, 8, n =>
        {
            for (var i = 0; i < 250; i++) { log.Info($"Novel{n}", $"line {i}"); }
        });
        Assert.Equal(2000, log.Lines.Count);
    }

    [Fact]
    public void EpubBuild_ReportsThroughTheLog()
    {
        var root = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            var novel = new Novel { NovelIdentifier = "LogTest", NovelName = "Log Test", Author = "Tester" };
            var store = new NovelStore(novel.NovelIdentifier, root);
            var state = new NovelState { NovelIdentifier = novel.NovelIdentifier };
            store.SaveChapter(state, 1, "Chapter 1", "https://example.invalid/1", "<p>" + new string('a', 600) + "</p>");
            store.SaveChapter(state, 2, "Chapter 2", "https://example.invalid/2", "<p>never closed"); // not valid XML

            var log = new CollectingScrapeLog();
            var built = EpubBuilder.BuildAllBuckets(novel, store, state, log);

            Assert.Single(built);
            Assert.Contains(log.Lines, l => l.Level == LogLevel.Warning && l.Novel == "LogTest" && l.Message.StartsWith("chapter 2 "));
            Assert.Contains(log.Lines, l => l.Level == LogLevel.Info && l.Message.StartsWith("Built Log Test (1 - 100).epub: 2 chapter(s)"));
        }
        finally
        {
            if (Directory.Exists(root)) { Directory.Delete(root, recursive: true); }
        }
    }
}

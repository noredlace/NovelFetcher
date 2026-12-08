using WebScrape;

namespace WebScrape.Tests;

/// <summary>The site page's "Test a chapter page": everything except the browser (a fake stands in for Novel.TestPage).</summary>
public class SiteTesterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _driver;

    public SiteTesterTests()
    {
        Directory.CreateDirectory(_dir);
        _driver = Path.Combine(_dir, "chromedriver.exe");
        File.WriteAllText(_driver, "fake driver");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static SiteProfile Profile() => new()
    {
        TitleXPath = "//main//h1",
        BodyXPath = "//div[p[@data-para]]",
        NextButtonXPath = "//a[normalize-space()='Next']",
        ExcludedSelectors = new[] { ":scope > :not(p)" },
    };

    [Fact]
    public async Task ATest_UsesTheProfile_AndItsOwnDriverCopy()
    {
        Novel? seen = null;
        string? seenDriver = null;
        var tester = new SiteTester(() => _driver, (novel, url, driver) =>
        {
            seen = novel;
            seenDriver = driver;
            return new PageTestResult { Url = url, ChapterTitle = "Chapter 1 - Start", ChapterNumber = 1, NextFound = true };
        });

        var (result, refusal) = await tester.TestAsync(Profile(), " https://example.com/novel/chapter/1 ", minChapterTextLength: 0);

        Assert.Null(refusal);
        Assert.True(result!.Ok);
        Assert.Equal("//div[p[@data-para]]", seen!.BodyXPath);
        Assert.Equal(new[] { ":scope > :not(p)" }, seen.ExcludedSelectors);
        Assert.Equal(0, seen.MinChapterTextLength);
        Assert.NotEqual(_driver, seenDriver); // never the shared driver file
        Assert.Contains(SiteTester.DriverCopyName, seenDriver);
        Assert.False(tester.IsRunning);
    }

    [Theory]
    [InlineData("example.com/chapter/1", "full http(s) link")]
    [InlineData("ftp://example.com/1", "full http(s) link")]
    public async Task BadUrls_AreRefused(string url, string expected)
    {
        var tester = new SiteTester(() => _driver, (_, _, _) => throw new Exception("shouldn't run"));
        var (result, refusal) = await tester.TestAsync(Profile(), url);
        Assert.Null(result);
        Assert.Contains(expected, refusal);
    }

    [Fact]
    public async Task AProfileWithoutItsXPaths_IsRefused()
    {
        var tester = new SiteTester(() => _driver, (_, _, _) => throw new Exception("shouldn't run"));
        var (_, refusal) = await tester.TestAsync(new SiteProfile { TitleXPath = "//h1" }, "https://example.com/1");
        Assert.Contains("XPaths first", refusal);
    }

    [Fact]
    public async Task OneTestAtATime()
    {
        using var release = new ManualResetEventSlim();
        using var started = new ManualResetEventSlim();
        var tester = new SiteTester(() => _driver, (_, url, _) => { started.Set(); release.Wait(); return new PageTestResult { Url = url }; });

        var first = tester.TestAsync(Profile(), "https://example.com/1");
        Assert.True(started.Wait(TimeSpan.FromSeconds(10)));
        var (second, refusal) = await tester.TestAsync(Profile(), "https://example.com/2");

        Assert.Null(second);
        Assert.Contains("still running", refusal);
        release.Set();
        Assert.NotNull((await first).Result);
        Assert.False(tester.IsRunning);
    }

    [Fact]
    public async Task ABrowserError_BecomesAResult_NotACrash()
    {
        var tester = new SiteTester(() => _driver, (_, _, _) => throw new InvalidOperationException("Chrome didn't start"));
        var (result, _) = await tester.TestAsync(Profile(), "https://example.com/1");

        Assert.False(result!.Ok);
        Assert.Contains(result.Problems, p => p.Contains("Chrome didn't start"));
        Assert.False(tester.IsRunning);
    }

    [Fact]
    public void TextPreview_AndEnding_ArePlainTextParagraphs()
    {
        var html = "<p data-para=\"0\"><span>I am an Earthling.</span></p><p>Second &amp; more.</p><p>Third<br />line</p><p>Fourth.</p><div>End of Chapter 0</div>";

        Assert.Equal("I am an Earthling.\n\nSecond & more.\n\nThird", Novel.TextPreview(html, 3, 600));
        Assert.Equal("I am an…", Novel.TextPreview(html, 3, 8));
        Assert.Equal("Fourth.\n\nEnd of Chapter 0", Novel.TextEnding(html, 300));
        Assert.Equal("…Chapter 0", Novel.TextEnding(html, 9));
    }

    [Fact]
    public void OkNeedsALoadedChapter_AndNoProblems()
    {
        Assert.False(new PageTestResult().Ok);
        Assert.True(new PageTestResult { ChapterTitle = "Chapter 1" }.Ok);
        Assert.False(new PageTestResult { ChapterTitle = "Chapter 1", Problems = new[] { "No Next button found." } }.Ok);
    }
}

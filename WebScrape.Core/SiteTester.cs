namespace WebScrape
{
    /// <summary>What a site profile found on one chapter page (Novel.TestPage). Nothing is saved.</summary>
    public sealed record PageTestResult
    {
        public string Url { get; init; } = "";
        /// <summary>Where the browser ended up (differs from Url after a redirect, e.g. to a login page).</summary>
        public string FinalUrl { get; init; } = "";
        public string PageTitle { get; init; } = "";
        /// <summary>The chapter title the Title XPath found; empty if the chapter never loaded.</summary>
        public string ChapterTitle { get; init; } = "";
        public int? ChapterNumber { get; init; }
        public bool Locked { get; init; }
        public int HiddenRemoved { get; init; }
        public int HiddenTextLength { get; init; }
        public int KeptTextLength { get; init; }
        /// <summary>The first paragraphs of the cleaned text.</summary>
        public string Preview { get; init; } = "";
        /// <summary>The last paragraphs of the cleaned text (junk after the story shows up here).</summary>
        public string Ending { get; init; } = "";
        public bool NextFound { get; init; }
        public string NextText { get; init; } = "";
        public string NextHref { get; init; } = "";
        public IReadOnlyList<string> Problems { get; init; } = Array.Empty<string>();

        public bool ChapterLoaded => ChapterTitle.Length > 0;
        public bool Ok => ChapterLoaded && Problems.Count == 0;
    }

    /// <summary>
    /// Runs the web UI's "Test a chapter page": opens one page in Chrome with a site profile and reports what a run would
    /// read there. One test at a time (each opens a browser); a second is refused while one runs.
    /// </summary>
    public sealed class SiteTester
    {
        /// <summary>ChromeDriver copies are per name; tests get their own so they never share one with a novel's run.</summary>
        public const string DriverCopyName = "_site-test";

        private readonly Func<string> _driverPath;
        private readonly Func<Novel, string, string, PageTestResult> _test;
        private int _running;

        /// <param name="driverPath">The shared ChromeDriver (downloaded on first use); each test uses its own copy of it.</param>
        public SiteTester(Func<string> driverPath)
            : this(driverPath, (novel, url, driver) => novel.TestPage(url, driver)) { }

        /// <summary>For tests: a fake instead of the browser.</summary>
        public SiteTester(Func<string> driverPath, Func<Novel, string, string, PageTestResult> test)
        {
            _driverPath = driverPath;
            _test = test;
        }

        public bool IsRunning => Volatile.Read(ref _running) == 1;

        /// <summary>
        /// Test `profile` on `url` (a chapter page). Returns null with a reason when it can't start: a bad URL, an
        /// incomplete profile, or another test still running.
        /// </summary>
        public async Task<(PageTestResult? Result, string? Refusal)> TestAsync(SiteProfile profile, string url, int minChapterTextLength = 500)
        {
            if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return (null, "Enter a full http(s) link to a chapter page.");
            }
            if (profile.TitleXPath.Length == 0 || profile.BodyXPath.Length == 0 || profile.NextButtonXPath.Length == 0)
            {
                return (null, "Fill in the title, body and Next button XPaths first.");
            }
            if (Interlocked.CompareExchange(ref _running, 1, 0) != 0)
            {
                return (null, "Another test is still running; wait for it to finish.");
            }

            try
            {
                var novel = new Novel { NovelIdentifier = DriverCopyName, NovelName = "Site test", MinChapterTextLength = minChapterTextLength };
                novel.ApplySiteProfile(profile);
                var target = uri.ToString();
                return (await Task.Run(() =>
                {
                    try
                    {
                        return _test(novel, target, ChromeDriverCopies.ForNovel(_driverPath(), DriverCopyName));
                    }
                    catch (Exception ex)
                    {
                        return new PageTestResult { Url = target, Problems = new[] { $"The test failed: {ex.Message}" } };
                    }
                }), null);
            }
            finally
            {
                Volatile.Write(ref _running, 0);
            }
        }
    }
}

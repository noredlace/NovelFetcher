using System.Text.RegularExpressions;
using OpenQA.Selenium;
using OpenQA.Selenium.Chrome;
using SeleniumUndetectedChromeDriver;

namespace WebScrape
{
    public class Novel
    {
        /// <summary>
        /// Name of the epub File
        /// </summary>
        public string NovelIdentifier { get; set; } = "";
        public string NovelName { get; set; } = "";
        public string Author { get; set; } = "Unknown";
        public string URL { get; set; } = "";
        public string CoverImageURL { get; set; } = "";
        public bool IsEnabled { get; set; } = false;
        public bool RunFirstChapterOnly { get; set; } = false;
        /// <summary>
        /// Most NEW chapters a manual run saves (Run button, CLI `run`); a safety cap, so a bad Next button can't run away.
        /// The Run box on the novel's page (--max) overrides it for one run. New novels start at 50.
        /// </summary>
        public int Loop { get; set; } = 0;
        /// <summary>Most NEW chapters a scheduled (daily) run saves; kept small so the schedule never does a huge catch-up.</summary>
        public int ScheduledLoop { get; set; } = 10;
        public string TitleXPath { get; set; } = "";
        public string BodyXPath { get; set; } = "";
        public string NextButtonXPath { get; set; } = "";
        public string TitleClassName { get; set; } = "";
        public string BodyClassName { get; set; } = "";
        public string TitleID { get; set; } = "";
        public string BodyID { get; set; } = "";
        public string CSS { get; set; } = "";
        public string[] ExcludedSelectors { get; set; } = Array.Empty<string>();
        public int StartingChapterNumber { get; set; } = 1;
        /// <summary>After a run, upload the volumes that got new chapters to Calibre (CalibreUploader: add or replace).</summary>
        public bool UploadToCalibre { get; set; } = false;
        /// <summary>Book blurb; goes above the "how full is this volume" line in each EPUB's description.</summary>
        public string Summary { get; set; } = "";
        /// <summary>
        /// CSS selector that matches only on locked/paywalled chapters (e.g. jadescrolls shows a 100-char teaser).
        /// When it matches, the run stops before saving that chapter. Checked with JavaScript, so there's no implicit wait.
        /// </summary>
        public string LockedSelector { get; set; } = "";
        /// <summary>
        /// CSS selector for a loading placeholder inside the chapter body (e.g. fenrirealm's "Verifying access…" spinner).
        /// While it matches, ChapterWait treats the chapter as not loaded yet.
        /// </summary>
        public string NotReadySelector { get; set; } = "";
        /// <summary>
        /// A chapter with less visible text than this stops the run instead of being saved (it's usually a loading
        /// placeholder or an error page, not a chapter). 0 turns the check off, e.g. for a novel with a genuinely tiny chapter.
        /// </summary>
        public int MinChapterTextLength { get; set; } = 500;
        /// <summary>
        /// Name of the site profile this novel uses (a key in config/sites.json, e.g. "Fenrirealm"); "" = none, the novel
        /// sets its own XPaths. The profile fills in any XPath/selector/CSS the novel leaves empty.
        /// </summary>
        public string Site { get; set; } = "";
        /// <summary>
        /// Why this novel can't run right now (its Site isn't a known site profile, e.g. a stock site this build doesn't
        /// have yet), or null. Set while loading, never stored. It still shows in the lists, its chapters and volumes can
        /// still be viewed, downloaded and rebuilt; only runs are refused (RunService).
        /// </summary>
        [Newtonsoft.Json.JsonIgnore]
        public string? Unavailable { get; set; }
        /// <summary>Free-form notes (old URLs, why a setting is what it is). Not used by the scraper.</summary>
        public List<string> Notes { get; set; } = new();

        /// <summary>Fill empty site-level settings from the site's (effective) profile. Values set on the novel win.</summary>
        public void ApplySiteProfile(SiteProfile profile)
        {
            if (string.IsNullOrEmpty(TitleXPath)) { TitleXPath = profile.TitleXPath; }
            if (string.IsNullOrEmpty(BodyXPath)) { BodyXPath = profile.BodyXPath; }
            if (string.IsNullOrEmpty(NextButtonXPath)) { NextButtonXPath = profile.NextButtonXPath; }
            if (ExcludedSelectors.Length == 0) { ExcludedSelectors = profile.ExcludedSelectors; }
            if (string.IsNullOrEmpty(LockedSelector)) { LockedSelector = profile.LockedSelector; }
            if (string.IsNullOrEmpty(NotReadySelector)) { NotReadySelector = profile.NotReadySelector; }
            if (string.IsNullOrEmpty(CSS)) { CSS = profile.CSS; }
        }

        /// <summary>
        /// Clones the chapter body and removes junk from the clone:
        /// - elements that are hidden on the live page (anti-scraping text hidden with CSS, aria-hidden, display:none, etc.)
        /// - script/style/noscript/iframe tags
        /// - anything matching the novel's ExcludedSelectors (arguments[1])
        /// Hidden-ness has to be checked on the live element (computed style), so original and clone are walked in parallel.
        /// </summary>
        private const string CleanBodyScript = @"
            var root = arguments[0];
            var selector = arguments[1];
            var clone = root.cloneNode(true);
            var orig = root.querySelectorAll('*');
            var copy = clone.querySelectorAll('*');

            function isHidden(el) {
                var tag = el.tagName.toLowerCase();
                if (tag === 'br' || tag === 'hr' || tag === 'img') return false;
                if (el.getAttribute('aria-hidden') === 'true') return true;
                var s = window.getComputedStyle(el);
                if (s.display === 'none' || s.visibility === 'hidden') return true;
                if (parseFloat(s.fontSize) === 0) return true;
                if (s.clipPath === 'inset(50%)' || s.clip === 'rect(0px, 0px, 0px, 0px)') return true;
                if ((s.position === 'absolute' || s.position === 'fixed') && el.offsetWidth <= 1 && el.offsetHeight <= 1) return true;
                return false;
            }

            var hiddenRemoved = 0;
            var hiddenTextLength = 0;
            var toRemove = [];
            for (var i = 0; i < orig.length; i++) {
                if (isHidden(orig[i])) {
                    toRemove.push(copy[i]);
                    hiddenRemoved++;
                    hiddenTextLength += (orig[i].textContent || '').trim().length;
                }
            }
            toRemove.forEach(el => el.remove());

            clone.querySelectorAll('script, style, noscript, iframe').forEach(el => el.remove());

            // Only look for elements if the selector isn't the dummy empty selector
            if (selector !== ':not(*)') {
                clone.querySelectorAll(selector).forEach(el => el.remove());
            }

            return {
                html: clone.innerHTML,
                hiddenRemoved: hiddenRemoved,
                hiddenTextLength: hiddenTextLength,
                keptTextLength: (clone.textContent || '').trim().length
            };
        ";

        /// <summary>
        /// Removes zero-width / invisible characters that some sites inject as watermarks.
        /// </summary>
        public static string StripInvisibleChars(string html)
        {
            // Zero-width chars, soft hyphens, and variation selectors (U+FE00-FE0F and U+E0000-E01EF, the latter as
            // UTF-16 surrogate pairs). Fenrirealm hides a binary watermark of U+E0100-E0102 in every chapter; browsers
            // draw nothing, but e-readers (e.g. Kobo) show boxes.
            var pattern = @"[\u200B-\u200D\u2060\uFEFF\u00AD\uFE00-\uFE0F]|\uDB40[\uDC00-\uDDEF]";
            return System.Text.RegularExpressions.Regex.Replace(html, pattern, "");
        }

        /// <summary>
        /// Everything done to chapter HTML when it's saved and again when it's loaded for an EPUB build:
        /// strip invisible watermark chars, and make it valid XML. Chrome's innerHTML writes non-breaking
        /// spaces as &amp;nbsp;, an HTML-only entity that XML parsers (Edge on .xhtml files, strict e-readers,
        /// epubcheck) reject; &amp;#160; is the same character and is valid XML. It also writes void elements
        /// unclosed (&lt;br&gt;), which XML reads as an open tag, so they're self-closed (&lt;br /&gt;).
        /// </summary>
        public static string CleanChapterHtml(string html)
        {
            html = StripInvisibleChars(html).Replace("&nbsp;", "&#160;");
            return VoidElementRegex.Replace(html, m => $"<{m.Groups[1].Value}{m.Groups[2].Value.TrimEnd()} />");
        }

        // HTML void elements written as <br> or <img src="..."> (no closing slash); group 2 = attributes.
        private static readonly Regex VoidElementRegex = new Regex(
            @"<(area|base|br|col|embed|hr|img|input|link|meta|source|track|wbr)\b((?:[^>""']|""[^""]*""|'[^']*')*?)\s*(?<!/)>",
            RegexOptions.IgnoreCase | RegexOptions.Compiled);

        public string ReplaceInvalidChars(string filename)
        {
            return string.Join("-", filename.Split(Path.GetInvalidFileNameChars()));
        }

        //public void SaveImage(string imageUrl, string filename, ImageFormat format)
        //{
        //    try
        //    {
        //        WebClient client = new WebClient();
        //        Stream stream = client.OpenRead(imageUrl);
        //        Bitmap bitmap; bitmap = new Bitmap(stream);

        //        if (bitmap != null)
        //        {
        //            bitmap.Save(filename, format);
        //        }

        //        stream.Flush();
        //        stream.Close();
        //        client.Dispose();
        //    }
        //    catch (Exception ex) { }
        //}

        // The run in progress (set by ScrapeWebNovel). Each job works on its own copy of the novel (RunOptions.ApplyTo),
        // so these are never shared between runs.
        private IScrapeLog _log = new ConsoleScrapeLog();
        private CancellationToken _cancel;
        private RunOutcome _outcome;
        private string _reason = "";
        private void Log(string message) => _log.Info(NovelIdentifier, message);
        private void Warn(string message) => _log.Warn(NovelIdentifier, message);
        /// <summary>Log why the run stops here; it also becomes the run's result.</summary>
        private void Stop(string message)
        {
            _outcome = RunOutcome.Stopped;
            _reason = message;
            _log.Stop(NovelIdentifier, message);
        }
        private void UpToDate(string message)
        {
            _outcome = RunOutcome.UpToDate;
            Log(message);
        }
        /// <summary>True when Stop was asked for; logs it once and makes the run's result Cancelled.</summary>
        private bool Cancelled()
        {
            if (!_cancel.IsCancellationRequested) { return false; }
            if (_outcome != RunOutcome.Cancelled) { Log("Stop requested; ending the run after the last saved chapter."); }
            _outcome = RunOutcome.Cancelled;
            return true;
        }

        /// <summary>A separate copy of this novel's settings (for one job; the loaded list stays as it is).</summary>
        public Novel Copy()
        {
            var copy = (Novel)MemberwiseClone();
            copy.ExcludedSelectors = (string[])ExcludedSelectors.Clone();
            copy.Notes = new List<string>(Notes);
            return copy;
        }

        /// <summary>
        /// Scrape new chapters only, resuming from novels/&lt;NovelIdentifier&gt;/state.json, then rebuild the
        /// 100-chapter bucket EPUBs that got new chapters.
        ///
        /// - No state yet: start at URL (chapter StartingChapterNumber).
        /// - State exists: open the last saved chapter, check it's the chapter we expect, click Next.
        /// - Loop is the maximum number of NEW chapters per run (a safety cap).
        /// - state.json is saved after every chapter, so a crash resumes where it stopped.
        /// - Any error reading a chapter stops the run (instead of skipping it), so there are no gaps.
        /// - Cancelling stops after the chapter in progress has been saved; changed volumes are still built, but not
        ///   uploaded (they stay queued).
        /// Returns how the run ended (Started/Finished are filled in by the RunService).
        /// </summary>
        public RunResult ScrapeWebNovel(string driverExecutablePath, IScrapeLog log, CancellationToken cancel = default)
        {
            _log = log;
            _cancel = cancel;
            _outcome = RunOutcome.LimitReached;
            _reason = "";
            var store = new NovelStore(NovelIdentifier);
            var state = store.LoadState() ?? new NovelState { NovelIdentifier = NovelIdentifier };

            var newChapterNumbers = new List<int>();
            if (!Cancelled())
            {
                // A hung or crashed browser (e.g. ChromeDriver not answering for 60s) ends the run like any other
                // stop: the chapters saved before it are kept, and their volumes are still built and queued below.
                try { ScrapeNewChapters(store, state, driverExecutablePath, newChapterNumbers); }
                catch (WebDriverException ex) { Stop(BrowserFailedMessage(ex, state)); }
            }
            var built = new List<string>();

            if (newChapterNumbers.Count == 0)
            {
                Log("No new chapters; EPUBs unchanged.");
            }
            else
            {
                Log($"Saved {newChapterNumbers.Count} new chapter(s): {newChapterNumbers.Min()} - {newChapterNumbers.Max()}.");
                built = EpubBuilder.BuildBuckets(this, store, state, newChapterNumbers.Select(EpubBuilder.BucketOf), log);
                if (UploadToCalibre)
                {
                    foreach (var name in built.Select(Path.GetFileName).OfType<string>())
                    {
                        if (!state.PendingUploads.Contains(name)) { state.PendingUploads.Add(name); }
                    }
                    store.SaveState(state);
                }
            }

            // Also retries uploads that failed on an earlier run, even when there are no new chapters.
            // A cancelled run skips it; the volumes stay queued for the next run or `upload`.
            if (UploadToCalibre && !Cancelled())
            {
                CalibreUploader.UploadPending(store, state, Log);
            }
            else if (UploadToCalibre && state.PendingUploads.Count > 0)
            {
                Log($"Upload skipped (stopped); {state.PendingUploads.Count} volume(s) stay queued.");
            }

            return new RunResult
            {
                Novel = NovelIdentifier,
                Kind = JobKind.Run,
                Outcome = _outcome,
                Reason = _reason,
                ChaptersSaved = newChapterNumbers.Count,
                FirstChapter = newChapterNumbers.Count > 0 ? newChapterNumbers.Min() : null,
                LastChapter = newChapterNumbers.Count > 0 ? newChapterNumbers.Max() : null,
                VolumesBuilt = built.Count,
                PendingUploads = state.PendingUploads.Count,
            };
        }

        /// <summary>
        /// Scrape new chapters (see ScrapeWebNovel), adding each saved chapter's number to `newChapterNumbers` as it's
        /// saved, so the caller still has them if the browser fails partway.
        /// </summary>
        private List<int> ScrapeNewChapters(NovelStore store, NovelState state, string driverExecutablePath, List<int> newChapterNumbers)
        {

            using (var driver = UndetectedChromeDriver.Create(driverExecutablePath: driverExecutablePath))
            {
                driver.Manage().Timeouts().ImplicitWait = TimeSpan.FromSeconds(30);
                var js = (IJavaScriptExecutor)driver;
                string combinedSelector = ExcludedSelectors.Length > 0 ? string.Join(", ", ExcludedSelectors) : ":not(*)";

                int? previousNumber = null;
                PageSnapshot? previousPage = null;
                string? previousUrl = null; // the chapter Next was clicked on

                if (state.HasProgress)
                {
                    // Resume: open the last saved chapter and make sure it really is that chapter before moving on.
                    Log($"Resuming after chapter {state.LastChapterNumber} ({state.LastChapterUrl}).");
                    driver.Navigate().GoToUrl(state.LastChapterUrl);

                    var resume = WaitForChapter(js, previous: null);
                    if (resume.Outcome == WaitOutcome.Locked)
                    {
                        Stop($"the last saved chapter {state.LastChapterNumber} ({state.LastChapterUrl}) now shows as locked. Nothing to resume from.");
                        return newChapterNumbers;
                    }
                    if (resume.Snapshot == null)
                    {
                        ReportPage(js);
                        Stop(NotLoadedMessage(driver.Url, IsStillLoading(js), NotReadySelector));
                        return newChapterNumbers;
                    }

                    var resumeTitle = resume.Snapshot.Title;
                    var resumeNumber = NovelStore.ParseChapterNumber(resumeTitle);
                    if (resumeNumber != state.LastChapterNumber)
                    {
                        Stop($"expected chapter {state.LastChapterNumber} at {state.LastChapterUrl} but the page shows '{resumeTitle}'. Check the URL in state.json.");
                        return newChapterNumbers;
                    }

                    previousNumber = state.LastChapterNumber;
                    previousPage = resume.Snapshot;
                    previousUrl = driver.Url;
                    if (Cancelled()) { return newChapterNumbers; }
                    if (!ClickNext(driver, js)) { UpToDate("Up to date: no Next button after the last saved chapter."); return newChapterNumbers; }
                }
                else
                {
                    Log($"No saved progress; starting at {URL}.");
                    driver.Navigate().GoToUrl(URL);
                }

                while (newChapterNumbers.Count < Loop)
                {
                    // Wait until the page shows a different chapter than the one we just saved (replaces a fixed 5s sleep).
                    var wait = WaitForChapter(js, previousPage);
                    if (ShouldReloadAfterNext(wait.Outcome, driver.Url, previousUrl))
                    {
                        // Seen on the Unraid container (fenrirealm 893, 2026-12-11): after Next the new chapter never
                        // showed, yet the same address opened directly (Sites -> Test a chapter page) loads fine. Try that once.
                        ReportPage(js);
                        var url = driver.Url;
                        Warn($"the chapter after {previousNumber} didn't load after clicking Next; opening {url} directly once.");
                        driver.Navigate().GoToUrl(url);
                        wait = WaitForChapter(js, previousPage);
                        // Still the old chapter after opening the new address isn't "up to date"; it's a page that didn't load.
                        if (wait.Outcome == WaitOutcome.Unchanged) { wait = new WaitResult(WaitOutcome.Missing, null); }
                    }
                    if (wait.Outcome == WaitOutcome.Locked)
                    {
                        // E.g. Asura's "shard" unlock screen: no chapter text at all, so this used to wait 30s and stop as "couldn't find".
                        Stop(LockedMessage(wait.Snapshot, previousNumber, driver.Url));
                        break;
                    }
                    if (wait.Outcome == WaitOutcome.Missing || wait.Snapshot == null)
                    {
                        ReportPage(js);
                        Stop(NotLoadedMessage(driver.Url, IsStillLoading(js), NotReadySelector));
                        break;
                    }
                    if (wait.Outcome == WaitOutcome.Unchanged)
                    {
                        // Next didn't load anything new (e.g. it's disabled on the newest chapter).
                        UpToDate(newChapterNumbers.Count == 0
                            ? $"Up to date: Next didn't lead to a newer chapter than {previousNumber}."
                            : $"Reached the newest available chapter ({previousNumber}).");
                        break;
                    }

                    var title = wait.Snapshot.Title;
                    var number = NovelStore.ParseChapterNumber(title);
                    if (number == null)
                    {
                        number = (previousNumber ?? (StartingChapterNumber - 1)) + 1;
                        Warn($"no chapter number in title '{title}'; numbering it {number}.");
                    }

                    if (previousNumber != null && number <= previousNumber)
                    {
                        // A new chapter loaded, but its number isn't higher (e.g. numbering restarts each volume).
                        // Saving it would overwrite an earlier chapter, so stop and let a human look.
                        Stop($"the chapter after {previousNumber} is numbered {number} ('{title}', {driver.Url}). Numbering went backwards; nothing saved for it.");
                        break;
                    }

                    if (previousNumber != null && number > previousNumber + 1)
                    {
                        Warn($"jumped from chapter {previousNumber} to {number}; chapters in between are missing on the site or numbered differently.");
                    }

                    if (IsLocked(js))
                    {
                        Stop($"chapter {number} '{title}' is locked ({driver.Url}). Nothing saved for it.");
                        break;
                    }

                    string cleanHTML;
                    try
                    {
                        var body = driver.FindElement(By.XPath(BodyXPath));
                        var result = js.ExecuteScript(CleanBodyScript, body, combinedSelector) as IDictionary<string, object>
                            ?? throw new InvalidOperationException("The cleanup script returned nothing.");
                        cleanHTML = CleanChapterHtml(result["html"] as string ?? "");
                        var hiddenRemoved = Convert.ToInt32(result["hiddenRemoved"]);
                        var hiddenTextLength = Convert.ToInt32(result["hiddenTextLength"]);
                        var keptTextLength = Convert.ToInt32(result["keptTextLength"]);

                        Log($"Chapter {number} '{title}': removed {hiddenRemoved} hidden element(s) ({hiddenTextLength} chars of hidden text), kept {keptTextLength} chars.");
                        // Some sites (e.g. fenrirealm) hide far more junk than real text, so only warn when
                        // the cleaned chapter is nearly empty, which suggests real content was removed or didn't load.
                        if (IsTooShort(keptTextLength))
                        {
                            Stop($"chapter {number} has only {keptTextLength} chars of visible text on {driver.Url}, so it's probably a loading placeholder or error page. Nothing saved for it. (If it really is that short, set MinChapterTextLength = 0 for this novel.)");
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Stop($"couldn't read chapter {number} on {driver.Url}: {ex.Message}");
                        break;
                    }

                    store.SaveChapter(state, number.Value, title, driver.Url, cleanHTML);
                    store.SaveState(state);
                    newChapterNumbers.Add(number.Value);
                    previousNumber = number;
                    previousPage = wait.Snapshot;
                    previousUrl = driver.Url;

                    // Stop before clicking Next on the last chapter, so we don't load a page we won't scrape
                    if (RunFirstChapterOnly || newChapterNumbers.Count >= Loop)
                    {
                        break; // LimitReached (the default outcome)
                    }

                    // Politeness pause between chapters (random 1.5-3s; user-approved 2026-12-06, was a fixed 5s + 2s).
                    // Stop ends the pause early; the chapter above is already saved.
                    if (!ChapterWait.Pause(ChapterWait.PolitenessDelay(Random.Shared), _cancel) || Cancelled())
                    {
                        Cancelled();
                        break;
                    }

                    if (!ClickNext(driver, js))
                    {
                        UpToDate($"No Next button after chapter {number}; that's the newest available chapter.");
                        break;
                    }
                }
            }

            return newChapterNumbers;
        }

        /// <summary>For a test that found nothing: which of the XPaths match, and whether the loading placeholder is showing.</summary>
        private const string DiagnoseScript = @"
            var find = function (xpath) {
                try { return document.evaluate(xpath, document, null, XPathResult.FIRST_ORDERED_NODE_TYPE, null).singleNodeValue; }
                catch (e) { return null; }
            };
            var body = find(arguments[1]);
            return {
                title: !!find(arguments[0]),
                body: !!body,
                bodyText: body ? (body.textContent || '').trim().length : 0,
                notReady: !!(body && arguments[2] && body.querySelector(arguments[2]))
            };
        ";

        /// <summary>
        /// Open one chapter page and read it exactly like a run would (wait for the chapter, title and chapter number,
        /// locked check, cleanup, Next button), without saving anything or clicking Next. The web UI's "Test a chapter
        /// page" on the site page uses it to check a profile before novels rely on it.
        /// </summary>
        public PageTestResult TestPage(string url, string driverExecutablePath)
        {
            using var driver = UndetectedChromeDriver.Create(driverExecutablePath: driverExecutablePath);
            driver.Manage().Timeouts().ImplicitWait = TimeSpan.Zero; // the waits below poll; a missing Next shouldn't hang 30s
            var js = (IJavaScriptExecutor)driver;
            driver.Navigate().GoToUrl(url);

            var wait = WaitForChapter(js, previous: null);
            if (wait.Outcome == WaitOutcome.Locked)
            {
                return new PageTestResult
                {
                    Url = url, FinalUrl = driver.Url, PageTitle = driver.Title, ChapterTitle = wait.Snapshot?.Title ?? "",
                    ChapterNumber = wait.Snapshot == null ? null : NovelStore.ParseChapterNumber(wait.Snapshot.Title), Locked = true,
                    Problems = new[] { "The locked selector matches: this chapter is locked, so a run would stop here without saving it." },
                };
            }
            if (wait.Snapshot == null)
            {
                var found = js.ExecuteScript(DiagnoseScript, TitleXPath, BodyXPath, NotReadySelector) as IDictionary<string, object>;
                bool Flag(string key) => found != null && found[key] is true;
                var problems = new List<string>();
                if (!Flag("title")) { problems.Add("Title XPath matches nothing on the page."); }
                if (!Flag("body")) { problems.Add("Body XPath matches nothing on the page."); }
                else if (found != null && Convert.ToInt32(found["bodyText"]) == 0) { problems.Add("Body XPath matches an element with no text."); }
                if (Flag("notReady")) { problems.Add("The not-ready selector still matches after 30s (the page never finished loading, or the selector also matches loaded chapters)."); }
                if (problems.Count == 0) { problems.Add("The chapter didn't settle within 30s."); }
                return new PageTestResult { Url = url, FinalUrl = driver.Url, PageTitle = driver.Title, Problems = problems };
            }

            var result = new PageTestResult
            {
                Url = url,
                FinalUrl = driver.Url,
                PageTitle = driver.Title,
                ChapterTitle = wait.Snapshot.Title,
                ChapterNumber = NovelStore.ParseChapterNumber(wait.Snapshot.Title),
                Locked = IsLocked(js),
            };

            var problemsFound = new List<string>();
            try
            {
                var body = driver.FindElement(By.XPath(BodyXPath));
                var selector = ExcludedSelectors.Length > 0 ? string.Join(", ", ExcludedSelectors) : ":not(*)";
                var cleaned = js.ExecuteScript(CleanBodyScript, body, selector) as IDictionary<string, object>
                    ?? throw new InvalidOperationException("The cleanup script returned nothing.");
                var html = CleanChapterHtml(cleaned["html"] as string ?? "");
                result = result with
                {
                    HiddenRemoved = Convert.ToInt32(cleaned["hiddenRemoved"]),
                    HiddenTextLength = Convert.ToInt32(cleaned["hiddenTextLength"]),
                    KeptTextLength = Convert.ToInt32(cleaned["keptTextLength"]),
                    Preview = TextPreview(html, 3, 600),
                    Ending = TextEnding(html, 300),
                };
            }
            catch (Exception ex) when (ex is WebDriverException or InvalidOperationException)
            {
                problemsFound.Add($"Couldn't clean the chapter text: {ex.Message}");
            }

            try
            {
                var next = driver.FindElement(By.XPath(NextButtonXPath));
                result = result with
                {
                    NextFound = true,
                    NextText = NormalizeTitle(next.Text),
                    NextHref = next.GetAttribute("href") ?? "",
                };
            }
            catch (NoSuchElementException) { }
            catch (WebDriverException ex) { problemsFound.Add($"Next button XPath failed: {ex.Message}"); }

            if (result.ChapterNumber == null) { problemsFound.Add($"No chapter number in the title '{result.ChapterTitle}'; runs would number chapters by counting instead."); }
            if (result.Locked) { problemsFound.Add("The locked selector matches: a run would stop here without saving this chapter."); }
            if (problemsFound.Count == 0 && IsTooShort(result.KeptTextLength)) { problemsFound.Add($"Only {result.KeptTextLength} chars of text kept (minimum {MinChapterTextLength}): a run would stop here. Check the body XPath and excluded selectors."); }
            if (!result.NextFound) { problemsFound.Add("No Next button found. Fine on the newest chapter; otherwise check the Next button XPath."); }
            return result with { Problems = problemsFound };
        }

        /// <summary>The first `paragraphs` paragraphs of cleaned chapter HTML as plain text (at most `maxChars`), for previews.</summary>
        public static string TextPreview(string html, int paragraphs, int maxChars)
        {
            var text = string.Join("\n\n", Paragraphs(html).Take(paragraphs));
            return text.Length <= maxChars ? text : text[..maxChars].TrimEnd() + "…";
        }

        /// <summary>The end of the cleaned chapter as plain text (last `maxChars`), to spot junk left after the story.</summary>
        public static string TextEnding(string html, int maxChars)
        {
            var text = string.Join("\n\n", Paragraphs(html).TakeLast(2));
            return text.Length <= maxChars ? text : "…" + text[^maxChars..].TrimStart();
        }

        private static IEnumerable<string> Paragraphs(string html) =>
            Regex.Split(html, @"<br\s*/?>|</p>|</div>|</h[1-6]>", RegexOptions.IgnoreCase)
                .Select(part => System.Net.WebUtility.HtmlDecode(Regex.Replace(part, "<[^>]+>", "")))
                .Select(part => Regex.Replace(part, @"\s+", " ").Trim())
                .Where(part => part.Length > 0);

        /// <summary>Titles can span several lines (e.g. "Chapter 12" + chapter name); collapse them to one line.</summary>
        public static string NormalizeTitle(string text) => Regex.Replace(text, @"\s+", " ").Trim();

        /// <summary>Wait (up to ChapterWait.DefaultTimeout) for a chapter other than `previous` to finish loading.</summary>
        private WaitResult WaitForChapter(IJavaScriptExecutor js, PageSnapshot? previous)
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            Func<bool>? locked = string.IsNullOrWhiteSpace(LockedSelector) ? null : () => IsLocked(js);
            return ChapterWait.WaitForChapter(() => ReadSnapshot(js), previous,
                ChapterWait.DefaultTimeout, ChapterWait.DefaultPollInterval, Thread.Sleep, () => stopwatch.Elapsed, locked);
        }

        /// <summary>The page's current title + body fingerprint, or null if they aren't there (yet).</summary>
        private PageSnapshot? ReadSnapshot(IJavaScriptExecutor js)
        {
            try
            {
                if (js.ExecuteScript(ChapterWait.SnapshotScript, TitleXPath, BodyXPath, NotReadySelector) is not IDictionary<string, object> page) { return null; }
                return new PageSnapshot(
                    NormalizeTitle(page["title"] as string ?? ""),
                    Convert.ToInt32(page["bodyLength"]),
                    Convert.ToInt32(page["bodyHash"]));
            }
            catch (WebDriverException)
            {
                return null; // e.g. the page is mid-navigation
            }
        }

        /// <summary>True when the chapter's visible text is below MinChapterTextLength (0 = never).</summary>
        public bool IsTooShort(int keptTextLength) => MinChapterTextLength > 0 && keptTextLength < MinChapterTextLength;

        /// <summary>
        /// Why a run stopped on a page with no readable chapter. If the site's loading placeholder (NotReadySelector) is
        /// still showing, says so: the chapter exists but never finished loading (seen on fenrirealm, chapter 893 stuck on
        /// "Verifying access…"), which is different from a wrong page or a changed layout.
        /// </summary>
        public static string NotLoadedMessage(string url, bool stillLoading, string notReadySelector) => stillLoading
            ? $"the chapter at {url} was still loading after {ChapterWait.DefaultTimeout.TotalSeconds:0}s (the site's loading placeholder '{notReadySelector}' never went away). Nothing saved for it; the next run tries again."
            : $"couldn't find the chapter title/text on {url} within {ChapterWait.DefaultTimeout.TotalSeconds:0}s.";

        /// <summary>
        /// After clicking Next: open the new address directly once when the page went somewhere else but no chapter
        /// showed there. Not on the first page (nothing was clicked) or when the address didn't change (reloading would
        /// only show the chapter we left).
        /// </summary>
        public static bool ShouldReloadAfterNext(WaitOutcome outcome, string currentUrl, string? previousUrl) =>
            outcome == WaitOutcome.Missing && previousUrl != null
            && !string.Equals(currentUrl.TrimEnd('/'), previousUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase);

        /// <summary>Log what the page showed (PageReport) before a "couldn't find the chapter" stop.</summary>
        private void ReportPage(IJavaScriptExecutor js)
        {
            try
            {
                var found = js.ExecuteScript(PageReport.Script, TitleXPath, BodyXPath, NotReadySelector) as IDictionary<string, object?>;
                Warn($"what the page showed: {PageReport.From(found).Describe()}");
            }
            catch (WebDriverException) { }
        }

        /// <summary>True when NotReadySelector is set and the page still shows it.</summary>
        private bool IsStillLoading(IJavaScriptExecutor js)
        {
            if (string.IsNullOrWhiteSpace(NotReadySelector)) { return false; }
            try { return js.ExecuteScript("return document.querySelector(arguments[0]) !== null;", NotReadySelector) is true; }
            catch (WebDriverException) { return false; }
        }

        /// <summary>True when LockedSelector is set and matches something on the page.</summary>
        private bool IsLocked(IJavaScriptExecutor js)
        {
            if (string.IsNullOrWhiteSpace(LockedSelector)) { return false; }
            try { return js.ExecuteScript("return document.querySelector(arguments[0]) !== null;", LockedSelector) is true; }
            catch (WebDriverException) { return false; } // mid-navigation, or a selector the browser rejects
        }

        /// <summary>"chapter 121 'Title' is locked (url)", from what the locked page showed, or the expected number.</summary>
        public static string LockedMessage(PageSnapshot? page, int? previousNumber, string url)
        {
            var title = page?.Title ?? "";
            var number = title.Length > 0 ? NovelStore.ParseChapterNumber(title) : null;
            number ??= previousNumber + 1;
            var which = number != null ? $"chapter {number}" : "the next chapter";
            if (title.Length > 0) { which += $" '{title}'"; }
            return $"{which} is locked ({url}). Nothing saved for it; runs stop here until it's free.";
        }

        /// <summary>Why the run stopped when the browser failed: the error's first line, and where the next run resumes.</summary>
        public static string BrowserFailedMessage(Exception ex, NovelState state)
        {
            var first = ex.Message.Split('\n', 2)[0].Trim();
            var resume = state.HasProgress ? $"the next run resumes after chapter {state.LastChapterNumber}" : "the next run starts from the beginning";
            return $"the browser stopped responding ({first}); {resume}.";
        }

        /// <summary>Click the Next button with JavaScript (works even when it's scrolled out of view). False if there's none.</summary>
        private bool ClickNext(IWebDriver driver, IJavaScriptExecutor js)
        {
            try
            {
                var nextBtn = driver.FindElement(By.XPath(NextButtonXPath));
                js.ExecuteScript("arguments[0].click();", nextBtn);
                return true;
            }
            catch (NoSuchElementException)
            {
                return false;
            }
        }
    }
}

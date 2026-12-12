namespace WebScrape
{
    /// <summary>What a chapter page shows right now: its title and a fingerprint of the body text.</summary>
    public record PageSnapshot(string Title, int BodyLength, int BodyHash);

    public enum WaitOutcome
    {
        /// <summary>A (new) chapter is on the page and has stopped changing.</summary>
        Ready,
        /// <summary>The page still shows the previous chapter at the end of the wait (e.g. Next did nothing on the newest chapter).</summary>
        Unchanged,
        /// <summary>At the end of the wait there's no readable chapter (wrong page, login wall, layout change, still loading).</summary>
        Missing,
        /// <summary>The site's locked marker showed up (paywalled chapter); no point waiting for a chapter that won't come.</summary>
        Locked,
    }

    public record WaitResult(WaitOutcome Outcome, PageSnapshot? Snapshot);

    /// <summary>
    /// Waits for a chapter to load instead of sleeping a fixed time. Sites like fenrirealm and jadescrolls swap the
    /// chapter in place after Next, so right after the click the old chapter is still on the page. This polls until
    /// the page shows a different chapter than `previous`, and the same snapshot twice in a row (so a half-swapped
    /// page isn't read).
    /// </summary>
    public static class ChapterWait
    {
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(30);
        public static readonly TimeSpan DefaultPollInterval = TimeSpan.FromMilliseconds(250);

        /// <param name="read">Reads the page; null while the title/body elements aren't there yet.</param>
        /// <param name="previous">The chapter we just left, or null when any chapter will do (first page, resume).</param>
        /// <param name="sleep">Thread.Sleep in real use; tests pass a fake that advances their clock.</param>
        /// <param name="elapsed">Time since the wait started.</param>
        /// <param name="isLocked">
        /// The site's locked check (LockedSelector), or null. Checked while no new chapter is ready yet: a locked page
        /// often has no chapter text at all (Asura shows a "shard" unlock screen), so without it the wait would time out as
        /// Missing. Returns Locked as soon as it matches, with whatever snapshot the page gave (a teaser has one).
        /// </param>
        public static WaitResult WaitForChapter(
            Func<PageSnapshot?> read, PageSnapshot? previous, TimeSpan timeout, TimeSpan pollInterval,
            Action<TimeSpan> sleep, Func<TimeSpan> elapsed, Func<bool>? isLocked = null)
        {
            PageSnapshot? candidate = null; // a changed snapshot seen once; Ready when seen again unchanged
            PageSnapshot? last = null;

            while (true)
            {
                var snapshot = read();
                if (snapshot != null)
                {
                    last = snapshot;
                    if (IsDifferentChapter(snapshot, previous))
                    {
                        if (snapshot == candidate) { return new WaitResult(WaitOutcome.Ready, snapshot); }
                        candidate = snapshot;
                    }
                    else
                    {
                        candidate = null;
                    }
                }
                else
                {
                    // The page moved on (navigating, or a loading placeholder like fenrirealm's "Verifying access…"):
                    // forget the old chapter, so a page that never finishes loading ends as Missing, not as "Next did
                    // nothing" (which made a stuck chapter 893 look like "up to date" after 892).
                    candidate = null;
                    last = null;
                }

                // Not ready yet: is it a locked chapter instead? (Only a page that's moved on: the one we left isn't.)
                if (isLocked != null && (snapshot == null || IsDifferentChapter(snapshot, previous)) && isLocked())
                {
                    return new WaitResult(WaitOutcome.Locked, snapshot);
                }

                if (elapsed() >= timeout)
                {
                    // Out of time: a new chapter seen only once still beats giving up.
                    if (candidate != null) { return new WaitResult(WaitOutcome.Ready, candidate); }
                    return last == null ? new WaitResult(WaitOutcome.Missing, null) : new WaitResult(WaitOutcome.Unchanged, last);
                }

                sleep(pollInterval);
            }
        }

        /// <summary>
        /// A different chapter has different body text and a different title. Many chapters start with the same
        /// translator credits, so the fingerprint covers the whole body. If the title is empty (a site whose title
        /// XPath reads nothing), only the body is compared.
        /// </summary>
        public static bool IsDifferentChapter(PageSnapshot current, PageSnapshot? previous)
        {
            if (previous == null) { return true; }
            var bodyChanged = current.BodyLength != previous.BodyLength || current.BodyHash != previous.BodyHash;
            var titleChanged = current.Title != previous.Title || previous.Title.Length == 0;
            return bodyChanged && titleChanged;
        }

        /// <summary>Politeness pause between chapters: random 1.5-3s, so requests don't come at a fixed bot-like rhythm.</summary>
        public static TimeSpan PolitenessDelay(Random random) => TimeSpan.FromMilliseconds(1500 + random.Next(0, 1501));

        /// <summary>Wait for `delay`, or less if `cancel` fires. True if the full delay passed.</summary>
        public static bool Pause(TimeSpan delay, CancellationToken cancel) => !cancel.WaitHandle.WaitOne(delay);

        /// <summary>
        /// JavaScript that reads the page in one call, without Selenium's implicit wait: returns null until the
        /// document is complete, both XPaths match, and no loading placeholder is showing in the body;
        /// else { title, bodyLength, bodyHash }.
        /// arguments[0] = title XPath, arguments[1] = body XPath, arguments[2] = not-ready CSS selector ('' = none).
        /// </summary>
        public const string SnapshotScript = @"
            if (document.readyState !== 'complete') return null;
            var find = function (xpath) {
                return document.evaluate(xpath, document, null, XPathResult.FIRST_ORDERED_NODE_TYPE, null).singleNodeValue;
            };
            var title = find(arguments[0]);
            var body = find(arguments[1]);
            if (!title || !body) return null;
            if (arguments[2] && body.querySelector(arguments[2])) return null;
            var text = body.textContent || '';
            if (text.trim().length === 0) return null;
            var hash = 0;
            for (var i = 0; i < text.length; i++) { hash = (hash * 31 + text.charCodeAt(i)) | 0; }
            return { title: title.innerText || title.textContent || '', bodyLength: text.length, bodyHash: hash };
        ";
    }
}

namespace WebScrape
{
    /// <summary>
    /// What a page showed when no chapter could be read from it, for the run log: so a stop on a machine nobody is
    /// watching (the Unraid container) says which check failed instead of only "couldn't find the chapter".
    /// </summary>
    public sealed record PageReport(string ReadyState, string PageTitle, string? TitleText, int? BodyTextLength, bool NotReady, string TextStart)
    {
        /// <summary>
        /// JavaScript returning the report's fields. arguments[0] = title XPath, arguments[1] = body XPath,
        /// arguments[2] = not-ready CSS selector ('' = none).
        /// </summary>
        public const string Script = @"
            var find = function (xpath) {
                try { return document.evaluate(xpath, document, null, XPathResult.FIRST_ORDERED_NODE_TYPE, null).singleNodeValue; }
                catch (e) { return null; }
            };
            var title = find(arguments[0]);
            var body = find(arguments[1]);
            var text = (document.body && document.body.innerText) || '';
            return {
                readyState: document.readyState,
                pageTitle: document.title || '',
                titleText: title ? (title.innerText || title.textContent || '') : null,
                bodyTextLength: body ? (body.textContent || '').trim().length : -1,
                notReady: !!(arguments[2] && document.querySelector(arguments[2])),
                textStart: text.replace(/\s+/g, ' ').trim().slice(0, 200)
            };
        ";

        /// <summary>The report from what Script returned (missing fields read as empty).</summary>
        public static PageReport From(IDictionary<string, object?>? found)
        {
            string Text(string key) => found != null && found.TryGetValue(key, out var v) && v != null ? v.ToString() ?? "" : "";
            var titleText = found != null && found.TryGetValue("titleText", out var t) && t != null ? t.ToString() : null;
            var length = int.TryParse(Text("bodyTextLength"), out var n) && n >= 0 ? n : (int?)null;
            var notReady = found != null && found.TryGetValue("notReady", out var r) && r is true;
            return new PageReport(Text("readyState"), Text("pageTitle"), titleText, length, notReady, Text("textStart"));
        }

        /// <summary>One line: page state, tab title, what each XPath found, the loading placeholder, how the text starts.</summary>
        public string Describe()
        {
            var parts = new List<string>
            {
                ReadyState == "complete" ? "page loaded" : $"page still loading (readyState '{ReadyState}')",
                $"tab title '{Shorten(PageTitle, 80)}'",
                TitleText == null ? "title XPath: no match" : $"title XPath: '{Shorten(TitleText.Replace('\n', ' ').Trim(), 80)}'",
                BodyTextLength == null ? "body XPath: no match" : $"body XPath: {BodyTextLength} chars of text",
            };
            if (NotReady) { parts.Add("loading placeholder showing"); }
            parts.Add(TextStart.Length == 0 ? "no visible text" : $"page text starts '{Shorten(TextStart, 200)}'");
            return string.Join("; ", parts);
        }

        private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 3)] + "...";
    }
}

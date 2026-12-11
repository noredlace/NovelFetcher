using System.Net;
using System.Text.RegularExpressions;

namespace WebScrape
{
    /// <summary>One saved chapter in a volume's chapter list.</summary>
    public sealed record ChapterRow(int Number, string Title, string Url, DateTime SavedAt, long Size);

    /// <summary>A saved chapter opened for reading: its cleaned body (as it goes into the EPUB) and its neighbours.</summary>
    public sealed record ChapterView(ChapterRecord Chapter, string BodyHtml, int TextLength, int? Previous, int? Next);

    /// <summary>
    /// The web UI's chapter viewer: a volume's saved chapters, and one chapter's text to review cleanup and spot bad saves.
    /// Reads only (creates no folders, never touches state.json).
    /// </summary>
    public static class ChapterViewer
    {
        private static readonly Regex ChapterFileName = new(@"^\d+\.xhtml$");

        /// <summary>The saved chapters that go into the volume starting at `firstChapter` (chapter 0 goes in volume 1).</summary>
        public static IReadOnlyList<ChapterRow> ChaptersIn(string novelsRoot, string novelIdentifier, int firstChapter)
        {
            if (!IsSafeIdentifier(novelIdentifier)) { return Array.Empty<ChapterRow>(); }
            var state = NovelStore.ReadState(novelsRoot, novelIdentifier);
            if (state == null) { return Array.Empty<ChapterRow>(); }

            var bucket = EpubBuilder.BucketOf(firstChapter);
            var chaptersDirectory = Path.Combine(novelsRoot, novelIdentifier, "chapters");
            return state.Chapters
                .Where(c => EpubBuilder.BucketOf(c.Number) == bucket)
                .OrderBy(c => c.Number)
                .Select(c => new ChapterRow(c.Number, c.Title, c.Url, c.SavedAt, SizeOf(chaptersDirectory, c.File)))
                .ToList();
        }

        /// <summary>One saved chapter with its neighbours in the whole novel, or null if it isn't saved (or its file is missing).</summary>
        public static ChapterView? Read(string novelsRoot, string novelIdentifier, int number)
        {
            if (!IsSafeIdentifier(novelIdentifier)) { return null; }
            var state = NovelStore.ReadState(novelsRoot, novelIdentifier);
            var chapters = state?.Chapters.OrderBy(c => c.Number).ToList();
            var index = chapters?.FindIndex(c => c.Number == number) ?? -1;
            if (chapters == null || index < 0) { return null; }

            var record = chapters[index];
            var chaptersDirectory = Path.Combine(novelsRoot, novelIdentifier, "chapters");
            if (!ChapterFileName.IsMatch(record.File) || !File.Exists(Path.Combine(chaptersDirectory, record.File))) { return null; }

            var body = NovelStore.ReadChapterBody(chaptersDirectory, record);
            return new ChapterView(record, body, TextLength(body),
                index > 0 ? chapters[index - 1].Number : null,
                index < chapters.Count - 1 ? chapters[index + 1].Number : null);
        }

        /// <summary>
        /// A whole HTML page for the viewer's sandboxed iframe: the chapter body with the novel's own CSS (as in the EPUB)
        /// on top of a plain readable style. The body is the site's HTML, so the UI shows it only in a sandbox (no scripts).
        /// </summary>
        public static string Document(string title, string bodyHtml, string css)
        {
            return $@"<!doctype html>
<html><head><meta charset=""utf-8"" /><title>{WebUtility.HtmlEncode(title)}</title>
<style>
  :root {{ color-scheme: light dark; }}
  body {{ font-family: Georgia, 'Times New Roman', serif; font-size: 1.05rem; line-height: 1.6; max-width: 42rem; margin: 1rem auto; padding: 0 1rem; }}
  img {{ max-width: 100%; height: auto; }}
</style>
{(string.IsNullOrWhiteSpace(css) ? "" : $"<style>{css}</style>")}
</head><body>
{bodyHtml}
</body></html>";
        }

        /// <summary>Characters of text in the HTML (tags dropped, entities decoded, runs of whitespace counted once).</summary>
        public static int TextLength(string html)
        {
            var text = WebUtility.HtmlDecode(Regex.Replace(html, "<[^>]*>", " "));
            return Regex.Replace(text, @"\s+", " ").Trim().Length;
        }

        private static long SizeOf(string chaptersDirectory, string file)
        {
            if (!ChapterFileName.IsMatch(file)) { return 0; }
            var info = new FileInfo(Path.Combine(chaptersDirectory, file));
            return info.Exists ? info.Length : 0;
        }

        private static bool IsSafeIdentifier(string id) =>
            id.Length > 0 && id.IndexOfAny(new[] { '/', '\\' }) < 0 && !id.Contains("..");
    }
}

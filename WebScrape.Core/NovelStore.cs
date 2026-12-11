using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace WebScrape
{
    /// <summary>One saved chapter, as recorded in state.json.</summary>
    public class ChapterRecord
    {
        public int Number { get; set; }
        public string Title { get; set; } = "";
        public string Url { get; set; } = "";
        public string File { get; set; } = "";
        public DateTime SavedAt { get; set; }
    }

    /// <summary>Scraping progress for one novel (novels/&lt;NovelIdentifier&gt;/state.json).</summary>
    public class NovelState
    {
        public string NovelIdentifier { get; set; } = "";
        public int LastChapterNumber { get; set; }
        public string LastChapterUrl { get; set; } = "";
        public string LastChapterTitle { get; set; } = "";
        public DateTime UpdatedAt { get; set; }
        public List<ChapterRecord> Chapters { get; set; } = new List<ChapterRecord>();

        /// <summary>Volume EPUB file names (in epub/) built but not yet uploaded to Calibre; retried each run.</summary>
        public List<string> PendingUploads { get; set; } = new List<string>();

        /// <summary>
        /// A chapter has been saved, so a run resumes from LastChapterUrl. Not LastChapterNumber &gt; 0: a novel can start at
        /// chapter 0 (a numbered prologue, e.g. Asura Scans).
        /// </summary>
        [JsonIgnore]
        public bool HasProgress => LastChapterUrl.Length > 0;
    }

    /// <summary>
    /// Permanent per-novel storage:
    ///   novels/&lt;NovelIdentifier&gt;/state.json       progress (last chapter, list of saved chapters)
    ///   novels/&lt;NovelIdentifier&gt;/chapters/00001.xhtml cleaned chapters
    ///   novels/&lt;NovelIdentifier&gt;/epub/*.epub          built 100-chapter buckets
    /// </summary>
    public class NovelStore
    {
        public string NovelDirectory { get; }
        public string ChaptersDirectory { get; }
        public string EpubDirectory { get; }
        public string StatePath { get; }

        public NovelStore(string novelIdentifier) : this(novelIdentifier, RootDirectory) { }

        /// <summary>Store under a given novels folder instead of the default (tests; later the UI's data-folder setting).</summary>
        public NovelStore(string novelIdentifier, string rootDirectory)
        {
            NovelDirectory = Path.Combine(rootDirectory, novelIdentifier);
            ChaptersDirectory = Path.Combine(NovelDirectory, "chapters");
            EpubDirectory = Path.Combine(NovelDirectory, "epub");
            StatePath = Path.Combine(NovelDirectory, "state.json");
            Directory.CreateDirectory(ChaptersDirectory);
            Directory.CreateDirectory(EpubDirectory);
        }

        /// <summary>
        /// The novels/ folder: WEBSCRAPE_NOVELS_DIR if set, otherwise next to WebScrape.sln
        /// (found by walking up from the build output folder).
        /// </summary>
        public static string RootDirectory
        {
            get
            {
                var overrideDir = Environment.GetEnvironmentVariable("WEBSCRAPE_NOVELS_DIR");
                if (!string.IsNullOrWhiteSpace(overrideDir)) { return overrideDir; }
                return Path.Combine(FindRepoRoot(), "novels");
            }
        }

        /// <summary>The repository root: the folder holding WebScrape.sln, found by walking up from the app folder.</summary>
        public static string FindRepoRoot()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "WebScrape.sln")))
            {
                dir = dir.Parent;
            }
            return dir?.FullName
                ?? throw new InvalidOperationException("Could not find WebScrape.sln above the app folder. Set WEBSCRAPE_NOVELS_DIR to choose where novels/ goes.");
        }

        public NovelState? LoadState()
        {
            if (!File.Exists(StatePath)) { return null; }
            return JsonConvert.DeserializeObject<NovelState>(File.ReadAllText(StatePath));
        }

        /// <summary>
        /// A novel's saved progress without creating anything (the constructor creates the novel's folders, which
        /// `list` mustn't do for novels that never ran). Null if it has no state.json yet.
        /// </summary>
        public static NovelState? ReadState(string novelsRoot, string novelIdentifier)
        {
            var path = Path.Combine(novelsRoot, novelIdentifier, "state.json");
            return File.Exists(path) ? JsonConvert.DeserializeObject<NovelState>(File.ReadAllText(path)) : null;
        }

        /// <summary>Write state.json atomically (temp file + replace) so a crash can't leave it half-written.</summary>
        public void SaveState(NovelState state)
        {
            state.UpdatedAt = DateTime.Now;
            state.Chapters = state.Chapters.OrderBy(c => c.Number).ToList();
            var tempPath = StatePath + ".tmp";
            File.WriteAllText(tempPath, JsonConvert.SerializeObject(state, Formatting.Indented));
            File.Move(tempPath, StatePath, overwrite: true);
        }

        /// <summary>Save a chapter's cleaned HTML and record it in the state (replacing any earlier copy of that chapter number).</summary>
        public ChapterRecord SaveChapter(NovelState state, int number, string title, string url, string bodyHtml)
        {
            var fileName = $"{number:00000}.xhtml";
            File.WriteAllText(Path.Combine(ChaptersDirectory, fileName), ToXhtml(title, bodyHtml));

            var record = new ChapterRecord { Number = number, Title = title, Url = url, File = fileName, SavedAt = DateTime.Now };
            state.Chapters.RemoveAll(c => c.Number == number);
            state.Chapters.Add(record);

            if (number >= state.LastChapterNumber)
            {
                state.LastChapterNumber = number;
                state.LastChapterUrl = url;
                state.LastChapterTitle = title;
            }
            return record;
        }

        /// <summary>Read back a saved chapter's body HTML (what goes into the EPUB).</summary>
        public string LoadChapterBody(ChapterRecord record) => ReadChapterBody(ChaptersDirectory, record);

        /// <summary>A saved chapter's body HTML as it goes into the EPUB, without creating any folders (the chapter viewer).</summary>
        public static string ReadChapterBody(string chaptersDirectory, ChapterRecord record)
        {
            // Strip invisible characters again on the way out, so chapters saved before a filter
            // improvement are cleaned when the EPUB is rebuilt (no re-scrape needed).
            return Novel.CleanChapterHtml(ExtractBody(File.ReadAllText(Path.Combine(chaptersDirectory, record.File))));
        }

        public static string ExtractBody(string xhtml)
        {
            var match = Regex.Match(xhtml, @"<body[^>]*>([\s\S]*)</body>", RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value.Trim() : xhtml;
        }

        private static string ToXhtml(string title, string bodyHtml)
        {
            var safeTitle = System.Net.WebUtility.HtmlEncode(title);
            return $@"<?xml version='1.0' encoding='utf-8'?>
<html xmlns=""http://www.w3.org/1999/xhtml"">
<head>
  <title>{safeTitle}</title>
</head>
<body>
{bodyHtml}
</body>
</html>";
        }

        /// <summary>
        /// Chapter number from a title like "Chapter 501" or "Chapter 12. Some Name"; null if there's no number.
        /// </summary>
        public static int? ParseChapterNumber(string title)
        {
            var match = Regex.Match(title, @"chapter\s*(\d+)", RegexOptions.IgnoreCase);
            if (!match.Success) { match = Regex.Match(title, @"^\s*(\d+)\b"); }
            return match.Success ? int.Parse(match.Groups[1].Value) : null;
        }

        /// <summary>
        /// One-time import of an old timestamped output folder ("00001 - Chapter 1.xhtml" files) into this store.
        /// urlPattern builds each chapter's URL, with {n} replaced by the chapter number.
        /// </summary>
        public int ImportLegacyFolder(NovelState state, string folder, string urlPattern, IScrapeLog log)
        {
            var imported = 0;
            foreach (var path in Directory.GetFiles(folder, "*.xhtml").OrderBy(p => p))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                var match = Regex.Match(name, @"^(\d+) - (.+)$");
                if (!match.Success) { log.Warn(state.NovelIdentifier, $"skipping {Path.GetFileName(path)} (unexpected name)"); continue; }

                var title = match.Groups[2].Value.Trim();
                var number = ParseChapterNumber(title) ?? int.Parse(match.Groups[1].Value);
                var body = ExtractBody(File.ReadAllText(path));
                SaveChapter(state, number, title, urlPattern.Replace("{n}", number.ToString()), body);
                imported++;
            }
            return imported;
        }
    }
}

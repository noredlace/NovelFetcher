using System.IO.Compression;
using System.Net;
using System.Text;
using QuickEPUB;

namespace WebScrape
{
    /// <summary>
    /// Builds 100-chapter "bucket" EPUBs from saved chapters.
    /// Bucket titles always use the full range, e.g. "Name (501 - 600)", even when only partly filled,
    /// so re-uploading a growing bucket replaces the same Calibre book instead of creating a new one.
    /// </summary>
    public static class EpubBuilder
    {
        public const int BucketSize = 100;

        /// <summary>0-based bucket index for a chapter number (chapters 1-100 = 0, 101-200 = 1, ...).</summary>
        public static int BucketOf(int chapterNumber) => Math.Max(0, chapterNumber - 1) / BucketSize;

        public static (int First, int Last) RangeOf(int bucket) => (bucket * BucketSize + 1, (bucket + 1) * BucketSize);

        /// <summary>
        /// The saved chapters that go in a bucket, in order. Uses BucketOf, so volume 1 also gets a chapter 0 (a prologue
        /// numbered 0, e.g. Asura Scans) even though its title range is 1 - 100.
        /// </summary>
        public static List<ChapterRecord> ChaptersIn(IEnumerable<ChapterRecord> saved, int bucket) =>
            saved.Where(c => BucketOf(c.Number) == bucket).OrderBy(c => c.Number).ToList();

        /// <summary>The "how full is this volume" line for the description (chapters must be ChaptersIn's result, not empty).</summary>
        public static string Fullness(IReadOnlyList<ChapterRecord> chapters, int bucket, DateTime updated)
        {
            var (first, last) = RangeOf(bucket);
            var inRange = chapters.Count(c => c.Number >= first && c.Number <= last);
            return inRange == BucketSize
                ? $"Chapters {chapters[0].Number}–{last} (complete, {chapters.Count} chapters). Last updated {updated:yyyy-MM-dd}."
                : $"Chapters {chapters[0].Number}–{chapters[^1].Number} of {first}–{last} ({chapters.Count} of {BucketSize}). Last updated {updated:yyyy-MM-dd}.";
        }

        /// <summary>Rebuild the given buckets; returns the paths of the EPUBs written.</summary>
        public static List<string> BuildBuckets(Novel novel, NovelStore store, NovelState state, IEnumerable<int> buckets, IScrapeLog log)
        {
            var written = new List<string>();
            foreach (var bucket in buckets.Distinct().OrderBy(b => b))
            {
                var path = BuildBucket(novel, store, state, bucket, log);
                if (path != null) { written.Add(path); }
            }
            return written;
        }

        public static List<string> BuildAllBuckets(Novel novel, NovelStore store, NovelState state, IScrapeLog log)
        {
            return BuildBuckets(novel, store, state, state.Chapters.Select(c => BucketOf(c.Number)), log);
        }

        private static string? BuildBucket(Novel novel, NovelStore store, NovelState state, int bucket, IScrapeLog log)
        {
            var (first, last) = RangeOf(bucket);
            var chapters = ChaptersIn(state.Chapters, bucket);
            if (chapters.Count == 0) { return null; }

            var volume = bucket + 1;
            var title = $"{novel.NovelName} ({first} - {last})";
            var epub = new Epub(title, novel.Author) { UID = $"webscrape-{novel.NovelIdentifier}-{first}-{last}" };

            var hasCss = !string.IsNullOrWhiteSpace(novel.CSS);
            if (hasCss)
            {
                epub.AddResource("style.css", EpubResourceType.CSS, new MemoryStream(Encoding.UTF8.GetBytes(novel.CSS)));
            }

            var cover = CoverGenerator.CreatePng(novel.NovelName, novel.Author, volume, first, last);
            epub.AddResource("cover.png", EpubResourceType.PNG, new MemoryStream(cover), true);

            foreach (var chapter in chapters)
            {
                var body = store.LoadChapterBody(chapter);
                WarnIfNotXml(novel, chapter, body, log);
                epub.AddSection(chapter.Title, body, hasCss ? "style.css" : null);
            }

            // Description: how full the bucket is, so a partly filled "(501 - 600)" is clear in Calibre.
            var fullness = Fullness(chapters, bucket, DateTime.Now);
            var description = string.IsNullOrWhiteSpace(novel.Summary) ? fullness : novel.Summary.Trim() + "\n\n" + fullness;

            // QuickEPUB closes the stream it exports to, so copy the bytes into a fresh, writable stream.
            byte[] exported;
            using (var exportStream = new MemoryStream())
            {
                epub.Export(exportStream);
                exported = exportStream.ToArray();
            }
            using var buffer = new MemoryStream();
            buffer.Write(exported, 0, exported.Length);
            AddCalibreMetadata(buffer, description, novel.NovelName, volume);

            var fileName = novel.ReplaceInvalidChars(title) + ".epub";
            var path = Path.Combine(store.EpubDirectory, fileName);
            var tempPath = path + ".tmp";
            File.WriteAllBytes(tempPath, buffer.ToArray());
            File.Move(tempPath, path, overwrite: true);

            log.Info(novel.NovelIdentifier, $"Built {fileName}: {chapters.Count} chapter(s), {fullness}");
            return path;
        }

        /// <summary>
        /// EPUB chapters are XHTML, which strict readers (Kobo's .epub renderer, epubcheck) parse as XML.
        /// Novel.CleanChapterHtml fixes the HTML-isms we know about; this flags anything else so it gets noticed.
        /// </summary>
        private static void WarnIfNotXml(Novel novel, ChapterRecord chapter, string body, IScrapeLog log)
        {
            try
            {
                System.Xml.Linq.XElement.Parse("<div>" + body + "</div>");
            }
            catch (System.Xml.XmlException ex)
            {
                log.Warn(novel.NovelIdentifier, $"chapter {chapter.Number} ({chapter.File}) isn't valid XML, strict e-readers may fail on it: {ex.Message}");
            }
        }

        /// <summary>
        /// QuickEPUB can't set a description or series, so add them to the EPUB's OPF metadata after export:
        /// dc:description, plus calibre:series / calibre:series_index, which Calibre reads when adding the book.
        /// </summary>
        private static void AddCalibreMetadata(MemoryStream epubStream, string description, string series, int seriesIndex)
        {
            epubStream.Position = 0;
            using (var zip = new ZipArchive(epubStream, ZipArchiveMode.Update, leaveOpen: true))
            {
                var opfEntry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidOperationException("Exported EPUB has no .opf file.");

                string opf;
                using (var reader = new StreamReader(opfEntry.Open())) { opf = reader.ReadToEnd(); }

                var extra =
                    $"    <dc:description>{WebUtility.HtmlEncode(description)}</dc:description>\n" +
                    $"    <meta name=\"calibre:series\" content=\"{WebUtility.HtmlEncode(series)}\"/>\n" +
                    $"    <meta name=\"calibre:series_index\" content=\"{seriesIndex}\"/>\n  ";
                var closeTag = opf.IndexOf("</metadata>", StringComparison.Ordinal);
                if (closeTag < 0) { throw new InvalidOperationException("Exported EPUB's .opf has no </metadata>."); }
                opf = opf.Insert(closeTag, extra);

                var entryName = opfEntry.FullName;
                opfEntry.Delete();
                var newEntry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                using var writer = new StreamWriter(newEntry.Open(), new UTF8Encoding(false));
                writer.Write(opf);
            }
            epubStream.Position = 0;
        }
    }
}

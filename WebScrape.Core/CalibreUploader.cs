using System.IO.Compression;
using System.Net;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;

namespace WebScrape
{
    /// <summary>Title, author, Calibre series and description read from an EPUB's .opf metadata.</summary>
    public sealed record EpubMetadata(string Title, string Author, string Series, string SeriesIndex, string Description = "")
    {
        public static EpubMetadata Read(string epubPath)
        {
            string opf;
            using (var zip = ZipFile.OpenRead(epubPath))
            {
                var entry = zip.Entries.FirstOrDefault(e => e.FullName.EndsWith(".opf", StringComparison.OrdinalIgnoreCase))
                    ?? throw new InvalidDataException("Not a valid EPUB: no .opf metadata file inside.");
                using var reader = new StreamReader(entry.Open());
                opf = reader.ReadToEnd();
            }
            return Parse(opf);
        }

        public static EpubMetadata Parse(string opf)
        {
            string? Match(string pattern)
            {
                var m = Regex.Match(opf, pattern);
                return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value.Trim()) : null;
            }

            var title = Match(@"<dc:title[^>]*>([^<]+)</dc:title>")
                ?? throw new InvalidDataException("Could not read the book title from the EPUB metadata.");
            return new EpubMetadata(
                title,
                Match(@"<dc:creator[^>]*>([^<]+)</dc:creator>") ?? "Unknown",
                Match(@"<meta\s+name=""calibre:series""\s+content=""([^""]*)""") ?? "",
                Match(@"<meta\s+name=""calibre:series_index""\s+content=""([^""]*)""") ?? "",
                ReadDescription(opf));
        }

        /// <summary>The dc:description text (it can span lines: the novel's summary, then "Chapters 501–505 of ..."); "" if none.</summary>
        private static string ReadDescription(string opf)
        {
            var m = Regex.Match(opf, @"<dc:description[^>]*>(.*?)</dc:description>", RegexOptions.Singleline);
            return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value).Trim() : "";
        }
    }

    public sealed record CalibreBook(int Id, string Title, string Authors);

    /// <summary>Upload options. Author overrides the EPUB's; AllowDuplicate only when the user explicitly asks.</summary>
    public sealed record UploadOptions(bool DryRun = false, string? Author = null, bool AllowDuplicate = false);

    /// <summary>What an upload would do: replace the book(s) with the same title + author, or add a new one.</summary>
    public sealed record UploadPlan(EpubMetadata Book, string Author, IReadOnlyList<int> ReplaceIds, IReadOnlyList<CalibreBook> Duplicates)
    {
        public bool IsReplace => ReplaceIds.Count > 0;
    }

    /// <summary>
    /// Uploads EPUBs to the Calibre server with calibredb: the project's only way to write to Calibre. Adds a new book,
    /// or replaces the EPUB of the book with the same title and author. Refuses uploads that would create a duplicate
    /// (same title, different author), unless AllowDuplicate. Never deletes books; the only metadata it changes is the
    /// description of the book an upload just replaced (so it shows the volume's current chapter range).
    /// </summary>
    public static class CalibreUploader
    {
        /// <summary>Calibre's automerge only replaces a book whose title AND author match; same title + other author = duplicate.</summary>
        public static UploadPlan Plan(EpubMetadata book, string? authorOverride, IEnumerable<CalibreBook> library)
        {
            var author = string.IsNullOrEmpty(authorOverride) ? book.Author : authorOverride;
            var sameTitle = library.Where(b => b.Title == book.Title).ToList();
            return new UploadPlan(
                book,
                author,
                sameTitle.Where(b => b.Authors == author).Select(b => b.Id).ToList(),
                sameTitle.Where(b => b.Authors != author).ToList());
        }

        /// <summary>Parse `calibredb list --fields title,authors --for-machine`.</summary>
        public static List<CalibreBook> ParseLibrary(string json) =>
            JArray.Parse(json).Select(b => new CalibreBook(
                (int?)b["id"] ?? 0,
                (string?)b["title"] ?? "",
                (string?)b["authors"] ?? "")).ToList();

        /// <summary>Upload one EPUB with this machine's settings. True if uploaded (or the dry run worked).</summary>
        public static bool Upload(string epubPath, UploadOptions options, Action<string> log)
        {
            var settings = CalibreSettings.Load();
            if (settings.Problem() is string problem) { log(problem); return false; }
            return Upload(epubPath, options, log, settings, new ProcessCalibredb(settings));
        }

        public static bool Upload(string epubPath, UploadOptions options, Action<string> log, CalibreSettings settings, ICalibredb calibredb)
        {
            try
            {
                return UploadOrThrow(epubPath, options, log, settings, calibredb);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException
                                          or System.ComponentModel.Win32Exception or Newtonsoft.Json.JsonException)
            {
                log($"Upload failed: {ex.Message}");
                return false;
            }
        }

        private static bool UploadOrThrow(string epubPath, UploadOptions options, Action<string> log, CalibreSettings settings, ICalibredb calibredb)
        {
            var file = new FileInfo(epubPath);
            if (!file.Exists) { log($"No such file: {epubPath}"); return false; }
            if (!file.Extension.Equals(".epub", StringComparison.OrdinalIgnoreCase))
            {
                log($"Only .epub files can be uploaded (got '{file.Extension}').");
                return false;
            }

            var book = EpubMetadata.Read(file.FullName);

            // Read-only check of what's there. All titles are fetched and compared here instead of a calibredb search
            // query, because titles have parentheses/quotes that get mangled in a query.
            var list = calibredb.Run(CalibredbCommands.ListTitles());
            if (list.ExitCode != 0)
            {
                log($"Could not read the library to check for an existing copy: {FirstLines(list.Error + list.Output)}");
                return false;
            }
            var plan = Plan(book, options.Author, ParseLibrary(list.Output));

            log($"File:     {file.FullName} ({file.Length / 1024.0 / 1024.0:0.##} MB)");
            log($"Title:    {book.Title}");
            log($"Author:   {plan.Author}{(plan.Author == "Unknown" ? "  (consider passing --author)" : "")}");
            if (book.Series.Length > 0) { log($"Series:   {book.Series} #{book.SeriesIndex}"); }
            log($"Target:   {settings.LibraryUrl}");
            log($"Login:    {settings.LoginDescription}");
            log(plan.IsReplace
                ? $"Existing: book id(s) {string.Join(", ", plan.ReplaceIds)} with this title and author -> its EPUB will be REPLACED"
                : "Existing: none with this title and author -> a NEW book will be added");
            foreach (var b in plan.Duplicates)
            {
                log($"WARNING:  book id {b.Id} has the same title but author '{b.Authors}' -> uploading will create a DUPLICATE. " +
                    $"Fix that book's author in Calibre first, or pass --author \"{b.Authors}\".");
            }

            if (options.DryRun) { log("Dry run: nothing uploaded."); return true; }

            if (plan.Duplicates.Count > 0 && !options.AllowDuplicate)
            {
                log($"Refusing to upload: it would create a duplicate of book id(s) {string.Join(", ", plan.Duplicates.Select(b => b.Id))}. " +
                    "Fix the author in Calibre, pass --author, or pass --allow-duplicate.");
                return false;
            }

            // Upload a copy with a neutral file name, so Calibre has nothing to guess from the name
            // ("... (1 - 500).epub" once became author "500)").
            var uploadDir = Path.Combine(Path.GetTempPath(), "calibre-upload-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(uploadDir);
            CalibredbResult add;
            try
            {
                var uploadFile = Path.Combine(uploadDir, "book.epub");
                File.Copy(file.FullName, uploadFile);
                add = calibredb.Run(CalibredbCommands.AddOrReplace(uploadFile, book.Title, plan.Author, book.Series, book.SeriesIndex));
            }
            finally
            {
                try { Directory.Delete(uploadDir, recursive: true); } catch (IOException) { }
            }

            foreach (var line in Lines(add.Output + "\n" + add.Error)) { log("  " + line); }
            if (add.ExitCode != 0)
            {
                log($"calibredb add failed (exit {add.ExitCode}). If the server refused the change, it likely needs a login with write permission.");
                return false;
            }
            if (plan.IsReplace) { UpdateDescription(book, plan, add.Output + "\n" + add.Error, log, calibredb); }
            log("Upload finished.");
            return true;
        }

        /// <summary>
        /// After a replace: --automerge overwrite swaps the EPUB file but keeps the book's old description, so a growing
        /// volume kept saying "Chapters 501–501". Set it to the new EPUB's description, only on the book(s) calibredb says
        /// it just merged into that were also matched by title + author beforehand. The only metadata the app changes
        /// (user-approved 2026-12-08). A failure here doesn't undo the upload (the file was replaced); it's logged.
        /// </summary>
        private static void UpdateDescription(EpubMetadata book, UploadPlan plan, string addOutput, Action<string> log, ICalibredb calibredb)
        {
            if (book.Description.Length == 0) { return; }
            var merged = MergedIds(addOutput).Where(plan.ReplaceIds.Contains).ToList();
            if (merged.Count == 0)
            {
                log("Note: calibredb didn't report which book it replaced, so the description wasn't updated.");
                return;
            }
            foreach (var id in merged)
            {
                var result = calibredb.Run(CalibredbCommands.SetDescription(id, book.Description));
                log(result.ExitCode == 0
                    ? $"Updated the description of book id {id}."
                    : $"WARNING: the EPUB was replaced, but updating the description of book id {id} failed: {FirstLines(result.Error + result.Output)}");
            }
        }

        /// <summary>The ids in calibredb add's "Merged book ids: 377, 378" line; none if it isn't there.</summary>
        public static IReadOnlyList<int> MergedIds(string addOutput)
        {
            var m = Regex.Match(addOutput, @"Merged book ids?:\s*([\d,\s]+)");
            return m.Success
                ? m.Groups[1].Value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(s => int.TryParse(s, out var id) ? id : 0).Where(id => id > 0).ToList()
                : Array.Empty<int>();
        }

        /// <summary>
        /// Upload every volume waiting in state.PendingUploads with this machine's settings. Successful ones are removed
        /// from the list (saved after each); failed ones stay and are retried on the next run. A dry run changes nothing.
        /// </summary>
        public static void UploadPending(NovelStore store, NovelState state, Action<string> log, bool dryRun = false)
        {
            if (state.PendingUploads.Count == 0) { return; }
            var settings = CalibreSettings.Load();
            if (settings.Problem() is string problem)
            {
                log($"{problem} Uploads stay queued.");
                return;
            }
            UploadPending(store, state, log, dryRun, settings, new ProcessCalibredb(settings));
        }

        public static void UploadPending(NovelStore store, NovelState state, Action<string> log, bool dryRun, CalibreSettings settings, ICalibredb calibredb)
        {
            foreach (var fileName in state.PendingUploads.ToList())
            {
                var path = Path.Combine(store.EpubDirectory, fileName);
                if (!File.Exists(path))
                {
                    if (dryRun) { log($"Pending upload {fileName} no longer exists; a real upload would drop it from the list."); continue; }
                    log($"Pending upload {fileName} no longer exists; dropping it from the list.");
                    state.PendingUploads.Remove(fileName);
                    store.SaveState(state);
                    continue;
                }

                log($"{(dryRun ? "Checking" : "Uploading")} {fileName} {(dryRun ? "against" : "to")} Calibre...");
                var ok = Upload(path, new UploadOptions(DryRun: dryRun), log, settings, calibredb);
                if (dryRun) { continue; }
                if (ok)
                {
                    state.PendingUploads.Remove(fileName);
                    store.SaveState(state);
                    log($"Uploaded {fileName}.");
                }
                else
                {
                    log($"Upload of {fileName} FAILED; it stays queued and will be retried on the next run.");
                }
            }
        }

        private static IEnumerable<string> Lines(string text) =>
            text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !string.IsNullOrWhiteSpace(l));

        private static string FirstLines(string text) => string.Join(" ", Lines(text).Take(5));
    }
}

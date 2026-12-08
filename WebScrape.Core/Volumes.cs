using System.IO.Compression;
using System.Text.RegularExpressions;

namespace WebScrape
{
    /// <summary>A built volume EPUB in novels/&lt;id&gt;/epub/.</summary>
    public sealed record VolumeFile(string FileName, long Size, DateTime Built, bool Pending, int? FirstChapter);

    /// <summary>
    /// The built volumes of a novel, and uploading chosen ones by hand (the web UI's per-volume Check / Upload buttons).
    /// Each upload goes through CalibreUploader.Upload (add or replace, duplicate refusal), like the queued ones.
    /// </summary>
    public static class Volumes
    {
        private static readonly Regex RangePattern = new(@"\((\d+) - \d+\)\.epub$");

        /// <summary>The novel's EPUBs in volume order, marking the ones queued for upload. Reads only (creates no folders).</summary>
        public static List<VolumeFile> List(string novelsRoot, string novelIdentifier)
        {
            var dir = Path.Combine(novelsRoot, novelIdentifier, "epub");
            if (!Directory.Exists(dir)) { return new List<VolumeFile>(); }
            var pending = NovelStore.ReadState(novelsRoot, novelIdentifier)?.PendingUploads ?? new List<string>();

            return new DirectoryInfo(dir).GetFiles("*.epub")
                .Select(f => new VolumeFile(f.Name, f.Length, f.LastWriteTime, pending.Contains(f.Name), FirstChapterOf(f.Name)))
                .OrderBy(v => v.FirstChapter ?? int.MaxValue).ThenBy(v => v.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>"Name (501 - 600).epub" -> 501; null for other names.</summary>
        public static int? FirstChapterOf(string fileName)
        {
            var match = RangePattern.Match(fileName);
            return match.Success ? int.Parse(match.Groups[1].Value) : null;
        }

        /// <summary>The full path of one built volume, or null if the name isn't a plain .epub name or there's no such file.</summary>
        public static string? PathOf(string novelsRoot, string novelIdentifier, string fileName)
        {
            if (!IsSafeName(fileName) || novelIdentifier.Length == 0 || novelIdentifier.IndexOfAny(new[] { '/', '\\' }) >= 0 || novelIdentifier.Contains("..")) { return null; }
            var path = Path.Combine(novelsRoot, novelIdentifier, "epub", fileName);
            return File.Exists(path) ? path : null;
        }

        /// <summary>All of a novel's built volumes as one zip (for downloading them at once). False if it has none.</summary>
        public static bool WriteZip(string novelsRoot, string novelIdentifier, Stream output)
        {
            var volumes = List(novelsRoot, novelIdentifier);
            if (volumes.Count == 0) { return false; }
            using var zip = new System.IO.Compression.ZipArchive(output, System.IO.Compression.ZipArchiveMode.Create, leaveOpen: true);
            foreach (var volume in volumes)
            {
                // EPUBs are already zip files, so storing them is as small as compressing them again, and faster.
                zip.CreateEntryFromFile(Path.Combine(novelsRoot, novelIdentifier, "epub", volume.FileName), volume.FileName,
                    System.IO.Compression.CompressionLevel.NoCompression);
            }
            return true;
        }

        /// <summary>A plain .epub file name, so a request can't reach outside the novel's epub folder.</summary>
        public static bool IsSafeName(string fileName) =>
            fileName.Length > 0
            && fileName.EndsWith(".epub", StringComparison.OrdinalIgnoreCase)
            && fileName.IndexOfAny(new[] { '/', '\\' }) < 0
            && !fileName.Contains("..")
            && fileName == Path.GetFileName(fileName);

        /// <summary>
        /// Upload (or with dryRun, check) the given volumes of a novel, one by one. A volume uploaded for real is taken off
        /// the upload queue if it was on it. `upload` does one file and says whether it worked (CalibreUploader.Upload in
        /// the app, a fake in tests).
        /// </summary>
        public static RunResult Upload(NovelStore store, IReadOnlyList<string> fileNames, bool dryRun, Func<string, bool> upload, Action<string> log)
        {
            var failed = 0;
            foreach (var fileName in fileNames)
            {
                var path = Path.Combine(store.EpubDirectory, fileName);
                if (!IsSafeName(fileName) || !File.Exists(path))
                {
                    log($"{fileName} isn't a built volume of this novel; skipped.");
                    failed++;
                    continue;
                }

                log($"{(dryRun ? "Checking" : "Uploading")} {fileName} {(dryRun ? "against" : "to")} Calibre...");
                if (!upload(path))
                {
                    log($"{(dryRun ? "Check" : "Upload")} of {fileName} FAILED.");
                    failed++;
                    continue;
                }
                if (dryRun) { continue; }

                // Re-read the state right before saving it (only the queue changes; one job per novel, so no run is writing it).
                var state = store.LoadState();
                if (state != null && state.PendingUploads.Remove(fileName))
                {
                    store.SaveState(state);
                    log($"Uploaded {fileName}; it's no longer queued.");
                }
                else
                {
                    log($"Uploaded {fileName}.");
                }
            }

            var count = fileNames.Count;
            var left = store.LoadState()?.PendingUploads.Count ?? 0;
            if (failed > 0)
            {
                return new RunResult { Outcome = RunOutcome.Stopped, Reason = $"{failed} of {count} volume(s) {(dryRun ? "failed the check" : "failed to upload")}", PendingUploads = left };
            }
            return new RunResult
            {
                Outcome = RunOutcome.Done,
                Reason = dryRun ? $"Dry run: {count} volume(s) checked" : $"Uploaded {count} volume(s)",
                PendingUploads = left,
            };
        }
    }
}

using System.Text;

namespace WebScrape
{
    /// <summary>One row of `list` (and later the UI's novel list): settings plus saved progress.</summary>
    public record NovelStatus(
        string Novel,
        bool Enabled,
        string Site,
        int ChaptersSaved,
        int LastChapter,
        DateTime? LastRun,
        bool Upload,
        int PendingUploads,
        string LastResult = "")
    {
        /// <summary>Status of every real novel (the blank template entry is skipped). Only reads; creates no folders.</summary>
        public static List<NovelStatus> For(IEnumerable<Novel> novels, SiteProfileSet sites, IRunHistory? history = null, string? novelsRoot = null)
        {
            novelsRoot ??= NovelStore.RootDirectory;
            return novels.Where(n => n.NovelIdentifier.Length > 0).Select(n =>
            {
                var state = NovelStore.ReadState(novelsRoot, n.NovelIdentifier);
                var last = history?.LastResult(n.NovelIdentifier);
                return new NovelStatus(
                    n.NovelIdentifier,
                    n.IsEnabled,
                    SiteLabel(n.Site, sites),
                    state?.Chapters.Count ?? 0,
                    state?.LastChapterNumber ?? 0,
                    state == null || state.UpdatedAt == default ? null : state.UpdatedAt,
                    n.UploadToCalibre,
                    state?.PendingUploads.Count ?? 0,
                    last == null ? "" : $"{last.Kind.ToString().ToLowerInvariant()}: {last.Summary}");
            }).ToList();
        }

        /// <summary>"Fenrirealm", "Fenrirealm (Custom)", "Fenrirealm (Custom, older)", "X (unknown site)" or "-" for no profile.</summary>
        public static string SiteLabel(string site, SiteProfileSet sites)
        {
            if (site.Length == 0) { return "-"; }
            if (!sites.HasSite(site)) { return $"{site} (unknown site)"; }
            if (!sites.Overrides.TryGetValue(site, out var o) || o.Mode != OverrideMode.Custom) { return site; }
            var stale = sites.Stock.TryGetValue(site, out var stock) && o.BasedOnVersion < stock.Version;
            return stale ? $"{site} (Custom, older)" : $"{site} (Custom)";
        }

        private static string Shorten(string text, int max) => text.Length <= max ? text : text[..(max - 3)] + "...";

        /// <summary>Plain-text table for the console. Last result is cut to 70 characters (the log file has the rest).</summary>
        public static string Table(IReadOnlyList<NovelStatus> rows)
        {
            var header = new[] { "Novel", "Enabled", "Site", "Chapters", "Last", "Last run", "Upload", "Pending", "Last result" };
            var cells = rows.Select(r => new[]
            {
                r.Novel,
                r.Enabled ? "yes" : "no",
                r.Site,
                r.ChaptersSaved.ToString(),
                r.ChaptersSaved > 0 ? r.LastChapter.ToString() : "-",
                r.LastRun?.ToString("yyyy-MM-dd HH:mm") ?? "never",
                r.Upload ? "yes" : "no",
                r.PendingUploads > 0 ? r.PendingUploads.ToString() : "-",
                Shorten(r.LastResult.Length > 0 ? r.LastResult : "-", 70),
            }).ToList();

            var widths = header.Select((h, i) => Math.Max(h.Length, cells.Count == 0 ? 0 : cells.Max(c => c[i].Length))).ToArray();
            var sb = new StringBuilder();
            void Line(string[] values) =>
                sb.AppendLine(string.Join("  ", values.Select((v, i) => v.PadRight(widths[i]))).TrimEnd());
            Line(header);
            Line(widths.Select(w => new string('-', w)).ToArray());
            foreach (var row in cells) { Line(row); }
            return sb.ToString();
        }
    }
}

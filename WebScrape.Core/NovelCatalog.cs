namespace WebScrape
{
    /// <summary>
    /// The novel list. Since ADR 0010 it lives in the database (`novels` table) and is edited in the web UI. On the
    /// first start it's seeded once from config/novels.json (the starter set in the repo, copied next to the program at
    /// build time) plus an older novels/novels.json in the data folder if there is one (same layering as before: an
    /// entry with the same NovelIdentifier replaces the stock one). After that the files aren't read. Site profiles are
    /// applied after loading.
    /// </summary>
    public static class NovelCatalog
    {
        public const string FileName = "novels.json";

        /// <summary>The starter set shipped with the app (seed for a fresh install).</summary>
        public static string StockPath => Path.Combine(AppContext.BaseDirectory, "config", FileName);
        /// <summary>The pre-database local list in the data folder; only read by the one-time import.</summary>
        public static string LocalPath => Path.Combine(NovelStore.RootDirectory, FileName);

        /// <summary>The novels in the database with site profiles applied: what the app runs. Logs site warnings.</summary>
        public static List<Novel> Load(AppDatabase db, SiteProfileSet sites, IScrapeLog? log = null) => ApplySites(LoadRaw(db), sites, log);

        /// <summary>The novels in the database exactly as stored (no site profiles applied), in list order.</summary>
        public static List<Novel> LoadRaw(AppDatabase db) =>
            db.All(AppDatabase.Novels).Select(row => ConfigJson.Parse<Novel>(row.Json, $"novel '{row.Key}' in {db.Path}")).ToList();

        /// <summary>Novels from the files `stockPath` plus `localPath` (if given and it exists), with `sites` applied (seed, tests).</summary>
        public static List<Novel> LoadFrom(string stockPath, string? localPath, SiteProfileSet sites, IScrapeLog? log = null) =>
            ApplySites(LoadRaw(stockPath, localPath), sites, log);

        /// <summary>
        /// Fill each novel's empty site settings from its site profile. A novel whose site doesn't exist (e.g. a stock site
        /// that only a newer build has) is kept but marked Unavailable with a warning, so the rest of the list still works.
        /// </summary>
        public static List<Novel> ApplySites(List<Novel> novels, SiteProfileSet sites, IScrapeLog? log = null)
        {
            foreach (var warning in sites.Warnings()) { log?.Warn("", warning); }
            foreach (var novel in novels)
            {
                if (novel.Site.Length == 0) { continue; }
                if (!sites.HasSite(novel.Site))
                {
                    novel.Unavailable = UnknownSiteReason(novel.Site, sites);
                    log?.Warn(novel.NovelIdentifier, $"Novel '{novel.NovelIdentifier}' can't run: {novel.Unavailable}");
                    continue;
                }
                novel.ApplySiteProfile(sites.Effective(novel.Site));
            }
            return novels;
        }

        public static string UnknownSiteReason(string site, SiteProfileSet sites) =>
            $"its site '{site}' isn't a known site profile ({string.Join(", ", sites.Names)}). Update the app if it's a new stock site, add the site on the Sites page, or pick another site in Edit.";

        /// <summary>Stock + local novel files exactly as written (no site profiles applied): what the import seeds from.</summary>
        public static List<Novel> LoadRaw(string stockPath, string? localPath)
        {
            var novels = ConfigJson.Read<List<Novel>>(stockPath) ?? throw new InvalidOperationException($"{stockPath} is empty.");
            CheckIdentifiers(novels, stockPath);

            if (localPath != null && File.Exists(localPath))
            {
                var local = ConfigJson.Read<List<Novel>>(localPath) ?? new List<Novel>();
                CheckIdentifiers(local, localPath);
                foreach (var novel in local)
                {
                    var index = novels.FindIndex(n => n.NovelIdentifier.Length > 0 && n.NovelIdentifier.Equals(novel.NovelIdentifier, StringComparison.OrdinalIgnoreCase));
                    if (index >= 0) { novels[index] = novel; } else { novels.Add(novel); }
                }
            }
            return novels;
        }

        /// <summary>The identifier is the novel's folder under novels/, so two novels sharing one would mix their chapters.</summary>
        private static void CheckIdentifiers(List<Novel> novels, string path)
        {
            var duplicate = novels.Where(n => n.NovelIdentifier.Length > 0)
                .GroupBy(n => n.NovelIdentifier, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
            if (duplicate != null)
            {
                throw new InvalidOperationException($"{path} has more than one novel with NovelIdentifier '{duplicate.Key}'.");
            }
        }
    }
}

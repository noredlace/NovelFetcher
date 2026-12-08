namespace WebScrape
{
    /// <summary>
    /// The novel list. Stock novels come from config/novels.json (in the repo, copied next to the program at build
    /// time). An optional novels/novels.json in the data folder (git-ignored) adds novels or replaces a stock one with the
    /// same NovelIdentifier, so local edits don't need a commit. Site profiles are applied after loading.
    /// </summary>
    public static class NovelCatalog
    {
        public const string FileName = "novels.json";

        public static string StockPath => Path.Combine(AppContext.BaseDirectory, "config", FileName);
        public static string LocalPath => Path.Combine(NovelStore.RootDirectory, FileName);

        /// <summary>Stock + local novels with site profiles applied: what the app runs. Logs override warnings.</summary>
        public static List<Novel> Load(IScrapeLog? log = null) => LoadFrom(StockPath, LocalPath, SiteProfileSet.Load(), log);

        /// <summary>Novels from `stockPath` plus `localPath` (if given and it exists), with `sites` applied.</summary>
        public static List<Novel> LoadFrom(string stockPath, string? localPath, SiteProfileSet sites, IScrapeLog? log = null)
        {
            foreach (var warning in sites.Warnings()) { log?.Warn("", warning); }

            var novels = LoadRaw(stockPath, localPath);
            foreach (var novel in novels)
            {
                if (novel.Site.Length == 0) { continue; }
                if (!sites.HasSite(novel.Site))
                {
                    throw new InvalidOperationException($"Novel '{novel.NovelIdentifier}' uses site '{novel.Site}', which isn't in {SiteProfileSet.StockFileName}.");
                }
                novel.ApplySiteProfile(sites.Effective(novel.Site));
            }
            return novels;
        }

        /// <summary>Stock + local novels exactly as written in the files (no site profiles applied).</summary>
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

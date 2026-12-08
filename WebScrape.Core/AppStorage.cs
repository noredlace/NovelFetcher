namespace WebScrape
{
    /// <summary>The pre-database files the one-time import reads (ADR 0010).</summary>
    public sealed record ImportSources(
        string StockNovels,
        string LocalNovels,
        string LocalSites,
        string Overrides,
        string SettingsFile,
        string? CalibreConfig,
        string NovelsRoot)
    {
        /// <summary>The app's own locations: the starter list next to the program, the rest in the data folder (and the repo's Calibre config).</summary>
        public static ImportSources ForApp() => new(
            NovelCatalog.StockPath, NovelCatalog.LocalPath, SiteProfileSet.LocalPath, SiteProfileSet.OverridesPath,
            AppSettings.FilePath, CalibreSettings.ConfigFilePath, NovelStore.RootDirectory);
    }

    /// <summary>Opening the app's database at startup: create it, back it up, import the old files once, and hook up the Calibre connection.</summary>
    public static class AppStorage
    {
        public const string ImportedKey = "imported_at";

        /// <summary>
        /// The app's database (novels/webscrape.db), ready to use. If it already existed it's first copied to
        /// webscrape.db.bak. The first time, the old JSON files are imported (and left as they were). Calibre uploads then
        /// read the saved connection through `protector`.
        /// </summary>
        public static AppDatabase Open(ISecretProtector protector, IScrapeLog log) => Open(AppDatabase.DefaultPath, ImportSources.ForApp(), protector, log);

        public static AppDatabase Open(string path, ImportSources sources, ISecretProtector protector, IScrapeLog log)
        {
            var db = new AppDatabase(path);
            var existed = File.Exists(db.Path);
            db.EnsureCreated();
            if (existed)
            {
                try { db.BackupTo(db.Path + ".bak"); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Microsoft.Data.Sqlite.SqliteException)
                {
                    log.Warn("", $"Couldn't back up {db.Path}: {ex.Message}");
                }
            }
            foreach (var line in ImportIfNew(db, sources, protector)) { log.Info("", line); }
            CalibreSettings.Stored = () => CalibreSettingsStore.Load(db, protector);
            return db;
        }

        /// <summary>
        /// The one-time import of the pre-database files, unless it already happened. Everything is read (and checked) first,
        /// then written in one go; each part only fills an empty table, so an interrupted import can simply run again.
        /// Returns what it did, for the log. The files aren't changed or deleted.
        /// </summary>
        public static IReadOnlyList<string> ImportIfNew(AppDatabase db, ImportSources from, ISecretProtector protector)
        {
            if (db.GetMeta(ImportedKey) != null) { return Array.Empty<string>(); }
            var done = new List<string>();
            var notRead = new List<string>();

            // Read everything first, so a broken file stops the import before anything is written.
            var novels = db.Count(AppDatabase.Novels) == 0
                ? NovelCatalog.LoadRaw(from.StockNovels, from.LocalNovels).Where(n => n.NovelIdentifier.Length > 0).ToList()
                : null;
            var sites = db.Count(AppDatabase.Sites) == 0 && File.Exists(from.LocalSites)
                ? ConfigJson.Read<Dictionary<string, SiteProfile>>(from.LocalSites) ?? new()
                : null;
            var overrides = db.Count(AppDatabase.SiteOverrides) == 0 && File.Exists(from.Overrides)
                ? ConfigJson.Read<Dictionary<string, SiteOverride>>(from.Overrides) ?? new()
                : null;
            var settingsFromFile = db.Count(AppDatabase.Settings) == 0 ? AppSettings.ReadFile(from.SettingsFile) : null;
            var calibre = from.CalibreConfig != null && File.Exists(from.CalibreConfig) && !CalibreSettingsStore.HasRow(db)
                ? CalibreSettings.FromConfigJson(File.ReadAllText(from.CalibreConfig))
                : null;
            // An imported Calibre config means Calibre was in use: keep uploads on.
            var settings = settingsFromFile;
            if (calibre != null && db.Count(AppDatabase.Settings) == 0)
            {
                settings ??= new AppSettings();
                settings.CalibreEnabled = true;
            }
            var results = new List<RunResult>();
            if (db.Count(AppDatabase.RunResults) == 0 && Directory.Exists(from.NovelsRoot))
            {
                foreach (var dir in Directory.GetDirectories(from.NovelsRoot))
                {
                    if (RunHistory.ReadLastRunFile(from.NovelsRoot, Path.GetFileName(dir)) is RunResult result && result.Novel.Length > 0)
                    {
                        results.Add(result);
                    }
                }
            }

            db.InTransaction((connection, transaction) =>
            {
                if (novels != null)
                {
                    for (var i = 0; i < novels.Count; i++)
                    {
                        AppDatabase.Put(connection, transaction, AppDatabase.Novels, novels[i].NovelIdentifier,
                            NovelEditor.ToJson(novels[i]).ToString(Newtonsoft.Json.Formatting.Indented), sort: i + 1);
                    }
                    var local = File.Exists(from.LocalNovels) ? $" plus {from.LocalNovels}" : "";
                    done.Add($"Imported {novels.Count} novel(s) from {from.StockNovels}{local}; the database is the novel list from now on.");
                    if (local.Length > 0) { notRead.Add(from.LocalNovels); }
                }
                if (sites != null)
                {
                    foreach (var (name, profile) in sites) { AppDatabase.Put(connection, transaction, AppDatabase.Sites, name, ConfigJson.Write(profile)); }
                    done.Add($"Imported {sites.Count} site(s) of yours from {from.LocalSites}.");
                    notRead.Add(from.LocalSites);
                }
                if (overrides != null)
                {
                    foreach (var (name, o) in overrides) { AppDatabase.Put(connection, transaction, AppDatabase.SiteOverrides, name, ConfigJson.Write(o)); }
                    done.Add($"Imported {overrides.Count} site override(s) from {from.Overrides}.");
                    notRead.Add(from.Overrides);
                }
                if (settings != null)
                {
                    AppDatabase.Put(connection, transaction, AppDatabase.Settings, AppSettings.Key, Newtonsoft.Json.JsonConvert.SerializeObject(settings, Newtonsoft.Json.Formatting.Indented));
                    if (settingsFromFile != null)
                    {
                        done.Add($"Imported the settings from {from.SettingsFile}.");
                        notRead.Add(from.SettingsFile);
                    }
                    if (settings.CalibreEnabled) { done.Add("Calibre uploads are on (a Calibre config was imported); turn them off on the Settings page if you like."); }
                }
                foreach (var result in results)
                {
                    AppDatabase.Put(connection, transaction, AppDatabase.RunResults, result.Novel, Newtonsoft.Json.JsonConvert.SerializeObject(result, Newtonsoft.Json.Formatting.Indented));
                }
                if (results.Count > 0) { done.Add($"Imported {results.Count} last result(s) from the novels' {RunHistory.LastRunFileName} files."); }
            });

            if (calibre != null)
            {
                CalibreSettingsStore.Import(db, protector, calibre);
                done.Add("Imported the Calibre connection from the old Calibre config file (password encrypted).");
                notRead.Add(from.CalibreConfig!);
            }

            db.SetMeta(ImportedKey, DateTimeOffset.Now.ToString("O"));
            if (notRead.Count > 0) { done.Add($"These files are no longer read (left as they were; delete them when you like): {string.Join(", ", notRead)}"); }
            return done;
        }
    }
}

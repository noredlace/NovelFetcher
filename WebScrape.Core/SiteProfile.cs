using Newtonsoft.Json;

namespace WebScrape
{
    /// <summary>
    /// Scraping settings shared by every novel on a site (XPaths, cleanup, lock and loading detection).
    /// Stock profiles live in config/sites.json (in the repo, copied next to the program at build time). A novel picks
    /// one by name (Novel.Site); anything the novel sets itself still wins. See ADR 0003.
    /// </summary>
    public class SiteProfile
    {
        /// <summary>
        /// The date this stock profile last changed, as yyyyMMdd (e.g. 20261206). Set it to the day's date in
        /// config/sites.json whenever the profile changes, so Custom overrides made against an older one get flagged.
        /// </summary>
        public int Version { get; set; }
        public string TitleXPath { get; set; } = "";
        public string BodyXPath { get; set; } = "";
        public string NextButtonXPath { get; set; } = "";
        public string[] ExcludedSelectors { get; set; } = Array.Empty<string>();
        public string LockedSelector { get; set; } = "";
        /// <summary>CSS selector for a loading placeholder inside the chapter body; while it matches, the chapter isn't loaded yet.</summary>
        public string NotReadySelector { get; set; } = "";
        public string CSS { get; set; } = "";
        /// <summary>Free-form notes (why a selector looks the way it does, old values kept for reference). Not used by the scraper.</summary>
        public List<string> Notes { get; set; } = new();
    }

    public enum OverrideMode
    {
        /// <summary>Use the stock profile; any stored override fields are kept but ignored.</summary>
        Default,
        /// <summary>Stock profile with the override's fields on top.</summary>
        Custom,
    }

    /// <summary>
    /// My own fix for a site whose layout changed before the stock profile caught up. Only the fields that differ are
    /// stored (null = follow the stock profile). Lives in the data folder (novels/site-overrides.json), not in the repo.
    /// </summary>
    public class SiteOverride
    {
        public OverrideMode Mode { get; set; } = OverrideMode.Custom;
        /// <summary>The stock profile's Version (yyyyMMdd) when this override was made. A later stock date means "try Default?".</summary>
        public int BasedOnVersion { get; set; }
        public string? TitleXPath { get; set; }
        public string? BodyXPath { get; set; }
        public string? NextButtonXPath { get; set; }
        public string[]? ExcludedSelectors { get; set; }
        public string? LockedSelector { get; set; }
        public string? NotReadySelector { get; set; }
        public string? CSS { get; set; }
        public List<string> Notes { get; set; } = new();
    }

    /// <summary>
    /// Stock profiles plus my overrides, resolved per site, plus my own sites: profiles made in the web UI for sites the
    /// stock list doesn't have. Stock profiles are read from config/sites.json (shipped with the app, so fixes arrive with
    /// updates); my sites and overrides are in the database (ADR 0010; before that novels/sites.json and
    /// novels/site-overrides.json, which the one-time import reads). My own sites are edited directly, so overrides only
    /// apply to stock sites. If one of my sites gets the same name as a stock site (one added in an update), it becomes a
    /// Custom override of it (or is dropped if I already have an override), with a warning.
    /// </summary>
    public class SiteProfileSet
    {
        public const string StockFileName = "sites.json";
        public const string OverridesFileName = "site-overrides.json";
        /// <summary>My own sites in the data folder; the same file name as the stock list, like novels.json.</summary>
        public const string LocalFileName = "sites.json";

        public IReadOnlyDictionary<string, SiteProfile> Stock { get; }
        public IReadOnlyDictionary<string, SiteOverride> Overrides { get; }
        public IReadOnlyDictionary<string, SiteProfile> Local { get; }

        /// <summary>My sites that turned out to share a name with a stock site, as (name, the override made from it or null if dropped).</summary>
        public IReadOnlyList<(string Site, SiteOverride? MadeOverride)> Clashes { get; }

        private readonly List<string> _clashWarnings = new();

        public SiteProfileSet(IDictionary<string, SiteProfile> stock, IDictionary<string, SiteOverride>? overrides = null, IDictionary<string, SiteProfile>? local = null)
        {
            Stock = new Dictionary<string, SiteProfile>(stock, StringComparer.OrdinalIgnoreCase);
            var overrideMap = new Dictionary<string, SiteOverride>(overrides ?? new Dictionary<string, SiteOverride>(), StringComparer.OrdinalIgnoreCase);
            var localMap = new Dictionary<string, SiteProfile>(local ?? new Dictionary<string, SiteProfile>(), StringComparer.OrdinalIgnoreCase);

            var clashes = new List<(string, SiteOverride?)>();
            foreach (var name in localMap.Keys.Where(Stock.ContainsKey).ToList())
            {
                var mine = localMap[name];
                localMap.Remove(name);
                var stockName = Stock.Keys.First(k => k.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (overrideMap.ContainsKey(name))
                {
                    clashes.Add((stockName, null));
                    _clashWarnings.Add($"Your site '{name}' is now a stock site, and you already have an override for it, so your site is dropped and the override is used.");
                    continue;
                }
                var made = OverrideFrom(mine);
                overrideMap[stockName] = made;
                clashes.Add((stockName, made));
                _clashWarnings.Add($"Your site '{name}' is now a stock site (version {SiteVersion.Format(Stock[stockName].Version)}); your settings became a Custom override of it. Try switching {stockName} to Default.");
            }
            Overrides = overrideMap;
            Local = localMap;
            Clashes = clashes;
        }

        /// <summary>My whole site as a Custom override (every field set), dated with the site's own Version.</summary>
        private static SiteOverride OverrideFrom(SiteProfile mine) => new()
        {
            Mode = OverrideMode.Custom,
            BasedOnVersion = mine.Version,
            TitleXPath = mine.TitleXPath,
            BodyXPath = mine.BodyXPath,
            NextButtonXPath = mine.NextButtonXPath,
            ExcludedSelectors = mine.ExcludedSelectors,
            LockedSelector = mine.LockedSelector,
            NotReadySelector = mine.NotReadySelector,
            CSS = mine.CSS,
            Notes = mine.Notes.Append($"Was your own site until it shipped as a stock site.").ToList(),
        };

        public static string StockPath => Path.Combine(AppContext.BaseDirectory, "config", StockFileName);
        /// <summary>The pre-database overrides file in the data folder; only read by the one-time import.</summary>
        public static string OverridesPath => Path.Combine(NovelStore.RootDirectory, OverridesFileName);
        /// <summary>The pre-database file of my own sites in the data folder; only read by the one-time import.</summary>
        public static string LocalPath => Path.Combine(NovelStore.RootDirectory, LocalFileName);

        /// <summary>Stock profiles from config/sites.json next to the program, plus my overrides and own sites from the database.</summary>
        public static SiteProfileSet Load(AppDatabase db) => LoadFrom(StockPath, db);

        /// <summary>
        /// Stock profiles from `stockPath` plus my overrides and own sites from the database. A site of mine that now
        /// clashes with a stock name is moved to the overrides table for good (see the class summary).
        /// </summary>
        public static SiteProfileSet LoadFrom(string stockPath, AppDatabase db)
        {
            var stock = ReadStock(stockPath);
            var overrides = db.All(AppDatabase.SiteOverrides).ToDictionary(
                r => r.Key, r => ConfigJson.Parse<SiteOverride>(r.Json, $"override '{r.Key}' in {db.Path}"), StringComparer.OrdinalIgnoreCase);
            var local = db.All(AppDatabase.Sites).ToDictionary(
                r => r.Key, r => ConfigJson.Parse<SiteProfile>(r.Json, $"site '{r.Key}' in {db.Path}"), StringComparer.OrdinalIgnoreCase);
            CheckVersions(overrides, local, db.Path);

            var set = new SiteProfileSet(stock, overrides, local);
            if (set.Clashes.Count > 0)
            {
                db.InTransaction((connection, transaction) =>
                {
                    foreach (var (site, made) in set.Clashes)
                    {
                        if (made != null) { AppDatabase.Put(connection, transaction, AppDatabase.SiteOverrides, site, ConfigJson.Write(made)); }
                        AppDatabase.Delete(connection, transaction, AppDatabase.Sites, site);
                    }
                });
            }
            return set;
        }

        /// <summary>Stock profiles from `stockPath`, plus overrides from `overridesPath` and my own sites from `localPath` if given and they exist.</summary>
        public static SiteProfileSet LoadFrom(string stockPath, string? overridesPath, string? localPath = null)
        {
            var stock = ReadStock(stockPath);
            var overrides = overridesPath != null && File.Exists(overridesPath)
                ? ConfigJson.Read<Dictionary<string, SiteOverride>>(overridesPath) ?? new()
                : new Dictionary<string, SiteOverride>();
            foreach (var (site, o) in overrides)
            {
                if (!SiteVersion.IsValid(o.BasedOnVersion))
                {
                    throw new InvalidOperationException($"{overridesPath}: '{site}' has BasedOnVersion {o.BasedOnVersion}; it must be the stock profile's Version (yyyyMMdd) when you made the override.");
                }
            }
            var local = localPath != null && File.Exists(localPath)
                ? ConfigJson.Read<Dictionary<string, SiteProfile>>(localPath) ?? new()
                : new Dictionary<string, SiteProfile>();
            foreach (var (site, profile) in local)
            {
                if (!SiteVersion.IsValid(profile.Version))
                {
                    throw new InvalidOperationException($"{localPath}: '{site}' has Version {profile.Version}; it must be the date it last changed, as yyyyMMdd (e.g. 20261206).");
                }
            }
            return new SiteProfileSet(stock, overrides, local);
        }

        private static Dictionary<string, SiteProfile> ReadStock(string stockPath)
        {
            var stock = ConfigJson.Read<Dictionary<string, SiteProfile>>(stockPath)
                ?? throw new InvalidOperationException($"{stockPath} is empty.");
            foreach (var (site, profile) in stock)
            {
                if (!SiteVersion.IsValid(profile.Version))
                {
                    throw new InvalidOperationException($"{stockPath}: '{site}' has Version {profile.Version}; it must be the date it last changed, as yyyyMMdd (e.g. 20261206).");
                }
            }
            return stock;
        }

        private static void CheckVersions(Dictionary<string, SiteOverride> overrides, Dictionary<string, SiteProfile> local, string source)
        {
            foreach (var (site, o) in overrides)
            {
                if (!SiteVersion.IsValid(o.BasedOnVersion))
                {
                    throw new InvalidOperationException($"{source}: override '{site}' has BasedOnVersion {o.BasedOnVersion}; it must be a yyyyMMdd date.");
                }
            }
            foreach (var (site, profile) in local)
            {
                if (!SiteVersion.IsValid(profile.Version))
                {
                    throw new InvalidOperationException($"{source}: site '{site}' has Version {profile.Version}; it must be a yyyyMMdd date.");
                }
            }
        }

        public bool HasSite(string site) => Stock.ContainsKey(site) || Local.ContainsKey(site);

        /// <summary>A site I made myself (novels/sites.json), not a stock one.</summary>
        public bool IsLocal(string site) => Local.ContainsKey(site);

        /// <summary>Every site a novel can use: stock ones, then my own, each alphabetical.</summary>
        public IReadOnlyList<string> Names =>
            Stock.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .Concat(Local.Keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase)).ToList();

        /// <summary>The profile a novel on this site gets: stock, with the override's fields on top when it's set to Custom.</summary>
        public SiteProfile Effective(string site)
        {
            if (Local.TryGetValue(site, out var mine)) { return mine; }
            if (!Stock.TryGetValue(site, out var stock))
            {
                throw new InvalidOperationException($"No site profile named '{site}'. Known: {string.Join(", ", Names)}.");
            }
            if (!Overrides.TryGetValue(site, out var o) || o.Mode != OverrideMode.Custom) { return stock; }

            return new SiteProfile
            {
                Version = stock.Version,
                TitleXPath = o.TitleXPath ?? stock.TitleXPath,
                BodyXPath = o.BodyXPath ?? stock.BodyXPath,
                NextButtonXPath = o.NextButtonXPath ?? stock.NextButtonXPath,
                ExcludedSelectors = o.ExcludedSelectors ?? stock.ExcludedSelectors,
                LockedSelector = o.LockedSelector ?? stock.LockedSelector,
                NotReadySelector = o.NotReadySelector ?? stock.NotReadySelector,
                CSS = o.CSS ?? stock.CSS,
                Notes = stock.Notes,
            };
        }

        /// <summary>
        /// Things worth telling the user before a run: Custom overrides made against an older stock profile (the stock
        /// one may have been fixed since), and overrides for sites that don't exist.
        /// </summary>
        public IEnumerable<string> Warnings()
        {
            foreach (var warning in _clashWarnings) { yield return warning; }
            foreach (var (site, o) in Overrides)
            {
                if (Local.ContainsKey(site))
                {
                    yield return $"{OverridesFileName} has an override for '{site}', which is your own site; it's ignored (edit the site itself).";
                }
                else if (!Stock.TryGetValue(site, out var stock))
                {
                    yield return $"{OverridesFileName} has an override for '{site}', which isn't a known site; it's ignored.";
                }
                else if (o.Mode == OverrideMode.Custom && o.BasedOnVersion < stock.Version)
                {
                    yield return $"Using your Custom override for {site}, made against the {SiteVersion.Format(o.BasedOnVersion)} profile; the stock one is now {SiteVersion.Format(stock.Version)}. Try switching {site} to Default.";
                }
            }
        }
    }

    /// <summary>Site profile versions are dates written as yyyyMMdd numbers (20261206), so "newer" is simply "later".</summary>
    public static class SiteVersion
    {
        public static bool IsValid(int version) =>
            DateTime.TryParseExact(version.ToString(), "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _);

        /// <summary>20261206 -> "2026-12-06" (or the raw number if it isn't a valid date).</summary>
        public static string Format(int version) =>
            IsValid(version) ? $"{version / 10000:0000}-{version / 100 % 100:00}-{version % 100:00}" : version.ToString();
    }

    /// <summary>JSON settings for the config files: unknown fields are an error (catches typos), lists replace the defaults.</summary>
    public static class ConfigJson
    {
        public static readonly JsonSerializerSettings Settings = new()
        {
            MissingMemberHandling = MissingMemberHandling.Error,
            ObjectCreationHandling = ObjectCreationHandling.Replace,
            Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() },
        };

        /// <summary>Parse one entry (e.g. a database row) with the same strict settings; `source` names it in errors.</summary>
        public static T Parse<T>(string json, string source)
        {
            try
            {
                return JsonConvert.DeserializeObject<T>(json, Settings) ?? throw new InvalidOperationException($"{source} is empty.");
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"Couldn't read {source}: {ex.Message}", ex);
            }
        }

        /// <summary>An entry as stored: indented, enums as names, null fields left out.</summary>
        public static string Write(object value) => JsonConvert.SerializeObject(value, new JsonSerializerSettings
        {
            Formatting = Formatting.Indented,
            NullValueHandling = NullValueHandling.Ignore,
            Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() },
        });

        public static T? Read<T>(string path)
        {
            try
            {
                return JsonConvert.DeserializeObject<T>(File.ReadAllText(path), Settings);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"Couldn't read {path}: {ex.Message}", ex);
            }
        }
    }
}

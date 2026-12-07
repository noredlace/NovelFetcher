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

    /// <summary>Stock profiles plus my overrides, resolved per site.</summary>
    public class SiteProfileSet
    {
        public const string StockFileName = "sites.json";
        public const string OverridesFileName = "site-overrides.json";

        public IReadOnlyDictionary<string, SiteProfile> Stock { get; }
        public IReadOnlyDictionary<string, SiteOverride> Overrides { get; }

        public SiteProfileSet(IDictionary<string, SiteProfile> stock, IDictionary<string, SiteOverride>? overrides = null)
        {
            Stock = new Dictionary<string, SiteProfile>(stock, StringComparer.OrdinalIgnoreCase);
            Overrides = new Dictionary<string, SiteOverride>(overrides ?? new Dictionary<string, SiteOverride>(), StringComparer.OrdinalIgnoreCase);
        }

        public static string StockPath => Path.Combine(AppContext.BaseDirectory, "config", StockFileName);
        public static string OverridesPath => Path.Combine(NovelStore.RootDirectory, OverridesFileName);

        /// <summary>Stock profiles from config/sites.json next to the program, plus overrides from the data folder if that file exists.</summary>
        public static SiteProfileSet Load() => LoadFrom(StockPath, OverridesPath);

        /// <summary>Stock profiles from `stockPath`, plus overrides from `overridesPath` if given and it exists.</summary>
        public static SiteProfileSet LoadFrom(string stockPath, string? overridesPath)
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
            return new SiteProfileSet(stock, overrides);
        }

        public bool HasSite(string site) => Stock.ContainsKey(site);

        /// <summary>The profile a novel on this site gets: stock, with the override's fields on top when it's set to Custom.</summary>
        public SiteProfile Effective(string site)
        {
            if (!Stock.TryGetValue(site, out var stock))
            {
                throw new InvalidOperationException($"No site profile named '{site}' in {StockFileName}. Known: {string.Join(", ", Stock.Keys)}.");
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
            foreach (var (site, o) in Overrides)
            {
                if (!Stock.TryGetValue(site, out var stock))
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

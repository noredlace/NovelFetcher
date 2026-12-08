using System.Text.RegularExpressions;
using System.Xml.XPath;
using Newtonsoft.Json;

namespace WebScrape
{
    /// <summary>
    /// The web UI's site pages: add and edit my own sites (novels/sites.json) and my overrides of stock sites
    /// (novels/site-overrides.json). Both files are in the data folder; config/sites.json in the repo is never written.
    /// </summary>
    public sealed class SiteEditor
    {
        /// <summary>Site names are keys novels refer to ("Site": "AsuraScans"), so keep them plain.</summary>
        private static readonly Regex NamePattern = new("^[A-Za-z0-9][A-Za-z0-9_-]*$");

        private readonly string _stockPath;
        private readonly string _overridesPath;
        private readonly string _localPath;

        public SiteEditor(string stockPath, string overridesPath, string localPath)
        {
            _stockPath = stockPath;
            _overridesPath = overridesPath;
            _localPath = localPath;
        }

        public static SiteEditor ForApp() => new(SiteProfileSet.StockPath, SiteProfileSet.OverridesPath, SiteProfileSet.LocalPath);

        public string LocalPath => _localPath;
        public string OverridesPath => _overridesPath;

        public SiteProfileSet Load() => SiteProfileSet.LoadFrom(_stockPath, _overridesPath, _localPath);

        /// <summary>What's wrong with one of my own sites, as messages for the form; empty when it can be saved.</summary>
        public IReadOnlyList<string> ValidateSite(string name, SiteProfile profile, bool isNew)
        {
            var problems = new List<string>();
            var sites = Load();
            if (name.Length == 0) { problems.Add("Name is required."); }
            else if (!NamePattern.IsMatch(name)) { problems.Add("Name can only use letters, digits, - and _ (novels refer to it by name)."); }
            else if (sites.Stock.ContainsKey(name)) { problems.Add($"'{name}' is a stock site; change it with an override instead."); }
            else if (isNew && sites.Local.ContainsKey(name)) { problems.Add($"You already have a site named '{name}'."); }
            else if (!isNew && !sites.Local.ContainsKey(name)) { problems.Add($"You have no site named '{name}' to edit."); }

            if (profile.TitleXPath.Length == 0) { problems.Add("Title XPath is required."); }
            if (profile.BodyXPath.Length == 0) { problems.Add("Body XPath is required."); }
            if (profile.NextButtonXPath.Length == 0) { problems.Add("Next button XPath is required."); }
            CheckXPaths(problems, profile.TitleXPath, profile.BodyXPath, profile.NextButtonXPath);
            return problems;
        }

        /// <summary>
        /// Save one of my own sites to novels/sites.json, with Version set to `today` (the date it last changed). Throws
        /// InvalidOperationException listing the problems when it isn't valid.
        /// </summary>
        public void SaveSite(string name, SiteProfile profile, bool isNew, DateTime today)
        {
            var problems = ValidateSite(name, profile, isNew);
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }

            profile.Version = int.Parse(today.ToString("yyyyMMdd"));
            ConfigJson.Update(_localPath, current =>
            {
                var sites = Read<SiteProfile>(current, _localPath);
                var key = sites.Keys.FirstOrDefault(k => k.Equals(name, StringComparison.OrdinalIgnoreCase)) ?? name;
                sites[key] = profile;
                return Write(sites);
            });
        }

        /// <summary>What's wrong with an override of a stock site; empty when it can be saved.</summary>
        public IReadOnlyList<string> ValidateOverride(string site, SiteOverride o)
        {
            var problems = new List<string>();
            var sites = Load();
            if (!sites.Stock.ContainsKey(site)) { problems.Add($"'{site}' isn't a stock site; only stock sites take overrides."); }
            CheckXPaths(problems, o.TitleXPath, o.BodyXPath, o.NextButtonXPath);
            return problems;
        }

        /// <summary>
        /// Save my override of a stock site to novels/site-overrides.json, with BasedOnVersion set to the stock profile's
        /// current Version (saving says "I checked it against this one"). Null fields follow the stock profile.
        /// </summary>
        public void SaveOverride(string site, SiteOverride o)
        {
            var problems = ValidateOverride(site, o);
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }

            o.BasedOnVersion = Load().Stock[site].Version;
            ConfigJson.Update(_overridesPath, current =>
            {
                var overrides = Read<SiteOverride>(current, _overridesPath);
                var key = overrides.Keys.FirstOrDefault(k => k.Equals(site, StringComparison.OrdinalIgnoreCase)) ?? site;
                overrides[key] = o;
                return Write(overrides);
            });
        }

        /// <summary>XPath 1.0 syntax check (what browsers run); null/empty ones are skipped.</summary>
        private static void CheckXPaths(List<string> problems, params string?[] xpaths)
        {
            foreach (var xpath in xpaths)
            {
                if (string.IsNullOrEmpty(xpath)) { continue; }
                try { XPathExpression.Compile(xpath); }
                catch (XPathException ex) { problems.Add($"'{xpath}' isn't a valid XPath: {ex.Message}"); }
            }
        }

        private static Dictionary<string, T> Read<T>(string? json, string path)
        {
            if (json == null) { return new Dictionary<string, T>(StringComparer.OrdinalIgnoreCase); }
            try
            {
                var read = JsonConvert.DeserializeObject<Dictionary<string, T>>(json, ConfigJson.Settings);
                return new Dictionary<string, T>(read ?? new Dictionary<string, T>(), StringComparer.OrdinalIgnoreCase);
            }
            catch (JsonException ex)
            {
                throw new InvalidOperationException($"Couldn't read {path}: {ex.Message}", ex);
            }
        }

        /// <summary>Indented, enums as names, null fields left out (an override's null = "follow the stock profile").</summary>
        private static string Write<T>(Dictionary<string, T> entries)
        {
            var settings = new JsonSerializerSettings
            {
                Formatting = Formatting.Indented,
                NullValueHandling = NullValueHandling.Ignore,
                Converters = { new Newtonsoft.Json.Converters.StringEnumConverter() },
            };
            return JsonConvert.SerializeObject(entries, settings) + Environment.NewLine;
        }
    }
}

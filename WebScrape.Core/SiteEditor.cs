using System.Text.RegularExpressions;
using System.Xml.XPath;
using Newtonsoft.Json;

namespace WebScrape
{
    /// <summary>
    /// The web UI's site pages: add and edit my own sites and my overrides of stock sites, in the database (ADR 0010).
    /// config/sites.json (the stock profiles, shipped with the app) is never written.
    /// </summary>
    public sealed class SiteEditor
    {
        /// <summary>Site names are keys novels refer to ("Site": "AsuraScans"), so keep them plain.</summary>
        private static readonly Regex NamePattern = new("^[A-Za-z0-9][A-Za-z0-9_-]*$");

        private readonly string _stockPath;
        private readonly AppDatabase _db;

        public SiteEditor(string stockPath, AppDatabase db)
        {
            _stockPath = stockPath;
            _db = db;
        }

        public static SiteEditor ForApp(AppDatabase db) => new(SiteProfileSet.StockPath, db);

        public SiteProfileSet Load() => SiteProfileSet.LoadFrom(_stockPath, _db);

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
        /// Save one of my own sites, with Version set to `today` (the date it last changed). Throws
        /// InvalidOperationException listing the problems when it isn't valid.
        /// </summary>
        public void SaveSite(string name, SiteProfile profile, bool isNew, DateTime today)
        {
            var problems = ValidateSite(name, profile, isNew);
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }

            profile.Version = int.Parse(today.ToString("yyyyMMdd"));
            _db.Put(AppDatabase.Sites, name, ConfigJson.Write(profile));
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
        /// Save my override of a stock site, with BasedOnVersion set to the stock profile's current Version (saving says
        /// "I checked it against this one"). Null fields follow the stock profile.
        /// </summary>
        public void SaveOverride(string site, SiteOverride o)
        {
            var problems = ValidateOverride(site, o);
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }

            var sites = Load();
            var stockName = sites.Stock.Keys.First(k => k.Equals(site, StringComparison.OrdinalIgnoreCase));
            o.BasedOnVersion = sites.Stock[stockName].Version;
            _db.Put(AppDatabase.SiteOverrides, stockName, ConfigJson.Write(o));
        }

        /// <summary>
        /// Switch an existing override between Default and Custom without editing it (the Sites list's switch). Keeps its
        /// fields and its BasedOnVersion, so a "stock changed since" flag stays until the override is saved from its page.
        /// False if the site has no override yet (there's nothing to switch on; it's made on the site's page).
        /// </summary>
        public bool SetOverrideMode(string site, OverrideMode mode)
        {
            var sites = Load();
            if (!sites.Stock.ContainsKey(site) || !sites.Overrides.TryGetValue(site, out var o)) { return false; }
            o.Mode = mode;
            var stockName = sites.Stock.Keys.First(k => k.Equals(site, StringComparison.OrdinalIgnoreCase));
            _db.Put(AppDatabase.SiteOverrides, stockName, ConfigJson.Write(o));
            return true;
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
    }
}

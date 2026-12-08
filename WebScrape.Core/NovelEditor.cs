using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WebScrape
{
    /// <summary>Where a novel's entry comes from.</summary>
    public enum NovelSource
    {
        /// <summary>No novel with that identifier.</summary>
        None,
        /// <summary>Only in the stock list (config/novels.json).</summary>
        Stock,
        /// <summary>Only in the local list (novels/novels.json).</summary>
        Local,
        /// <summary>In both; the local entry replaces the stock one.</summary>
        LocalReplacesStock,
    }

    /// <summary>
    /// Adds and edits novels for the web UI. Saves only to the local list (novels/novels.json in the data folder, git-ignored);
    /// the stock list in the repo is never written. Editing a stock novel saves a full local copy, which replaces the stock
    /// entry when the catalog loads (NovelCatalog.LoadRaw). Entries are written without fields that are at their defaults,
    /// like the stock file.
    /// </summary>
    public sealed class NovelEditor
    {
        /// <summary>The identifier is the novel's folder name under novels/, so keep it to plain letters, digits, - and _.</summary>
        private static readonly Regex IdentifierPattern = new("^[A-Za-z0-9][A-Za-z0-9_-]*$");
        private static readonly object FileLock = new();

        private readonly string _stockPath;
        private readonly string _localPath;
        private readonly SiteProfileSet _sites;

        public NovelEditor(string stockPath, string localPath, SiteProfileSet sites)
        {
            _stockPath = stockPath;
            _localPath = localPath;
            _sites = sites;
        }

        /// <summary>The app's own lists: config/novels.json next to the program and novels/novels.json in the data folder.</summary>
        public static NovelEditor ForApp(SiteProfileSet sites) => new(NovelCatalog.StockPath, NovelCatalog.LocalPath, sites);

        public string LocalPath => _localPath;

        /// <summary>A copy of the novel as written in the files (no site profile applied), to edit; null if there's none.</summary>
        public Novel? Load(string identifier) =>
            NovelCatalog.LoadRaw(_stockPath, _localPath).FirstOrDefault(n => Same(n.NovelIdentifier, identifier))?.Copy();

        public NovelSource SourceOf(string identifier)
        {
            var inStock = ReadList(_stockPath).Any(n => Same(n.NovelIdentifier, identifier));
            var inLocal = ReadList(_localPath).Any(n => Same(n.NovelIdentifier, identifier));
            return (inStock, inLocal) switch
            {
                (true, true) => NovelSource.LocalReplacesStock,
                (true, false) => NovelSource.Stock,
                (false, true) => NovelSource.Local,
                _ => NovelSource.None,
            };
        }

        /// <summary>What's wrong with the novel, as messages for the form; empty when it can be saved.</summary>
        public IReadOnlyList<string> Validate(Novel novel, bool isNew)
        {
            var problems = new List<string>();
            var id = novel.NovelIdentifier;

            if (id.Length == 0) { problems.Add("NovelIdentifier is required."); }
            else if (!IdentifierPattern.IsMatch(id)) { problems.Add("NovelIdentifier can only use letters, digits, - and _ (it's the novel's folder name)."); }
            else
            {
                var exists = NovelCatalog.LoadRaw(_stockPath, _localPath).Any(n => Same(n.NovelIdentifier, id));
                if (isNew && exists) { problems.Add($"There's already a novel with NovelIdentifier '{id}'."); }
                if (!isNew && !exists) { problems.Add($"There's no novel with NovelIdentifier '{id}' to edit."); }
            }

            if (novel.NovelName.Trim().Length == 0) { problems.Add("NovelName is required (it's the book title)."); }
            if (!IsWebUrl(novel.URL)) { problems.Add("URL must be a full http(s) link to the first chapter."); }
            if (novel.CoverImageURL.Length > 0 && !IsWebUrl(novel.CoverImageURL)) { problems.Add("CoverImageURL must be empty or a full http(s) link."); }
            if (novel.Loop < 1) { problems.Add("Loop (max new chapters per run) must be at least 1."); }
            if (novel.StartingChapterNumber < 0) { problems.Add("StartingChapterNumber can't be negative."); }
            if (novel.MinChapterTextLength < 0) { problems.Add("MinChapterTextLength can't be negative (0 turns the check off)."); }

            if (novel.Site.Length > 0)
            {
                if (!_sites.HasSite(novel.Site)) { problems.Add($"Site '{novel.Site}' isn't a known site profile ({string.Join(", ", _sites.Stock.Keys)})."); }
            }
            else
            {
                // Without a site profile, the novel has to say where the title, body and Next button are.
                if (novel.TitleXPath.Length == 0) { problems.Add("TitleXPath is required when the novel has no site profile."); }
                if (novel.BodyXPath.Length == 0) { problems.Add("BodyXPath is required when the novel has no site profile."); }
                if (novel.NextButtonXPath.Length == 0) { problems.Add("NextButtonXPath is required when the novel has no site profile."); }
            }
            return problems;
        }

        /// <summary>
        /// Saves the novel to the local list (replacing its local entry, or adding one). Throws InvalidOperationException
        /// listing the problems when it isn't valid. The previous local list is kept as novels.json.bak.
        /// </summary>
        public void Save(Novel novel, bool isNew)
        {
            var problems = Validate(novel, isNew);
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }

            lock (FileLock)
            {
                var entries = File.Exists(_localPath)
                    ? JArray.Parse(File.ReadAllText(_localPath))
                    : new JArray();

                var entry = ToJson(novel);
                var index = entries.Children<JObject>().ToList()
                    .FindIndex(e => Same((string?)e[nameof(Novel.NovelIdentifier)] ?? "", novel.NovelIdentifier));
                if (index >= 0) { entries[index] = entry; } else { entries.Add(entry); }

                var json = entries.ToString(Formatting.Indented) + Environment.NewLine;
                // Check the result still loads (unknown fields, duplicates) before replacing the file.
                var check = JsonConvert.DeserializeObject<List<Novel>>(json, ConfigJson.Settings) ?? new List<Novel>();
                if (check.Where(n => n.NovelIdentifier.Length > 0).GroupBy(n => n.NovelIdentifier, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() > 1))
                {
                    throw new InvalidOperationException($"{_localPath} would have more than one novel with NovelIdentifier '{novel.NovelIdentifier}'.");
                }

                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_localPath))!);
                var temp = _localPath + ".tmp";
                File.WriteAllText(temp, json);
                if (File.Exists(_localPath)) { File.Copy(_localPath, _localPath + ".bak", overwrite: true); }
                File.Move(temp, _localPath, overwrite: true);
            }
        }

        /// <summary>The novel as a JSON entry, leaving out fields that are at their defaults (NovelIdentifier is always written).</summary>
        public static JObject ToJson(Novel novel)
        {
            var serializer = JsonSerializer.Create(ConfigJson.Settings);
            var entry = JObject.FromObject(novel, serializer);
            var defaults = JObject.FromObject(new Novel(), serializer);
            foreach (var property in entry.Properties().ToList())
            {
                if (property.Name == nameof(Novel.NovelIdentifier)) { continue; }
                if (JToken.DeepEquals(property.Value, defaults[property.Name])) { property.Remove(); }
            }
            return entry;
        }

        private static List<Novel> ReadList(string path) =>
            File.Exists(path) ? ConfigJson.Read<List<Novel>>(path) ?? new List<Novel>() : new List<Novel>();

        private static bool Same(string a, string b) => a.Length > 0 && a.Equals(b, StringComparison.OrdinalIgnoreCase);

        private static bool IsWebUrl(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}

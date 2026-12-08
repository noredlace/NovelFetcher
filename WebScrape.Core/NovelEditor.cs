using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WebScrape
{
    /// <summary>
    /// Adds and edits novels for the web UI, in the database's novel list (ADR 0010; the repo's config/novels.json is
    /// only the starter set and is never written). Entries are stored without fields that are at their defaults, like
    /// the starter file.
    /// </summary>
    public sealed class NovelEditor
    {
        /// <summary>The identifier is the novel's folder name under novels/, so keep it to plain letters, digits, - and _.</summary>
        private static readonly Regex IdentifierPattern = new("^[A-Za-z0-9][A-Za-z0-9_-]*$");

        private readonly AppDatabase _db;
        private readonly SiteProfileSet _sites;

        public NovelEditor(AppDatabase db, SiteProfileSet sites)
        {
            _db = db;
            _sites = sites;
        }

        /// <summary>A copy of the novel as stored (no site profile applied), to edit; null if there's none.</summary>
        public Novel? Load(string identifier)
        {
            var json = identifier.Length == 0 ? null : _db.Get(AppDatabase.Novels, identifier);
            return json == null ? null : ConfigJson.Parse<Novel>(json, $"novel '{identifier}' in {_db.Path}");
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
                var exists = _db.Get(AppDatabase.Novels, id) != null;
                if (isNew && exists) { problems.Add($"There's already a novel with NovelIdentifier '{id}'."); }
                if (!isNew && !exists) { problems.Add($"There's no novel with NovelIdentifier '{id}' to edit."); }
            }

            if (novel.NovelName.Trim().Length == 0) { problems.Add("NovelName is required (it's the book title)."); }
            if (!IsWebUrl(novel.URL)) { problems.Add("URL must be a full http(s) link to the first chapter."); }
            if (novel.CoverImageURL.Length > 0 && !IsWebUrl(novel.CoverImageURL)) { problems.Add("CoverImageURL must be empty or a full http(s) link."); }
            if (novel.Loop < 1) { problems.Add("Manual run limit (max new chapters per manual run) must be at least 1."); }
            if (novel.ScheduledLoop < 1) { problems.Add("Scheduled run limit (max new chapters per daily run) must be at least 1."); }
            if (novel.StartingChapterNumber < 0) { problems.Add("StartingChapterNumber can't be negative."); }
            if (novel.MinChapterTextLength < 0) { problems.Add("MinChapterTextLength can't be negative (0 turns the check off)."); }

            if (novel.Site.Length > 0)
            {
                if (!_sites.HasSite(novel.Site)) { problems.Add($"Site '{novel.Site}' isn't a known site profile ({string.Join(", ", _sites.Names)})."); }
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
        /// Saves the novel (a new one goes to the end of the list; an edited one keeps its place). Throws
        /// InvalidOperationException listing the problems when it isn't valid.
        /// </summary>
        public void Save(Novel novel, bool isNew)
        {
            var problems = Validate(novel, isNew);
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }
            _db.Put(AppDatabase.Novels, novel.NovelIdentifier, ToJson(novel).ToString(Formatting.Indented));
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

        private static bool IsWebUrl(string url) =>
            Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}

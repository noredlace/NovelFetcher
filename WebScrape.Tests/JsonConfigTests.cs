using Newtonsoft.Json.Linq;
using WebScrape;
using WebScrape.Tests.Legacy;

namespace WebScrape.Tests;

/// <summary>
/// Phase 1d: the novel list and site profiles moved from C# (NovelCollection.cs, SiteProfile.cs) to config/novels.json
/// and config/sites.json. These prove nothing was lost, field by field, against frozen copies of the old C#.
/// </summary>
public class MigrationTests
{
    /// <summary>
    /// All settable properties as JSON, minus the ones that didn't exist in the C# version. Line endings inside text are
    /// normalised to LF: the frozen C# copy's multi-line strings (CSS, summaries) take their line endings from the git
    /// checkout (CRLF on Windows, LF on Linux CI), while the JSON always stores LF.
    /// </summary>
    private static JObject Fields(object value, params string[] skip)
    {
        var obj = JObject.FromObject(value);
        foreach (var name in skip) { obj.Remove(name); }
        foreach (var text in obj.Descendants().OfType<JValue>().Where(v => v.Type == JTokenType.String).ToList())
        {
            text.Value = ((string)text.Value!).Replace("\r\n", "\n");
        }
        return obj;
    }

    /// <summary>
    /// Novels deliberately removed from config/novels.json since the move (the user asked). Every other novel from the
    /// old C# list must still be there, unchanged and in order; novels and sites added later are fine.
    /// </summary>
    private static readonly string[] RemovedNovels =
    {
        "RegressorsTale", // 2026-12-07: wetriedtls, never scraped; replaced by RegressorsTaleOfCultivation on Asura Scans
    };

    /// <summary>The old C# novels that should still be in the stock list.</summary>
    private static List<Novel> KeptLegacyNovels() =>
        new LegacyNovelCollection().Novels.Where(n => !RemovedNovels.Contains(n.NovelIdentifier)).ToList();

    /// <summary>The stock novels that came from the old C# list (drops ones added since), in file order.</summary>
    private static List<Novel> FromLegacy(List<Novel> stock)
    {
        var legacyIds = new LegacyNovelCollection().Novels.Select(n => n.NovelIdentifier).ToHashSet();
        return stock.Where(n => legacyIds.Contains(n.NovelIdentifier)).ToList();
    }

    [Fact]
    public void RemovedNovels_WereInTheOldList_AndAreGone()
    {
        var legacyIds = new LegacyNovelCollection().Novels.Select(n => n.NovelIdentifier).ToList();
        var stockIds = TestConfig.StockNovelsRaw().Select(n => n.NovelIdentifier).ToList();
        foreach (var id in RemovedNovels)
        {
            Assert.Contains(id, legacyIds);
            Assert.DoesNotContain(id, stockIds);
        }
    }

    [Fact]
    public void StockNovels_MatchTheOldCSharpList_FieldByField()
    {
        var json = FromLegacy(TestConfig.StockNovelsRaw());
        var legacy = KeptLegacyNovels();

        Assert.Equal(legacy.Count, json.Count);
        for (var i = 0; i < legacy.Count; i++)
        {
            var expected = Fields(legacy[i], nameof(Novel.Notes));
            var actual = Fields(json[i], nameof(Novel.Notes));
            Assert.True(JToken.DeepEquals(expected, actual),
                $"Novel #{i} '{legacy[i].NovelIdentifier}' differs.\nC#:   {expected}\nJSON: {actual}");
        }
    }

    [Fact]
    public void StockSites_MatchTheOldCSharpProfiles()
    {
        var stock = TestConfig.StockSites().Stock;
        Assert.All(LegacySiteProfiles.All.Keys, site => Assert.Contains(site, stock.Keys)); // sites added later are fine
        foreach (var (site, legacy) in LegacySiteProfiles.All)
        {
            var expected = Fields(legacy, nameof(SiteProfile.Version), nameof(SiteProfile.Notes));
            var actual = Fields(stock[site], nameof(SiteProfile.Version), nameof(SiteProfile.Notes));
            Assert.True(JToken.DeepEquals(expected, actual), $"Site '{site}' differs.\nC#:   {expected}\nJSON: {actual}");
        }
    }

    [Fact]
    public void WhatTheAppRuns_IsUnchanged()
    {
        // Old: C# novels with C# profiles applied. New: JSON novels with JSON profiles applied (no local files).
        var legacy = KeptLegacyNovels();
        foreach (var novel in legacy.Where(n => n.Site.Length > 0)) { novel.ApplySiteProfile(LegacySiteProfiles.All[novel.Site]); }
        var current = FromLegacy(TestConfig.StockNovels());

        Assert.Equal(legacy.Count, current.Count);
        for (var i = 0; i < legacy.Count; i++)
        {
            Assert.True(JToken.DeepEquals(Fields(legacy[i], nameof(Novel.Notes)), Fields(current[i], nameof(Novel.Notes))),
                $"Novel #{i} '{legacy[i].NovelIdentifier}' runs differently after the move.");
        }
    }

    [Fact]
    public void StockFiles_UseOnlyLfLineEndingsInsideText()
    {
        // So the novel list is the same on every machine (Windows desktop, Linux CI, Docker).
        // The two characters backslash-r inside a JSON string = a CRLF line break in the text.
        Assert.DoesNotContain(@"\r", File.ReadAllText(TestConfig.StockNovelsPath));
        Assert.DoesNotContain(@"\r", File.ReadAllText(TestConfig.StockSitesPath));
    }

    [Fact]
    public void CommentsFromTheOldList_SurvivedAsNotes()
    {
        var byId = TestConfig.StockNovelsRaw().ToDictionary(n => n.NovelIdentifier);
        Assert.Contains(byId["AbsoluteRegression"].Notes, n => n.Contains("/absolute-regression/800"));
        Assert.Contains(byId["LightningIsTheOnlyWay"].Notes, n => n.Contains("chapter-1-30041322"));
        Assert.Contains(byId["MagicAcademysGeniusBlinker"].Notes, n => n.Contains("tab=2&sort=desc"));
        Assert.Contains(TestConfig.StockSites().Stock["Fenrirealm"].Notes, n => n.Contains("div[6]/button[2]"));
    }
}

/// <summary>Per-site Default/Custom overrides (ADR 0003).</summary>
public class SiteOverrideTests
{
    private static SiteProfileSet With(SiteOverride o, int stockVersion = 20261220) => new(
        new Dictionary<string, SiteProfile>
        {
            ["Fenrirealm"] = new() { Version = stockVersion, TitleXPath = "//h2", BodyXPath = "//main", NextButtonXPath = "//button", NotReadySelector = ".spin" },
        },
        new Dictionary<string, SiteOverride> { ["Fenrirealm"] = o });

    [Fact]
    public void Custom_ReplacesOnlyTheFieldsItSets()
    {
        var sites = With(new SiteOverride { Mode = OverrideMode.Custom, BasedOnVersion = 20261220, NextButtonXPath = "//a[@rel='next']" });
        var p = sites.Effective("Fenrirealm");
        Assert.Equal("//a[@rel='next']", p.NextButtonXPath);
        Assert.Equal("//h2", p.TitleXPath);      // still the stock value
        Assert.Equal(".spin", p.NotReadySelector);
    }

    [Fact]
    public void Default_IgnoresTheStoredOverride_ButKeepsIt()
    {
        var o = new SiteOverride { Mode = OverrideMode.Default, BasedOnVersion = 20261220, NextButtonXPath = "//a[@rel='next']" };
        var sites = With(o);
        Assert.Equal("//button", sites.Effective("Fenrirealm").NextButtonXPath);
        Assert.Equal("//a[@rel='next']", sites.Overrides["Fenrirealm"].NextButtonXPath); // switch back to Custom any time
    }

    [Fact]
    public void Custom_MadeAgainstAnOlderStockVersion_IsFlagged()
    {
        var warnings = With(new SiteOverride { Mode = OverrideMode.Custom, BasedOnVersion = 20261206, TitleXPath = "//h1" }).Warnings().ToList();
        Assert.Single(warnings);
        Assert.Contains("made against the 2026-12-06 profile; the stock one is now 2026-12-20", warnings[0]);
        Assert.Contains("Try switching Fenrirealm to Default", warnings[0]);
    }

    [Fact]
    public void CurrentOrDefaultOverrides_AreNotFlagged()
    {
        Assert.Empty(With(new SiteOverride { Mode = OverrideMode.Custom, BasedOnVersion = 20261220, TitleXPath = "//h1" }).Warnings());
        Assert.Empty(With(new SiteOverride { Mode = OverrideMode.Default, BasedOnVersion = 20261101 }).Warnings());
    }

    [Fact]
    public void OverrideForAnUnknownSite_IsFlaggedAndIgnored()
    {
        var sites = new SiteProfileSet(
            new Dictionary<string, SiteProfile> { ["Fenrirealm"] = new() },
            new Dictionary<string, SiteOverride> { ["Fenrealm"] = new() { TitleXPath = "//h1" } }); // typo
        Assert.Contains(sites.Warnings(), w => w.Contains("'Fenrealm'"));
    }

    [Fact]
    public void UnknownSite_IsAClearError()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => TestConfig.StockSites().Effective("NoSuchSite"));
        Assert.Contains("Fenrirealm", ex.Message); // lists the known ones
    }
}

/// <summary>Reading the files: stock + local novels.json, site-overrides.json, typo protection.</summary>
public class ConfigFileTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));

    public ConfigFileTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Write(string name, string json)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllText(path, json);
        return path;
    }

    [Fact]
    public void LocalNovels_ReplaceStockByIdentifier_AndAddNewOnes()
    {
        var stock = Write("stock.json", """[ { "NovelIdentifier": "A", "Loop": 1 }, { "NovelIdentifier": "B", "Loop": 2 } ]""");
        var local = Write("local.json", """[ { "NovelIdentifier": "B", "Loop": 20, "IsEnabled": true }, { "NovelIdentifier": "C", "Loop": 3 } ]""");

        var novels = NovelCatalog.LoadRaw(stock, local);

        Assert.Equal(new[] { "A", "B", "C" }, novels.Select(n => n.NovelIdentifier));
        Assert.Equal(20, novels[1].Loop);   // the local B replaced the stock one
        Assert.True(novels[1].IsEnabled);
    }

    [Fact]
    public void NoLocalFile_MeansJustTheStockList()
    {
        var stock = Write("stock.json", """[ { "NovelIdentifier": "A" } ]""");
        Assert.Single(NovelCatalog.LoadRaw(stock, Path.Combine(_dir, "missing.json")));
    }

    [Fact]
    public void DuplicateIdentifiers_AreAnError()
    {
        var stock = Write("stock.json", """[ { "NovelIdentifier": "A" }, { "NovelIdentifier": "a" } ]""");
        Assert.Throws<InvalidOperationException>(() => NovelCatalog.LoadRaw(stock, null));
    }

    [Fact]
    public void ATypoInAFieldName_IsAnError_NotSilentlyIgnored()
    {
        var stock = Write("stock.json", """[ { "NovelIdentifier": "A", "IsEnabeld": true } ]""");
        var ex = Assert.Throws<InvalidOperationException>(() => NovelCatalog.LoadRaw(stock, null));
        Assert.Contains("IsEnabeld", ex.Message);
    }

    [Fact]
    public void NovelOnAnUnknownSite_IsAClearError()
    {
        var stock = Write("stock.json", """[ { "NovelIdentifier": "A", "Site": "Nope" } ]""");
        var ex = Assert.Throws<InvalidOperationException>(() => NovelCatalog.LoadFrom(stock, null, TestConfig.StockSites()));
        Assert.Contains("'Nope'", ex.Message);
    }

    [Fact]
    public void SiteOverridesFile_IsReadAndApplied()
    {
        var overrides = Write("site-overrides.json", """
            { "Fenrirealm": { "Mode": "Custom", "BasedOnVersion": 20261206, "NextButtonXPath": "//a[@rel='next']" } }
            """);
        var sites = SiteProfileSet.LoadFrom(TestConfig.StockSitesPath, overrides);
        var stock = TestConfig.StockSites().Stock["Fenrirealm"];

        var effective = sites.Effective("Fenrirealm");
        Assert.Equal("//a[@rel='next']", effective.NextButtonXPath);
        Assert.Equal(stock.TitleXPath, effective.TitleXPath);
    }

    [Fact]
    public void StockVersion_MustBeAyyyyMMddDate()
    {
        var sites = Write("sites.json", """{ "S": { "Version": 2, "TitleXPath": "//h1" } }""");
        var ex = Assert.Throws<InvalidOperationException>(() => SiteProfileSet.LoadFrom(sites, null));
        Assert.Contains("yyyyMMdd", ex.Message);
    }

    [Fact]
    public void OverrideBasedOnVersion_MustBeAyyyyMMddDate()
    {
        var overrides = Write("site-overrides.json", """{ "Fenrirealm": { "Mode": "Custom", "BasedOnVersion": 1 } }""");
        var ex = Assert.Throws<InvalidOperationException>(() => SiteProfileSet.LoadFrom(TestConfig.StockSitesPath, overrides));
        Assert.Contains("BasedOnVersion", ex.Message);
    }

    [Fact]
    public void Load_LogsOverrideWarnings()
    {
        var stock = Write("stock.json", "[]");
        var sites = new SiteProfileSet(
            new Dictionary<string, SiteProfile> { ["S"] = new() { Version = 20261220 } },
            new Dictionary<string, SiteOverride> { ["S"] = new() { Mode = OverrideMode.Custom, BasedOnVersion = 20261206 } });
        var log = new CollectingScrapeLog();

        NovelCatalog.LoadFrom(stock, null, sites, log);

        Assert.Contains(log.Lines, l => l.Level == LogLevel.Warning && l.Message.Contains("Try switching S to Default"));
    }
}

/// <summary>The samples in config/examples load exactly as the README says, so they can be copied as they are.</summary>
public class ConfigExampleTests
{
    private static string Example(string name) => Path.Combine(NovelStore.FindRepoRoot(), "config", "examples", name);

    [Fact]
    public void SiteOverridesExample_Loads_CustomOnAndDefaultOff()
    {
        var sites = SiteProfileSet.LoadFrom(TestConfig.StockSitesPath, Example(SiteProfileSet.OverridesFileName));
        Assert.Empty(sites.Warnings());
        Assert.Equal("//a[@rel='next']", sites.Effective("Fenrirealm").NextButtonXPath);
        Assert.Equal(TestConfig.StockSites().Effective("JadeScrolls").BodyXPath, sites.Effective("JadeScrolls").BodyXPath);
    }

    [Fact]
    public void NovelsExample_AddsDisabledNovels_ToTheStockList()
    {
        var stock = TestConfig.StockNovels();
        var novels = NovelCatalog.LoadFrom(TestConfig.StockNovelsPath, Example(NovelCatalog.FileName), TestConfig.StockSites());

        Assert.Equal(stock.Count + 2, novels.Count);
        var known = novels.Single(n => n.NovelIdentifier == "ExampleNovelOnAKnownSite");
        Assert.Equal(TestConfig.StockSites().Effective("JadeScrolls").BodyXPath, known.BodyXPath); // from the profile
        Assert.All(novels.Where(n => n.NovelIdentifier.StartsWith("Example")), n => Assert.False(n.IsEnabled));
    }
}

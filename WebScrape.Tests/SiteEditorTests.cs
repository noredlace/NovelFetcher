using WebScrape;

namespace WebScrape.Tests;

/// <summary>My own sites and overrides of stock sites, as the web UI saves them (database), plus stock profiles from the file.</summary>
public class SiteEditorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _stock;
    private readonly AppDatabase _db;
    private readonly string _stockJson =
        """
        {
          "Fenrirealm": { "Version": 20261206, "TitleXPath": "//h2", "BodyXPath": "//main", "NextButtonXPath": "//button", "NotReadySelector": ".spin" }
        }
        """;
    private static readonly DateTime Today = new(2026, 12, 8);

    public SiteEditorTests()
    {
        Directory.CreateDirectory(_dir);
        _stock = Path.Combine(_dir, "stock-sites.json");
        File.WriteAllText(_stock, _stockJson);
        _db = TestConfig.NewDatabase(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SiteEditor Editor => new(_stock, _db);

    private static SiteProfile Mine() => new()
    {
        TitleXPath = "//main//h1",
        BodyXPath = "//div[p[@data-para]]",
        NextButtonXPath = "//a[normalize-space()='Next']",
        ExcludedSelectors = new[] { ":scope > :not(p)" },
        Notes = new List<string> { "made in the UI" },
    };

    [Fact]
    public void AddingASite_StoresIt_WithTodayAsVersion_AndNovelsCanUseIt()
    {
        Editor.SaveSite("MySite", Mine(), isNew: true, Today);

        Assert.Equal(_stockJson, File.ReadAllText(_stock));
        var sites = Editor.Load();
        Assert.True(sites.HasSite("mysite"));
        Assert.True(sites.IsLocal("MySite"));
        Assert.Equal(20261208, sites.Local["MySite"].Version);
        Assert.Equal(new[] { "Fenrirealm", "MySite" }, sites.Names);
        Assert.Equal("//main//h1", sites.Effective("MySite").TitleXPath);

        var novel = new Novel { NovelIdentifier = "N", Site = "MySite" };
        novel.ApplySiteProfile(sites.Effective(novel.Site));
        Assert.Equal("//a[normalize-space()='Next']", novel.NextButtonXPath);
    }

    [Fact]
    public void EditingASite_ReplacesIt_AndKeepsTheOthers()
    {
        Editor.SaveSite("One", Mine(), isNew: true, Today);
        Editor.SaveSite("Two", Mine(), isNew: true, Today);
        var changed = Mine();
        changed.LockedSelector = ".locked";
        Editor.SaveSite("one", changed, isNew: false, Today.AddDays(1));

        var sites = Editor.Load();
        Assert.Equal(new[] { "One", "Two" }, sites.Local.Keys.OrderBy(k => k));
        Assert.Equal(".locked", sites.Local["One"].LockedSelector);
        Assert.Equal(20261209, sites.Local["One"].Version);
    }

    [Theory]
    [InlineData("Fenrirealm", "stock site")]
    [InlineData("fenrirealm", "stock site")]
    [InlineData("my site", "letters, digits")]
    [InlineData("", "Name is required")]
    public void SiteNames_AreChecked(string name, string expected)
    {
        Assert.Contains(Editor.ValidateSite(name, Mine(), isNew: true), p => p.Contains(expected));
        Assert.Throws<InvalidOperationException>(() => Editor.SaveSite(name, Mine(), isNew: true, Today));
        Assert.Equal(0, _db.Count(AppDatabase.Sites));
    }

    [Fact]
    public void ASite_NeedsItsThreeXPaths_AndValidOnes()
    {
        var empty = new SiteProfile();
        Assert.Equal(3, Editor.ValidateSite("New", empty, isNew: true).Count(p => p.Contains("is required")));

        var broken = Mine();
        broken.NextButtonXPath = "//a[normalize-space()='Next'";
        Assert.Contains(Editor.ValidateSite("New", broken, isNew: true), p => p.Contains("isn't a valid XPath"));
    }

    [Fact]
    public void AddingASiteTwice_OrEditingOneThatDoesntExist_IsRefused()
    {
        Editor.SaveSite("MySite", Mine(), isNew: true, Today);
        Assert.Contains(Editor.ValidateSite("MYSITE", Mine(), isNew: true), p => p.Contains("already have"));
        Assert.Contains(Editor.ValidateSite("Ghost", Mine(), isNew: false), p => p.Contains("no site named"));
    }

    [Fact]
    public void SavingAnOverride_RecordsTheStockVersion_AndLeavesOutUnsetFields()
    {
        Editor.SaveOverride("fenrirealm", new SiteOverride { Mode = OverrideMode.Custom, NextButtonXPath = "//a[@rel='next']" });

        var row = _db.Get(AppDatabase.SiteOverrides, "Fenrirealm")!;
        Assert.DoesNotContain("TitleXPath", row);   // null = follow the stock profile
        Assert.Contains("\"Mode\": \"Custom\"", row);
        var sites = Editor.Load();
        Assert.Equal(20261206, sites.Overrides["Fenrirealm"].BasedOnVersion);
        Assert.Equal("//a[@rel='next']", sites.Effective("Fenrirealm").NextButtonXPath);
        Assert.Equal("//h2", sites.Effective("Fenrirealm").TitleXPath);
        Assert.Empty(sites.Warnings());
    }

    [Fact]
    public void TheListSwitch_TogglesTheMode_KeepingFieldsAndTheCheckedVersion()
    {
        Assert.False(Editor.SetOverrideMode("Fenrirealm", OverrideMode.Custom)); // no override yet: nothing to switch
        Editor.SaveOverride("Fenrirealm", new SiteOverride { Mode = OverrideMode.Custom, NextButtonXPath = "//a[@rel='next']" });
        File.WriteAllText(_stock, _stockJson.Replace("20261206", "20270110")); // the stock profile got an update since

        Assert.True(Editor.SetOverrideMode("fenrirealm", OverrideMode.Default));
        var sites = Editor.Load();
        Assert.Equal(OverrideMode.Default, sites.Overrides["Fenrirealm"].Mode);
        Assert.Equal("//button", sites.Effective("Fenrirealm").NextButtonXPath);          // stock in use
        Assert.Equal("//a[@rel='next']", sites.Overrides["Fenrirealm"].NextButtonXPath);  // mine kept

        Assert.True(Editor.SetOverrideMode("Fenrirealm", OverrideMode.Custom));
        sites = Editor.Load();
        Assert.Equal("//a[@rel='next']", sites.Effective("Fenrirealm").NextButtonXPath);
        Assert.Equal(20261206, sites.Overrides["Fenrirealm"].BasedOnVersion);             // still flagged as made against the old one
        Assert.Contains(sites.Warnings(), w => w.Contains("Try switching Fenrirealm to Default"));
        Assert.False(Editor.SetOverrideMode("Nowhere", OverrideMode.Custom));
    }

    [Fact]
    public void Overrides_AreOnlyForStockSites_AndChecked()
    {
        Editor.SaveSite("MySite", Mine(), isNew: true, Today);
        Assert.Contains(Editor.ValidateOverride("MySite", new SiteOverride()), p => p.Contains("isn't a stock site"));
        Assert.Contains(Editor.ValidateOverride("Fenrirealm", new SiteOverride { TitleXPath = "//h2[" }), p => p.Contains("valid XPath"));
    }

    [Fact]
    public void AStockProfileUpdate_ReachesNovels_WithoutTouchingTheDatabase()
    {
        // Stock profiles are read from the file every time, so a fixed profile in an app update applies right away.
        Assert.Equal("//button", Editor.Load().Effective("Fenrirealm").NextButtonXPath);
        File.WriteAllText(_stock, _stockJson.Replace("20261206", "20270110").Replace("//button", "//a[@rel='next']"));
        Assert.Equal("//a[@rel='next']", Editor.Load().Effective("Fenrirealm").NextButtonXPath);
    }

    [Fact]
    public void YourSiteThatShipsAsStock_BecomesACustomOverride_ForGood()
    {
        // Made as my own site, then an update adds a stock site with the same name.
        _db.Put(AppDatabase.Sites, "NewSite", ConfigJson.Write(new SiteProfile
        {
            Version = 20261208, TitleXPath = "//h1", BodyXPath = "//article", NextButtonXPath = "//a[@rel='next']",
        }));
        File.WriteAllText(_stock, _stockJson.Replace("{\n  \"Fenrirealm\"", "{\n  \"NEWSITE\": { \"Version\": 20270110, \"TitleXPath\": \"//h2\", \"BodyXPath\": \"//main\", \"NextButtonXPath\": \"//button\" },\n  \"Fenrirealm\"").Replace("{\r\n  \"Fenrirealm\"", "{\r\n  \"NEWSITE\": { \"Version\": 20270110, \"TitleXPath\": \"//h2\", \"BodyXPath\": \"//main\", \"NextButtonXPath\": \"//button\" },\r\n  \"Fenrirealm\""));

        var sites = Editor.Load();

        Assert.False(sites.IsLocal("NewSite"));
        Assert.Equal("//article", sites.Effective("NewSite").BodyXPath); // my settings keep working
        Assert.Equal(OverrideMode.Custom, sites.Overrides["NEWSITE"].Mode);
        Assert.Contains(sites.Warnings(), w => w.Contains("is now a stock site") && w.Contains("Try switching NEWSITE to Default"));
        // Moved in the database too: next time it's simply an override.
        Assert.Equal(0, _db.Count(AppDatabase.Sites));
        Assert.NotNull(_db.Get(AppDatabase.SiteOverrides, "NEWSITE"));
        Assert.Empty(Editor.Load().Clashes);
    }

    [Fact]
    public void YourSiteThatShipsAsStock_WhenYouAlreadyHaveAnOverride_IsDropped()
    {
        Editor.SaveOverride("Fenrirealm", new SiteOverride { Mode = OverrideMode.Custom, TitleXPath = "//h3" });
        _db.Put(AppDatabase.Sites, "fenrirealm", ConfigJson.Write(new SiteProfile
        {
            Version = 20261208, TitleXPath = "//h9", BodyXPath = "//main", NextButtonXPath = "//a",
        }));

        var sites = Editor.Load();

        Assert.Equal("//h3", sites.Effective("Fenrirealm").TitleXPath);
        Assert.Contains(sites.Warnings(), w => w.Contains("already have an override"));
        Assert.Equal(0, _db.Count(AppDatabase.Sites));
    }

    [Fact]
    public void AnOverrideForALocalSite_IsIgnored_WithAWarning()
    {
        Editor.SaveSite("MySite", Mine(), isNew: true, Today);
        _db.Put(AppDatabase.SiteOverrides, "MySite", """{ "Mode": "Custom", "BasedOnVersion": 20261208, "TitleXPath": "//h9" }""");

        var sites = Editor.Load();
        Assert.Equal("//main//h1", sites.Effective("MySite").TitleXPath);
        Assert.Contains(sites.Warnings(), w => w.Contains("your own site"));
    }
}

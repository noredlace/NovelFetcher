using WebScrape;

namespace WebScrape.Tests;

/// <summary>My own sites (novels/sites.json) and overrides of stock sites, as the web UI saves them.</summary>
public class SiteEditorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _stock;
    private readonly string _overrides;
    private readonly string _local;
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
        _overrides = Path.Combine(_dir, "data", "site-overrides.json");
        _local = Path.Combine(_dir, "data", "sites.json");
        File.WriteAllText(_stock, _stockJson);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private SiteEditor Editor => new(_stock, _overrides, _local);

    private static SiteProfile Mine() => new()
    {
        TitleXPath = "//main//h1",
        BodyXPath = "//div[p[@data-para]]",
        NextButtonXPath = "//a[normalize-space()='Next']",
        ExcludedSelectors = new[] { ":scope > :not(p)" },
        Notes = new List<string> { "made in the UI" },
    };

    [Fact]
    public void AddingASite_WritesTheLocalFile_WithTodayAsVersion_AndNovelsCanUseIt()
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
    public void EditingASite_ReplacesIt_KeepsTheOthers_AndABackup()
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
        Assert.True(File.Exists(_local + ".bak"));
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
        Assert.False(File.Exists(_local));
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

        var text = File.ReadAllText(_overrides);
        Assert.DoesNotContain("TitleXPath", text);   // null = follow the stock profile
        Assert.Contains("\"Mode\": \"Custom\"", text);
        var sites = Editor.Load();
        Assert.Equal(20261206, sites.Overrides["Fenrirealm"].BasedOnVersion);
        Assert.Equal("//a[@rel='next']", sites.Effective("Fenrirealm").NextButtonXPath);
        Assert.Equal("//h2", sites.Effective("Fenrirealm").TitleXPath);
        Assert.Empty(sites.Warnings());
    }

    [Fact]
    public void Overrides_AreOnlyForStockSites_AndChecked()
    {
        Editor.SaveSite("MySite", Mine(), isNew: true, Today);
        Assert.Contains(Editor.ValidateOverride("MySite", new SiteOverride()), p => p.Contains("isn't a stock site"));
        Assert.Contains(Editor.ValidateOverride("Fenrirealm", new SiteOverride { TitleXPath = "//h2[" }), p => p.Contains("valid XPath"));
    }

    [Fact]
    public void ALocalSiteWithAStockName_IsALoadError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_local)!);
        File.WriteAllText(_local, """{ "FENRIREALM": { "Version": 20261208, "TitleXPath": "//h1", "BodyXPath": "//main", "NextButtonXPath": "//a" } }""");
        var ex = Assert.Throws<InvalidOperationException>(() => Editor.Load());
        Assert.Contains("same name as a stock site", ex.Message);
    }

    [Fact]
    public void AnOverrideForALocalSite_IsIgnored_WithAWarning()
    {
        Editor.SaveSite("MySite", Mine(), isNew: true, Today);
        Directory.CreateDirectory(Path.GetDirectoryName(_overrides)!);
        File.WriteAllText(_overrides, """{ "MySite": { "Mode": "Custom", "BasedOnVersion": 20261208, "TitleXPath": "//h9" } }""");

        var sites = Editor.Load();
        Assert.Equal("//main//h1", sites.Effective("MySite").TitleXPath);
        Assert.Contains(sites.Warnings(), w => w.Contains("your own site"));
    }
}

using WebScrape;

namespace WebScrape.Tests;

/// <summary>The web UI's add/edit novel, in the database's novel list.</summary>
public class NovelEditorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly AppDatabase _db;

    private static readonly SiteProfileSet Sites = new(new Dictionary<string, SiteProfile>
    {
        ["Fenrirealm"] = new() { Version = 20261206, TitleXPath = "//h2", BodyXPath = "//main", NextButtonXPath = "//button" },
    });

    public NovelEditorTests()
    {
        Directory.CreateDirectory(_dir);
        _db = TestConfig.NewDatabase(_dir);
        // An existing novel with a field the form doesn't show (TitleClassName) and notes.
        _db.Put(AppDatabase.Novels, "Stocky",
            """{ "NovelIdentifier": "Stocky", "NovelName": "Stock Novel", "URL": "https://fenrirealm.com/series/stocky/1", "Loop": 500, "Site": "Fenrirealm", "TitleClassName": "legacy", "Notes": [ "keep me" ] }""");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private NovelEditor Editor => new(_db, Sites);

    private static Novel NewNovel(string id = "Fresh") => new()
    {
        NovelIdentifier = id,
        NovelName = "Fresh Novel",
        URL = "https://fenrirealm.com/series/fresh/1",
        Loop = 300,
        Site = "Fenrirealm",
    };

    [Fact]
    public void AddingANovel_PutsItAtTheEndOfTheList()
    {
        Editor.Save(NewNovel(), isNew: true);
        Assert.Equal(new[] { "Stocky", "Fresh" }, NovelCatalog.LoadRaw(_db).Select(n => n.NovelIdentifier));
    }

    [Fact]
    public void EditingANovel_KeepsItsPlace_AndFieldsTheFormDoesntShow()
    {
        Editor.Save(NewNovel(), isNew: true);
        var novel = Editor.Load("stocky")!;
        novel.Loop = 50;
        novel.IsEnabled = true;

        Editor.Save(novel, isNew: false);

        var novels = NovelCatalog.LoadRaw(_db);
        Assert.Equal(new[] { "Stocky", "Fresh" }, novels.Select(n => n.NovelIdentifier));
        Assert.Equal(50, novels[0].Loop);
        Assert.True(novels[0].IsEnabled);
        Assert.Equal("legacy", novels[0].TitleClassName);
        Assert.Equal(new[] { "keep me" }, novels[0].Notes);
    }

    [Fact]
    public void Entries_LeaveOutDefaultValues_LikeTheStarterFile()
    {
        var entry = NovelEditor.ToJson(NewNovel());
        Assert.Equal(new[] { "NovelIdentifier", "NovelName", "URL", "Loop", "Site" }, entry.Properties().Select(p => p.Name));

        var changed = NewNovel();
        changed.Author = "";               // default is "Unknown", so "" is written
        changed.MinChapterTextLength = 0;  // default is 500
        changed.UploadToCalibre = true;
        var names = NovelEditor.ToJson(changed).Properties().Select(p => p.Name).ToList();
        Assert.Contains("Author", names);
        Assert.Contains("MinChapterTextLength", names);
        Assert.Contains("UploadToCalibre", names);
        Editor.Save(changed, isNew: true);
        Assert.DoesNotContain("StartingChapterNumber", _db.Get(AppDatabase.Novels, "Fresh"));
    }

    [Fact]
    public void Lists_RoundTrip()
    {
        var novel = NewNovel();
        novel.Notes = new List<string> { "a", "b" };
        novel.ExcludedSelectors = new[] { ".ad" };
        Editor.Save(novel, isNew: true);

        var loaded = Editor.Load("fresh")!;
        Assert.Equal(new[] { "a", "b" }, loaded.Notes);
        Assert.Equal(new[] { ".ad" }, loaded.ExcludedSelectors);
    }

    [Theory]
    [InlineData("stocky", "already a novel")]   // case-insensitive: it's a folder name
    [InlineData("has space", "letters, digits")]
    [InlineData("../up", "letters, digits")]
    [InlineData("", "NovelIdentifier is required")]
    public void NewIdentifiers_AreChecked(string id, string expected)
    {
        var problems = Editor.Validate(NewNovel(id), isNew: true);
        Assert.Contains(problems, p => p.Contains(expected));
        Assert.Throws<InvalidOperationException>(() => Editor.Save(NewNovel(id), isNew: true));
        Assert.Equal(1, _db.Count(AppDatabase.Novels));
    }

    [Fact]
    public void Validate_ChecksTheFields()
    {
        var novel = NewNovel();
        novel.NovelName = " ";
        novel.URL = "fenrirealm.com/series/fresh/1";
        novel.CoverImageURL = "cover.jpg";
        novel.Loop = 0;
        novel.MinChapterTextLength = -1;
        novel.Site = "Nowhere";

        var problems = Editor.Validate(novel, isNew: true);

        Assert.Contains(problems, p => p.Contains("NovelName"));
        Assert.Contains(problems, p => p.StartsWith("URL"));
        Assert.Contains(problems, p => p.Contains("CoverImageURL"));
        Assert.Contains(problems, p => p.Contains("Manual run limit"));
        Assert.Contains(Editor.Validate(new Novel { NovelIdentifier = "X", NovelName = "X", URL = "https://x.example/1", Loop = 5, ScheduledLoop = 0, Site = "Fenrirealm" }, isNew: true), p => p.Contains("Scheduled run limit"));
        Assert.Contains(problems, p => p.Contains("MinChapterTextLength"));
        Assert.Contains(problems, p => p.Contains("'Nowhere'"));
    }

    [Fact]
    public void WithoutASite_TheXPathsAreRequired()
    {
        var novel = NewNovel();
        novel.Site = "";
        Assert.Equal(3, Editor.Validate(novel, isNew: true).Count(p => p.Contains("XPath")));

        novel.TitleXPath = "//h1";
        novel.BodyXPath = "//main";
        novel.NextButtonXPath = "//a[@rel='next']";
        Assert.Empty(Editor.Validate(novel, isNew: true));
    }

    [Fact]
    public void EditingANovelThatDoesntExist_IsRefused()
    {
        Assert.Contains(Editor.Validate(NewNovel("Ghost"), isNew: false), p => p.Contains("no novel"));
        Assert.Null(Editor.Load("Ghost"));
    }
}

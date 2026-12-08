using Newtonsoft.Json.Linq;
using WebScrape;

namespace WebScrape.Tests;

/// <summary>The web UI's add/edit novel: saves only to the local list, never the stock one.</summary>
public class NovelEditorTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _stock;
    private readonly string _local;
    private readonly string _stockJson =
        """
        [
          { "NovelIdentifier": "Stocky", "NovelName": "Stock Novel", "URL": "https://fenrirealm.com/series/stocky/1", "Loop": 500, "Site": "Fenrirealm", "TitleClassName": "legacy", "Notes": [ "keep me" ] },
          { "NovelIdentifier": "", "Author": "", "Loop": 1000 }
        ]
        """;

    private static readonly SiteProfileSet Sites = new(new Dictionary<string, SiteProfile>
    {
        ["Fenrirealm"] = new() { Version = 20261206, TitleXPath = "//h2", BodyXPath = "//main", NextButtonXPath = "//button" },
    });

    public NovelEditorTests()
    {
        Directory.CreateDirectory(_dir);
        _stock = Path.Combine(_dir, "stock.json");
        _local = Path.Combine(_dir, "data", "novels.json");
        File.WriteAllText(_stock, _stockJson);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private NovelEditor Editor => new(_stock, _local, Sites);

    private static Novel NewNovel(string id = "Fresh") => new()
    {
        NovelIdentifier = id,
        NovelName = "Fresh Novel",
        URL = "https://fenrirealm.com/series/fresh/1",
        Loop = 300,
        Site = "Fenrirealm",
    };

    [Fact]
    public void AddingANovel_WritesTheLocalList_AndLeavesTheStockOneAlone()
    {
        Editor.Save(NewNovel(), isNew: true);

        Assert.Equal(_stockJson, File.ReadAllText(_stock));
        var novels = NovelCatalog.LoadRaw(_stock, _local);
        Assert.Equal(new[] { "Stocky", "", "Fresh" }, novels.Select(n => n.NovelIdentifier));
        Assert.Equal(NovelSource.Local, Editor.SourceOf("Fresh"));
    }

    [Fact]
    public void EditingAStockNovel_SavesALocalCopyThatReplacesIt_KeepingFieldsTheFormDoesntShow()
    {
        var novel = Editor.Load("stocky")!;
        Assert.Equal(NovelSource.Stock, Editor.SourceOf("Stocky"));
        novel.Loop = 50;
        novel.IsEnabled = true;

        Editor.Save(novel, isNew: false);

        Assert.Equal(_stockJson, File.ReadAllText(_stock));
        Assert.Equal(NovelSource.LocalReplacesStock, Editor.SourceOf("Stocky"));
        var loaded = NovelCatalog.LoadRaw(_stock, _local).Single(n => n.NovelIdentifier == "Stocky");
        Assert.Equal(50, loaded.Loop);
        Assert.True(loaded.IsEnabled);
        Assert.Equal("legacy", loaded.TitleClassName);
        Assert.Equal(new[] { "keep me" }, loaded.Notes);
    }

    [Fact]
    public void SavingAgain_ReplacesTheLocalEntry_KeepsOtherLocalNovels_AndABackup()
    {
        Editor.Save(NewNovel("One"), isNew: true);
        Editor.Save(NewNovel("Two"), isNew: true);
        var one = Editor.Load("One")!;
        one.Loop = 7;
        Editor.Save(one, isNew: false);

        var local = NovelCatalog.LoadRaw(_stock, _local).Where(n => n.NovelIdentifier is "One" or "Two").ToList();
        Assert.Equal(new[] { "One", "Two" }, local.Select(n => n.NovelIdentifier));
        Assert.Equal(7, local[0].Loop);
        Assert.True(File.Exists(_local + ".bak"));
        Assert.False(File.Exists(_local + ".tmp"));
    }

    [Fact]
    public void Entries_LeaveOutDefaultValues_LikeTheStockFile()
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
    }

    [Fact]
    public void Enums_AndNotes_RoundTrip()
    {
        var novel = NewNovel();
        novel.Notes = new List<string> { "a", "b" };
        novel.ExcludedSelectors = new[] { ".ad" };
        Editor.Save(novel, isNew: true);

        var loaded = Editor.Load("Fresh")!;
        Assert.Equal(new[] { "a", "b" }, loaded.Notes);
        Assert.Equal(new[] { ".ad" }, loaded.ExcludedSelectors);
        Assert.IsType<JArray>(JArray.Parse(File.ReadAllText(_local)));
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
        Assert.False(File.Exists(_local));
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
        Assert.Contains(problems, p => p.Contains("Loop"));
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
        Assert.Equal(NovelSource.None, Editor.SourceOf("Ghost"));
    }

    [Fact]
    public void ALocalEntry_ReplacesTheStockOne_WhateverTheCase()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_local)!);
        File.WriteAllText(_local, """[ { "NovelIdentifier": "STOCKY", "Loop": 9 } ]""");
        var novels = NovelCatalog.LoadRaw(_stock, _local);
        Assert.Single(novels, n => n.NovelIdentifier.Equals("stocky", StringComparison.OrdinalIgnoreCase));
    }
}

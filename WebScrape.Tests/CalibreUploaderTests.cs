using System.IO.Compression;
using Newtonsoft.Json;
using WebScrape;

namespace WebScrape.Tests;

/// <summary>Records calibredb calls and answers them; no real Calibre.</summary>
internal sealed class FakeCalibredb : ICalibredb
{
    public List<IReadOnlyList<string>> Calls { get; } = new();
    public List<CalibreBook> Library { get; } = new();
    public int ListExitCode { get; set; }
    public int AddExitCode { get; set; }
    /// <summary>Whether the file given to `add` existed while calibredb ran (it's a temp copy deleted afterwards).</summary>
    public bool AddFileExisted { get; private set; }

    public CalibredbResult Run(IReadOnlyList<string> arguments)
    {
        Assert.True(CalibredbCommands.IsAllowed(arguments), "uploader built a calibredb command that isn't allowed");
        Calls.Add(arguments.ToList());
        if (arguments[0] == "list")
        {
            var json = JsonConvert.SerializeObject(Library.Select(b => new { id = b.Id, title = b.Title, authors = b.Authors }));
            return new CalibredbResult(ListExitCode, ListExitCode == 0 ? json : "", ListExitCode == 0 ? "" : "A username and password is required");
        }
        AddFileExisted = File.Exists(arguments[^1]);
        return new CalibredbResult(AddExitCode, AddExitCode == 0 ? "Merged book ids: 377" : "", AddExitCode == 0 ? "" : "Forbidden");
    }

    public List<IReadOnlyList<string>> Adds => Calls.Where(c => c[0] == "add").ToList();
}

public class CalibreUploaderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _log = new();
    private static readonly CalibreSettings Settings = new("http://calibre.test:9081", "books", "scraper", "secret-pw", "calibredb");

    public CalibreUploaderTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Title = "Genius Blinker (501 - 600)";

    /// <summary>A minimal EPUB: just the .opf metadata the uploader reads.</summary>
    private string MakeEpub(string fileName = "20261206 Genius Blinker (501 - 600).epub", string title = "Genius Blinker (501 - 600)", string author = "Author A")
    {
        var path = Path.Combine(_dir, fileName);
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        using var writer = new StreamWriter(zip.CreateEntry("OEBPS/content.opf").Open());
        writer.Write($"""
            <package><metadata>
              <dc:title id="t">{System.Net.WebUtility.HtmlEncode(title)}</dc:title>
              <dc:creator>{author}</dc:creator>
              <meta name="calibre:series" content="Genius Blinker" />
              <meta name="calibre:series_index" content="6" />
            </metadata></package>
            """);
        return path;
    }

    private bool Upload(FakeCalibredb calibre, UploadOptions? options = null, string? path = null) =>
        CalibreUploader.Upload(path ?? MakeEpub(), options ?? new UploadOptions(), _log.Add, Settings, calibre);

    [Fact]
    public void NewBook_IsAdded_WithExplicitMetadata_FromANeutralFileName()
    {
        var calibre = new FakeCalibredb();
        Assert.True(Upload(calibre));

        var add = Assert.Single(calibre.Adds);
        Assert.Equal(new[] { "add", "--automerge", "overwrite", "--title", Title, "--authors", "Author A", "--series", "Genius Blinker", "--series-index", "6" },
            add.Take(add.Count - 1));
        Assert.Equal("book.epub", Path.GetFileName(add[^1]));
        Assert.True(calibre.AddFileExisted);
        Assert.False(File.Exists(add[^1])); // temp copy cleaned up
        Assert.Contains(_log, l => l.Contains("a NEW book will be added"));
        Assert.Contains(_log, l => l.Contains("Merged book ids: 377"));
    }

    [Fact]
    public void SameTitleAndAuthor_IsReplaced()
    {
        var calibre = new FakeCalibredb();
        calibre.Library.Add(new CalibreBook(377, Title, "Author A"));
        Assert.True(Upload(calibre));
        Assert.Single(calibre.Adds);
        Assert.Contains(_log, l => l.Contains("book id(s) 377") && l.Contains("REPLACED"));
    }

    [Fact]
    public void DryRun_OnlyReadsTheLibrary()
    {
        var calibre = new FakeCalibredb();
        calibre.Library.Add(new CalibreBook(377, Title, "Author A"));
        Assert.True(Upload(calibre, new UploadOptions(DryRun: true)));
        Assert.Equal("list", Assert.Single(calibre.Calls)[0]);
        Assert.Contains(_log, l => l.Contains("Dry run: nothing uploaded."));
    }

    [Fact]
    public void SameTitle_OtherAuthor_IsRefused()
    {
        var calibre = new FakeCalibredb();
        calibre.Library.Add(new CalibreBook(400, Title, "Someone Else"));
        Assert.False(Upload(calibre));
        Assert.Empty(calibre.Adds);
        Assert.Contains(_log, l => l.StartsWith("WARNING:") && l.Contains("400"));
        Assert.Contains(_log, l => l.StartsWith("Refusing to upload"));
    }

    [Fact]
    public void SameTitle_OtherAuthor_UploadsOnlyWithAllowDuplicate()
    {
        var calibre = new FakeCalibredb();
        calibre.Library.Add(new CalibreBook(400, Title, "Someone Else"));
        Assert.True(Upload(calibre, new UploadOptions(AllowDuplicate: true)));
        Assert.Single(calibre.Adds);
    }

    [Fact]
    public void AuthorOption_ReplacesTheBookWithThatAuthor()
    {
        var calibre = new FakeCalibredb();
        calibre.Library.Add(new CalibreBook(400, Title, "Someone Else"));
        Assert.True(Upload(calibre, new UploadOptions(Author: "Someone Else")));
        var add = Assert.Single(calibre.Adds);
        Assert.Equal("Someone Else", add[add.ToList().IndexOf("--authors") + 1]);
    }

    [Fact]
    public void LibraryUnreadable_NothingUploaded()
    {
        var calibre = new FakeCalibredb { ListExitCode = 1 };
        Assert.False(Upload(calibre));
        Assert.Empty(calibre.Adds);
        Assert.Contains(_log, l => l.Contains("username and password is required"));
    }

    [Fact]
    public void AddFails_ReturnsFalse()
    {
        var calibre = new FakeCalibredb { AddExitCode = 1 };
        Assert.False(Upload(calibre));
        Assert.Contains(_log, l => l.Contains("calibredb add failed (exit 1)"));
    }

    [Fact]
    public void NotAnEpub_OrMissing_IsRefusedWithoutCallingCalibre()
    {
        var calibre = new FakeCalibredb();
        var txt = Path.Combine(_dir, "notes.txt");
        File.WriteAllText(txt, "x");
        Assert.False(Upload(calibre, path: txt));
        Assert.False(Upload(calibre, path: Path.Combine(_dir, "missing.epub")));
        Assert.Empty(calibre.Calls);
    }

    [Fact]
    public void TheLog_NeverShowsThePassword()
    {
        Upload(new FakeCalibredb());
        Assert.DoesNotContain(_log, l => l.Contains("secret-pw"));
        Assert.Contains(_log, l => l == "Login:    scraper (password set)");
        Assert.DoesNotContain("secret-pw", Settings.ToString());
    }

    [Fact]
    public void TitleEntities_AreDecoded()
    {
        var calibre = new FakeCalibredb();
        Assert.True(Upload(calibre, path: MakeEpub("x.epub", title: "Tom & Jerry's \"Book\" (1 - 100)")));
        Assert.Contains("Tom & Jerry's \"Book\" (1 - 100)", calibre.Adds[0]);
    }

    // --- PendingUploads ---

    private (NovelStore store, NovelState state) StoreWithPending(params string[] files)
    {
        var store = new NovelStore("GB", _dir);
        Directory.CreateDirectory(store.EpubDirectory);
        var state = new NovelState { NovelIdentifier = "GB", PendingUploads = files.ToList() };
        return (store, state);
    }

    [Fact]
    public void Pending_UploadedOnesLeaveTheQueue_MissingOnesAreDropped()
    {
        var (store, state) = StoreWithPending("ok.epub", "gone.epub");
        File.Copy(MakeEpub(), Path.Combine(store.EpubDirectory, "ok.epub"));

        CalibreUploader.UploadPending(store, state, _log.Add, dryRun: false, Settings, new FakeCalibredb());
        Assert.Empty(state.PendingUploads); // ok uploaded, gone.epub dropped
    }

    [Fact]
    public void Pending_FailedUploadsStayQueued()
    {
        var (store, state) = StoreWithPending("fails.epub");
        File.Copy(MakeEpub(), Path.Combine(store.EpubDirectory, "fails.epub"));
        CalibreUploader.UploadPending(store, state, _log.Add, dryRun: false, Settings, new FakeCalibredb { AddExitCode = 1 });
        Assert.Equal(new[] { "fails.epub" }, state.PendingUploads);
        Assert.Contains(_log, l => l.Contains("FAILED; it stays queued"));
    }

    [Fact]
    public void Pending_DryRun_ChangesNothing()
    {
        var (store, state) = StoreWithPending("ok.epub", "gone.epub");
        File.Copy(MakeEpub(), Path.Combine(store.EpubDirectory, "ok.epub"));
        var calibre = new FakeCalibredb();

        CalibreUploader.UploadPending(store, state, _log.Add, dryRun: true, Settings, calibre);

        Assert.Equal(new[] { "ok.epub", "gone.epub" }, state.PendingUploads);
        Assert.Empty(calibre.Adds);
        Assert.False(File.Exists(store.StatePath));
    }
}

/// <summary>The guardrail: the app only ever runs `calibredb list` (titles) and `calibredb add --automerge overwrite`.</summary>
public class CalibredbCommandTests
{
    [Fact]
    public void TheUploadersOwnCommands_AreAllowed()
    {
        Assert.True(CalibredbCommands.IsAllowed(CalibredbCommands.ListTitles()));
        Assert.True(CalibredbCommands.IsAllowed(CalibredbCommands.AddOrReplace("/tmp/x/book.epub", "T (1 - 100)", "A", "S", "1")));
        Assert.True(CalibredbCommands.IsAllowed(CalibredbCommands.AddOrReplace("/tmp/x/book.epub", "T", "A", "", "")));
    }

    [Theory]
    [InlineData("remove", "377")]
    [InlineData("remove_format", "377", "EPUB")]
    [InlineData("set_metadata", "377", "--field", "title:x")]
    [InlineData("add", "/tmp/book.epub")]                                   // no automerge: could duplicate
    [InlineData("add", "--automerge", "ignore", "/tmp/book.epub")]
    [InlineData("add", "--automerge", "overwrite", "--duplicates", "/tmp/book.epub")]
    [InlineData("add", "--automerge", "overwrite", "/tmp/a.epub", "/tmp/b.epub")] // one file only
    [InlineData("add", "--automerge", "overwrite", "--title", "T", "/tmp/book.pdf")]
    [InlineData("add", "--automerge", "overwrite", "--title", "/tmp/book.epub")]  // option without its value
    [InlineData("list")]
    [InlineData("list", "--fields", "all", "--for-machine")]
    [InlineData("search", "title:x")]
    public void EverythingElse_IsRefused(params string[] args) => Assert.False(CalibredbCommands.IsAllowed(args));

    [Fact]
    public void TheRealRunner_RefusesBeforeStartingAnything()
    {
        var runner = new ProcessCalibredb(new CalibreSettings("http://x", "books", "", "", "/no/such/calibredb"));
        var ex = Assert.Throws<InvalidOperationException>(() => runner.Run(new[] { "remove", "377" }));
        Assert.Contains("Refusing", ex.Message);
    }
}

public class CalibreSettingsTests
{
    private static Func<string, string?> Env(Dictionary<string, string>? values = null) =>
        name => values != null && values.TryGetValue(name, out var v) ? v : null;

    [Fact]
    public void EnvironmentWins_ThenConfig_ThenDefaults()
    {
        const string config = """{ "serverUrl": "http://from-config:9081", "library": "lib", "username": "cfg", "password": "pw" }""";
        var s = CalibreSettings.Resolve(Env(new() { ["CALIBRE_SERVER_URL"] = "http://from-env:9081" }), config);

        Assert.Equal("http://from-env:9081", s.ServerUrl);
        Assert.Equal("lib", s.Library);
        Assert.Equal("cfg", s.Username);
        Assert.Equal(CalibreSettings.DefaultCalibredbPath, s.CalibredbPath);
        Assert.Equal("http://from-env:9081/#lib", s.LibraryUrl);
    }

    [Fact]
    public void NoConfigFile_UsesDefaults_AndSaysWhatsMissing()
    {
        var s = CalibreSettings.Resolve(Env(), (CalibreSettings?)null);
        Assert.Equal("books", s.Library);
        Assert.Contains("No Calibre server set", s.Problem());
    }

    [Fact]
    public void ExampleConfig_HasNoUnexpectedKeys()
    {
        // The template the user copies; every key in it must be one the app reads.
        var example = Path.Combine(NovelStore.FindRepoRoot(), "config", "calibre.example.json");
        var keys = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(example)).Properties().Select(p => p.Name).Where(n => n != "_readme");
        Assert.Equal(new[] { "serverUrl", "library", "username", "password", "calibredbPath" }, keys);
    }

    [Theory]
    [InlineData("http://x", "", "pw", "calibredb", "no username")]
    [InlineData("http://x", "u", "pw", "/no/such/dir/calibredb", "calibredb not found")]
    public void Problems_AreExplained(string server, string user, string password, string calibredb, string expected)
    {
        var s = new CalibreSettings(server, "books", user, password, calibredb);
        Assert.Contains(expected, s.Problem());
    }

    [Fact]
    public void BareCalibredbName_IsLookedUpOnPath_NotAProblem()
    {
        Assert.Null(new CalibreSettings("http://x", "books", "u", "pw", "calibredb").Problem());
    }

    [Fact]
    public void ToString_HidesThePassword()
    {
        var text = new CalibreSettings("http://x", "books", "u", "hunter2", "calibredb").ToString();
        Assert.DoesNotContain("hunter2", text);
        Assert.Contains("u (password set)", text);
    }
}

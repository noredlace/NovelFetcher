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
    /// <summary>What a successful add prints (which book it merged into).</summary>
    public string AddOutput { get; set; } = "Merged book ids: 377";
    public int SetMetadataExitCode { get; set; }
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
        if (arguments[0] == "set_metadata")
        {
            return new CalibredbResult(SetMetadataExitCode, "", SetMetadataExitCode == 0 ? "" : "Forbidden");
        }
        AddFileExisted = File.Exists(arguments[^1]);
        return new CalibredbResult(AddExitCode, AddExitCode == 0 ? AddOutput : "", AddExitCode == 0 ? "" : "Forbidden");
    }

    public List<IReadOnlyList<string>> Adds => Calls.Where(c => c[0] == "add").ToList();
    public List<IReadOnlyList<string>> SetMetadata => Calls.Where(c => c[0] == "set_metadata").ToList();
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
    private const string Description = "A boy who can't use magic & a world that can.\n\nChapters 501–505 of 501–600 (5 of 100). Last updated 2026-12-08.";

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
              <dc:description>{System.Net.WebUtility.HtmlEncode(Description)}</dc:description>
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
    public void AReplace_AlsoUpdatesThatBooksDescription_AndNothingElse()
    {
        var calibre = new FakeCalibredb();
        calibre.Library.Add(new CalibreBook(377, Title, "Author A"));

        Assert.True(Upload(calibre));

        var set = Assert.Single(calibre.SetMetadata);
        Assert.Equal(new[] { "set_metadata", "--field", "comments:" + Description, "377" }, set);
        Assert.Equal(new[] { "list", "add", "set_metadata" }, calibre.Calls.Select(c => c[0])); // after the file was replaced
        Assert.Contains(_log, l => l == "Updated the description of book id 377.");
    }

    [Fact]
    public void ANewBook_GetsItsDescriptionFromTheAdd_NoExtraCommand()
    {
        var calibre = new FakeCalibredb(); // empty library: a new book, even though the fake's add output names an id
        Assert.True(Upload(calibre));
        Assert.Empty(calibre.SetMetadata);
    }

    [Fact]
    public void OnlyABookBothMatchedAndReportedMerged_IsTouched()
    {
        var epub = MakeEpub();
        var calibre = new FakeCalibredb { AddOutput = "Merged book ids: 999" }; // not the one the plan matched
        calibre.Library.Add(new CalibreBook(377, Title, "Author A"));
        Assert.True(Upload(calibre, path: epub));
        Assert.Empty(calibre.SetMetadata);
        Assert.Contains(_log, l => l.Contains("description wasn't updated"));

        var silent = new FakeCalibredb { AddOutput = "Added book ids: 401" }; // no merge reported
        silent.Library.Add(new CalibreBook(377, Title, "Author A"));
        Assert.True(Upload(silent, path: epub));
        Assert.Empty(silent.SetMetadata);
    }

    [Fact]
    public void ADescriptionUpdateThatFails_DoesntUndoTheUpload()
    {
        var calibre = new FakeCalibredb { SetMetadataExitCode = 1 };
        calibre.Library.Add(new CalibreBook(377, Title, "Author A"));
        Assert.True(Upload(calibre)); // the EPUB was replaced
        Assert.Contains(_log, l => l.StartsWith("WARNING: the EPUB was replaced, but updating the description of book id 377 failed"));
    }

    [Fact]
    public void TheDescription_IsReadFromTheEpub()
    {
        var opf = "<package><metadata><dc:title>T</dc:title><dc:description>Line one &amp; more.\n\nChapters 1–3 of 1–100.</dc:description></metadata></package>";
        Assert.Equal("Line one & more.\n\nChapters 1–3 of 1–100.", EpubMetadata.Parse(opf).Description);
        Assert.Equal("", EpubMetadata.Parse("<dc:title>T</dc:title>").Description);
    }

    [Theory]
    [InlineData("Merged book ids: 377", new[] { 377 })]
    [InlineData("Merged book ids: 377, 378\n", new[] { 377, 378 })]
    [InlineData("Added book ids: 401", new int[0])]
    [InlineData("", new int[0])]
    public void MergedIds_AreReadFromTheAddOutput(string output, int[] expected) =>
        Assert.Equal(expected, CalibreUploader.MergedIds(output));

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
        Assert.True(CalibredbCommands.IsAllowed(CalibredbCommands.SetDescription(377, "Chapters 501–505 of 501–600.\n\nMore")));
        Assert.True(CalibredbCommands.IsAllowed(CalibredbCommands.AddOrReplace("/tmp/x/book.epub", "T (1 - 100)", "A", "S", "1")));
        Assert.True(CalibredbCommands.IsAllowed(CalibredbCommands.AddOrReplace("/tmp/x/book.epub", "T", "A", "", "")));
    }

    [Theory]
    [InlineData("remove", "377")]
    [InlineData("remove_format", "377", "EPUB")]
    [InlineData("set_metadata", "377", "--field", "title:x")]
    [InlineData("set_metadata", "--field", "title:x", "377")]               // only the description may be set
    [InlineData("set_metadata", "--field", "authors:x", "377")]
    [InlineData("set_metadata", "--field", "comments:x", "abc")]            // one numeric book id
    [InlineData("set_metadata", "--field", "comments:x", "-1")]
    [InlineData("set_metadata", "--field", "comments:x", "0")]
    [InlineData("set_metadata", "--field", "comments:x", "377", "378")]
    [InlineData("set_metadata", "--field", "comments:x", "--field", "title:y", "377")]
    [InlineData("set_metadata", "377", "/tmp/metadata.opf")]                // no OPF (would set every field)
    [InlineData("set_metadata", "377")]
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

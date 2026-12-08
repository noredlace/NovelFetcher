using Newtonsoft.Json;
using WebScrape;

namespace WebScrape.Tests;

/// <summary>Phase 2: argument parsing for run / list / build / upload / import.</summary>
public class CommandLineTests
{
    [Fact]
    public void NoArguments_StartsTheWebUI() => Assert.Equal(new ServeCommand(Array.Empty<string>()), CommandLine.Parse(Array.Empty<string>()));

    [Fact]
    public void Serve_PassesItsArgumentsToAspNet() =>
        Assert.Equal(new ServeCommand(new[] { "--urls", "http://0.0.0.0:5080" }), CommandLine.Parse(new[] { "serve", "--urls", "http://0.0.0.0:5080" }));

    [Fact]
    public void RunEnabled_ScrapesEnabledNovels() => Assert.IsType<ScrapeEnabledCommand>(CommandLine.Parse(new[] { "run", "--enabled" }));

    [Theory]
    [InlineData(new[] { "run", "GW" }, "GW", null, false)]
    [InlineData(new[] { "run", "GW", "--max", "10" }, "GW", 10, false)]
    [InlineData(new[] { "run", "--no-upload", "GW" }, "GW", null, true)]
    [InlineData(new[] { "RUN", "GW", "--max", "1", "--no-upload" }, "GW", 1, true)]
    public void Run_ParsesTheNovelAndOptions(string[] args, string novel, int? max, bool noUpload)
    {
        var run = Assert.IsType<RunCommand>(CommandLine.Parse(args));
        Assert.Equal(new RunCommand(novel, max, noUpload), run);
    }

    [Theory]
    [InlineData(new[] { "run" }, "run needs a <Novel>")]
    [InlineData(new[] { "run", "A", "B" }, "one <Novel>")]
    [InlineData(new[] { "run", "GW", "--max" }, "--max needs")]
    [InlineData(new[] { "run", "GW", "--max", "0" }, "--max needs")]
    [InlineData(new[] { "run", "GW", "--max", "ten" }, "--max needs")]
    [InlineData(new[] { "run", "GW", "--dry-run" }, "Unknown option '--dry-run'")]
    [InlineData(new[] { "list", "extra" }, "list takes no arguments")]
    [InlineData(new[] { "build" }, "build needs")]
    [InlineData(new[] { "import", "GW", "folder" }, "import needs")]
    [InlineData(new[] { "frobnicate" }, "Unknown command 'frobnicate'")]
    [InlineData(new[] { "run", "--enabled", "GW" }, "run --enabled takes no other arguments")]
    [InlineData(new[] { "upload", "GW", "--force" }, "Unknown option '--force' for upload")]
    [InlineData(new[] { "upload", "--dry-run" }, "upload needs")]
    [InlineData(new[] { "upload-file" }, "upload-file needs")]
    [InlineData(new[] { "upload-file", "a.epub", "b.epub" }, "one <path.epub>")]
    [InlineData(new[] { "upload-file", "a.epub", "--author" }, "--author needs")]
    [InlineData(new[] { "upload-file", "a.epub", "--yes" }, "Unknown option '--yes'")]
    public void BadArguments_GiveAClearMessage(string[] args, string expected)
    {
        var error = Assert.IsType<UsageError>(CommandLine.Parse(args));
        Assert.Contains(expected, error.Message);
    }

    [Fact]
    public void OtherCommands_Parse()
    {
        Assert.IsType<ListCommand>(CommandLine.Parse(new[] { "list" }));
        Assert.Equal(new BuildCommand("GW"), CommandLine.Parse(new[] { "build", "GW" }));
        Assert.Equal(new UploadCommand("GW"), CommandLine.Parse(new[] { "upload", "GW" }));
        Assert.Equal(new UploadCommand("GW", DryRun: true), CommandLine.Parse(new[] { "upload", "--dry-run", "GW" }));
        Assert.Equal(new UploadFileCommand("v.epub"), CommandLine.Parse(new[] { "upload-file", "v.epub" }));
        Assert.Equal(new UploadFileCommand("v.epub", DryRun: true, Author: "Kim Ga", AllowDuplicate: true),
            CommandLine.Parse(new[] { "upload-file", "--author", "Kim Ga", "v.epub", "--allow-duplicate", "--dry-run" }));
        Assert.Equal(new ImportCommand("GW", "old", "https://x/{n}"), CommandLine.Parse(new[] { "import", "GW", "old", "https://x/{n}" }));
    }

    [Fact]
    public void RunOptions_ApplyToACopy_NeverTheLoadedNovel()
    {
        var novel = new Novel { NovelIdentifier = "GW", Loop = 500, RunFirstChapterOnly = true, UploadToCalibre = true };
        var copy = new RunCommand("GW", 10, NoUpload: true).Options.ApplyTo(novel);

        Assert.NotSame(novel, copy);
        Assert.Equal(10, copy.Loop);
        Assert.False(copy.RunFirstChapterOnly); // --max decides how many
        Assert.False(copy.UploadToCalibre);
        Assert.Equal(500, novel.Loop);          // the loaded novel is unchanged
        Assert.True(novel.RunFirstChapterOnly);
        Assert.True(novel.UploadToCalibre);
    }

    [Fact]
    public void RunWithoutOptions_KeepsTheNovelsSettings()
    {
        var novel = new Novel { NovelIdentifier = "GW", Loop = 500, RunFirstChapterOnly = true, UploadToCalibre = true };
        var copy = new RunCommand("GW", null, false).Options.ApplyTo(novel);
        Assert.Equal(500, copy.Loop);
        Assert.True(copy.RunFirstChapterOnly);
        Assert.True(copy.UploadToCalibre);
    }

    [Fact]
    public void NovelCopy_DoesNotShareLists()
    {
        var novel = new Novel { NovelIdentifier = "GW", ExcludedSelectors = new[] { ".ads" }, Notes = new List<string> { "a" } };
        var copy = novel.Copy();
        copy.ExcludedSelectors[0] = ".changed";
        copy.Notes.Add("b");
        Assert.Equal(".ads", novel.ExcludedSelectors[0]);
        Assert.Single(novel.Notes);
    }
}

/// <summary>Phase 2: the `list` table.</summary>
public class NovelStatusTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));

    private readonly RunHistory _history;

    public NovelStatusTests()
    {
        Directory.CreateDirectory(_root);
        _history = new RunHistory(_root, TestConfig.NewDatabase(_root));
    }
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static SiteProfileSet Sites(OverrideMode? mode = null, int basedOn = 20261206) => new(
        new Dictionary<string, SiteProfile> { ["Fenrirealm"] = new() { Version = 20261206 } },
        mode == null ? null : new Dictionary<string, SiteOverride> { ["Fenrirealm"] = new() { Mode = mode.Value, BasedOnVersion = basedOn } });

    private void SaveState(string id, NovelState state)
    {
        Directory.CreateDirectory(Path.Combine(_root, id));
        File.WriteAllText(Path.Combine(_root, id, "state.json"), JsonConvert.SerializeObject(state));
    }

    [Fact]
    public void ReadsSavedProgress_AndSkipsTheBlankTemplate()
    {
        SaveState("GW", new NovelState
        {
            NovelIdentifier = "GW",
            LastChapterNumber = 511,
            UpdatedAt = new DateTime(2026, 12, 6, 23, 8, 0),
            Chapters = Enumerable.Range(1, 511).Select(n => new ChapterRecord { Number = n }).ToList(),
            PendingUploads = new List<string> { "GW (501 - 600).epub" },
        });
        var novels = new[]
        {
            new Novel { NovelIdentifier = "GW", Site = "Fenrirealm", UploadToCalibre = true },
            new Novel { NovelIdentifier = "" },             // blank template entry
            new Novel { NovelIdentifier = "New", IsEnabled = true }, // never run
        };

        var rows = NovelStatus.For(novels, Sites(), _history, _root);

        Assert.Equal(new[] { "GW", "New" }, rows.Select(r => r.Novel));
        Assert.Equal(new NovelStatus("GW", false, "Fenrirealm", 511, 511, new DateTime(2026, 12, 6, 23, 8, 0), true, 1), rows[0]);
        Assert.Equal(new NovelStatus("New", true, "-", 0, 0, null, false, 0), rows[1]);
    }

    [Fact]
    public void ANovelAtChapterZero_ShowsZero_NotNoProgress()
    {
        var state = new NovelState { NovelIdentifier = "Asura" };
        Assert.False(state.HasProgress);
        new NovelStore("Asura", _root).SaveChapter(state, 0, "Chapter 0 - Prologue", "https://example.com/chapter/0", "<p>x</p>");
        Assert.True(state.HasProgress); // a run resumes from chapter 0 instead of starting over
        SaveState("Asura", state);

        var rows = NovelStatus.For(new[] { new Novel { NovelIdentifier = "Asura" } }, Sites(), _history, _root);

        Assert.Equal(1, rows[0].ChaptersSaved);
        Assert.Equal(0, rows[0].LastChapter);
        Assert.Matches(@"Asura\s.*\s0\s", NovelStatus.Table(rows));
    }

    [Fact]
    public void ShowsTheLastResult()
    {
        _history.SaveResult(new RunResult
        {
            Novel = "GB", Kind = JobKind.Run, Outcome = RunOutcome.Stopped, Reason = "chapter 503 is locked",
            ChaptersSaved = 2, FirstChapter = 501, LastChapter = 502,
        });
        var rows = NovelStatus.For(new[] { new Novel { NovelIdentifier = "GB" }, new Novel { NovelIdentifier = "New" } }, Sites(), _history, _root);

        Assert.Equal("run: Stopped: chapter 503 is locked, saved 2 chapter(s) (501-502)", rows[0].LastResult);
        Assert.Equal("", rows[1].LastResult);
        Assert.Contains("run: Stopped: chapter 503", NovelStatus.Table(rows));
    }

    [Fact]
    public void List_CreatesNoFolders()
    {
        NovelStatus.For(new[] { new Novel { NovelIdentifier = "NeverRan" } }, Sites(), _history, _root);
        Assert.False(Directory.Exists(Path.Combine(_root, "NeverRan")));
    }

    [Fact]
    public void SiteLabel_ShowsAnActiveOverride()
    {
        Assert.Equal("Fenrirealm", NovelStatus.SiteLabel("Fenrirealm", Sites()));
        Assert.Equal("Fenrirealm", NovelStatus.SiteLabel("Fenrirealm", Sites(OverrideMode.Default)));
        Assert.Equal("Fenrirealm (Custom)", NovelStatus.SiteLabel("Fenrirealm", Sites(OverrideMode.Custom)));
        Assert.Equal("Fenrirealm (Custom, older)", NovelStatus.SiteLabel("Fenrirealm", Sites(OverrideMode.Custom, basedOn: 20261101)));
        Assert.Equal("-", NovelStatus.SiteLabel("", Sites()));
    }

    [Fact]
    public void Table_IsAligned_WithReadableValues()
    {
        var table = NovelStatus.Table(new[]
        {
            new NovelStatus("GW", true, "Fenrirealm", 511, 511, new DateTime(2026, 12, 6, 23, 8, 0), true, 1),
            new NovelStatus("New", false, "-", 0, 0, null, false, 0),
        });
        var lines = table.TrimEnd().Split(Environment.NewLine);

        Assert.Equal(4, lines.Length); // header, rule, 2 rows
        Assert.StartsWith("Novel", lines[0]);
        Assert.Contains("2026-12-06 23:08", lines[2]);
        Assert.Contains("never", lines[3]);
        // Columns line up: "Site" starts at the same position in the header and every row.
        var siteColumn = lines[0].IndexOf("Site");
        Assert.Equal("Fenrirealm", lines[2].Substring(siteColumn, "Fenrirealm".Length));
        Assert.Equal("-", lines[3].Substring(siteColumn, 1));
    }
}

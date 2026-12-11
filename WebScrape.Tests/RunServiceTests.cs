using WebScrape;

namespace WebScrape.Tests;

/// <summary>Stands in for the scraper: each job waits until released (or stopped), then returns what Behave says.</summary>
internal sealed class FakeRunner : INovelJobRunner
{
    private readonly ManualResetEventSlim _release = new(false);
    public Func<Novel, JobKind, RunOptions, RunResult> Behave { get; set; } = (_, _, _) => new RunResult { Outcome = RunOutcome.UpToDate };
    public List<Novel> SeenNovels { get; } = new();
    public bool WaitForRelease { get; set; } = true;
    public CountdownEvent? Started { get; set; }

    public void Release() => _release.Set();

    public RunResult Run(Novel novel, JobKind kind, RunOptions options, IScrapeLog log, CancellationToken cancel)
    {
        lock (SeenNovels) { SeenNovels.Add(novel); }
        log.Info(novel.NovelIdentifier, $"fake {kind} started");
        Started?.Signal();
        if (WaitForRelease)
        {
            try { _release.Wait(cancel); }
            catch (OperationCanceledException) { return new RunResult { Outcome = RunOutcome.Cancelled }; }
        }
        return Behave(novel, kind, options);
    }
}

public class RunServiceTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRunner _runner = new();
    private readonly RunHistory _history;
    private readonly CollectingScrapeLog _echo = new();
    private readonly RunService _service;

    public RunServiceTests()
    {
        Directory.CreateDirectory(_root);
        _history = new RunHistory(_root, TestConfig.NewDatabase(_root));
        _service = new RunService(_runner, _history, _echo);
    }

    public void Dispose()
    {
        _runner.Release();
        foreach (var job in _service.ActiveJobs) { job.Completion.Wait(Timeout); }
        Directory.Delete(_root, recursive: true);
    }

    private static Novel N(string id) => new() { NovelIdentifier = id, Loop = 500 };

    private RunJob Start(string id, JobKind kind = JobKind.Run, RunOptions? options = null)
    {
        var job = _service.TryStart(N(id), kind, options, out var refusal);
        Assert.True(job != null, refusal);
        return job!;
    }

    private static RunResult Finish(RunJob job)
    {
        Assert.True(job.Completion.Wait(Timeout), "job didn't finish");
        return job.Completion.Result;
    }

    [Fact]
    public void OneJobPerNovel_SecondIsRefused_UntilTheFirstEnds()
    {
        var first = Start("GW");
        Assert.Null(_service.TryStart(N("GW"), JobKind.Build, null, out var refusal));
        Assert.Contains("GW already has a run job running", refusal);
        Assert.Same(first, _service.ActiveJob("gw")); // identifiers match case-insensitively, like folders on Windows

        _runner.Release();
        Finish(first);
        Assert.Empty(_service.ActiveJobs);
        Assert.NotNull(_service.TryStart(N("GW"), JobKind.Build, null, out _));
    }

    [Fact]
    public void ANovelOnAnUnknownSite_CantRun_ButCanBuild()
    {
        var novel = N("GW");
        novel.Unavailable = "its site 'Nope' isn't a known site profile";

        Assert.Null(_service.TryStart(novel, JobKind.Run, null, out var refusal));
        Assert.Contains("GW can't run", refusal);
        Assert.Contains("'Nope'", refusal);
        Assert.Empty(_service.ActiveJobs);

        var build = _service.TryStart(novel, JobKind.Build, null, out _);
        Assert.NotNull(build);
        _runner.Release();
        Assert.True(build!.Completion.Wait(Timeout));
    }

    [Fact]
    public void DifferentNovels_RunInParallel()
    {
        _runner.Started = new CountdownEvent(2);
        var a = Start("A");
        var b = Start("B");
        Assert.True(_runner.Started.Wait(Timeout), "both jobs should be running at the same time");
        Assert.Equal(2, _service.ActiveJobs.Count);
        _runner.Release();
        Finish(a);
        Finish(b);
    }

    [Fact]
    public void Stop_EndsTheJob_AsCancelled()
    {
        var job = Start("GW");
        Assert.True(_service.Stop("GW"));
        Assert.True(job.StopRequested);
        Assert.Equal(RunOutcome.Cancelled, Finish(job).Outcome);
        Assert.False(_service.Stop("GW")); // nothing running any more
    }

    [Fact]
    public void Result_IsStampedAndSaved_AndLogged()
    {
        _runner.WaitForRelease = false;
        _runner.Behave = (_, _, _) => new RunResult { Outcome = RunOutcome.Stopped, Reason = "chapter 503 is locked", ChaptersSaved = 1, FirstChapter = 502, LastChapter = 502 };

        var result = Finish(Start("GB"));

        Assert.Equal("GB", result.Novel);
        Assert.Equal(JobKind.Run, result.Kind);
        Assert.True(result.Finished >= result.Started);
        Assert.Equal(result, _history.LastResult("GB"));
        Assert.Contains(_echo.Lines, l => l.Message == "Result: Stopped: chapter 503 is locked, saved 1 chapter(s) (502-502)");
    }

    [Fact]
    public void AnException_BecomesAFailedResult()
    {
        _runner.WaitForRelease = false;
        _runner.Behave = (_, _, _) => throw new InvalidOperationException("Chrome crashed");

        var result = Finish(Start("GW"));

        Assert.Equal(RunOutcome.Failed, result.Outcome);
        Assert.Equal("Chrome crashed", result.Reason);
        Assert.True(result.IsProblem);
        Assert.Equal(RunOutcome.Failed, _history.LastResult("GW")!.Outcome);
        Assert.Empty(_service.ActiveJobs);
    }

    [Fact]
    public void Options_GoToACopy_NotTheLoadedNovel()
    {
        _runner.WaitForRelease = false;
        var novel = new Novel { NovelIdentifier = "GW", Loop = 500, UploadToCalibre = true };
        var job = _service.TryStart(novel, JobKind.Run, new RunOptions(MaxNewChapters: 3, NoUpload: true), out _)!;
        Finish(job);

        var seen = Assert.Single(_runner.SeenNovels);
        Assert.NotSame(novel, seen);
        Assert.Equal(3, seen.Loop);
        Assert.False(seen.UploadToCalibre);
        Assert.Equal(500, novel.Loop);
        Assert.True(novel.UploadToCalibre);
    }

    [Fact]
    public void CalibreOff_RunsDontUpload_AndUploadJobsAreRefused_ButNovelsKeepTheirSetting()
    {
        var calibreOn = false;
        var service = new RunService(_runner, _history, _echo, uploadsEnabled: () => calibreOn);
        _runner.WaitForRelease = false;
        var novel = new Novel { NovelIdentifier = "GW", UploadToCalibre = true };

        Assert.Null(service.TryStart(novel, JobKind.Upload, new RunOptions(DryRun: true), out var refusal));
        Assert.Equal(RunService.UploadsOffMessage, refusal);

        var job = service.TryStart(novel, JobKind.Run, RunOptions.None, out _)!;
        Finish(job);
        Assert.False(Assert.Single(_runner.SeenNovels).UploadToCalibre); // this run doesn't upload or queue
        Assert.True(novel.UploadToCalibre);                               // the novel's own setting is kept
        Assert.Contains(job.Lines, l => l.Message.Contains("turned off in Settings"));

        calibreOn = true; // read at each start: turning it on takes effect for the next job
        Finish(service.TryStart(novel, JobKind.Run, RunOptions.None, out _)!);
        Assert.True(_runner.SeenNovels[1].UploadToCalibre);
        Finish(service.TryStart(novel, JobKind.Build, RunOptions.None, out _)!); // building is never affected
    }

    [Fact]
    public void LogLines_AreLive_InTheFile_AndEchoed()
    {
        var job = Start("GW");
        Assert.True(SpinWait.SpinUntil(() => job.Lines.Count > 0, Timeout));
        Assert.Equal("fake Run started", job.Lines[0].Message); // visible while the job is still running

        _runner.Release();
        Finish(job);
        var file = _history.ReadLog("GW", job.LogName);
        Assert.Contains("[GW] fake Run started", file);
        Assert.Contains("[GW] Result: Up to date", file);
        Assert.Contains(_echo.Lines, l => l.Message == "fake Run started");
    }

    [Fact]
    public void JobFinished_FiresAfterTheJobLeftTheActiveList()
    {
        _runner.WaitForRelease = false;
        RunResult? seen = null;
        var activeAtEvent = -1;
        _service.JobFinished += (_, r) => { seen = r; activeAtEvent = _service.ActiveJobs.Count; };
        Finish(Start("GW"));
        Assert.Equal(RunOutcome.UpToDate, seen?.Outcome);
        Assert.Equal(0, activeAtEvent);
    }
}

public class RunHistoryTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));

    public RunHistoryTests()
    {
        Directory.CreateDirectory(_root);
        _db = TestConfig.NewDatabase(_root);
    }

    private readonly AppDatabase _db;
    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public void Logs_AreNamedByTimeAndKind_NewestFirst_KeepingThe20Newest()
    {
        var history = new RunHistory(_root, _db);
        var start = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
        for (var i = 0; i < 25; i++) { history.StartLog("GW", JobKind.Run, start.AddMinutes(i)); }

        var logs = history.Logs("GW");
        Assert.Equal(RunHistory.KeepLogs, logs.Count);
        Assert.Equal($"{start.AddMinutes(24).LocalDateTime:yyyyMMdd-HHmmss}-run.log", logs[0]);
        Assert.Equal($"{start.AddMinutes(5).LocalDateTime:yyyyMMdd-HHmmss}-run.log", logs[^1]);
    }

    [Fact]
    public void TwoLogsInTheSameSecond_DontOverwriteEachOther()
    {
        var history = new RunHistory(_root, _db);
        var t = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
        var a = history.StartLog("GW", JobKind.Build, t);
        var b = history.StartLog("GW", JobKind.Build, t);
        Assert.NotEqual(a, b);
        Assert.Equal(2, history.Logs("GW").Count);
    }

    [Fact]
    public void AppendAndRead()
    {
        var history = new RunHistory(_root, _db);
        var name = history.StartLog("GW", JobKind.Upload, DateTimeOffset.Now);
        history.AppendLog("GW", name, new LogLine(DateTimeOffset.Now, "GW", LogLevel.Warning, "careful"));
        Assert.EndsWith("[GW] WARNING: careful" + Environment.NewLine, history.ReadLog("GW", name));
    }

    [Theory]
    [InlineData("../state.json")]
    [InlineData("..\\..\\x.log")]
    [InlineData("notes.txt")]
    [InlineData("")]
    public void OnlyPlainLogNames_AreRead(string name) =>
        Assert.Throws<ArgumentException>(() => new RunHistory(_root, _db).ReadLog("GW", name));

    [Fact]
    public void Reading_CreatesNoFolders()
    {
        var history = new RunHistory(_root, _db);
        Assert.Null(history.LastResult("NeverRan"));
        Assert.Empty(history.Logs("NeverRan"));
        Assert.False(Directory.Exists(Path.Combine(_root, "NeverRan")));
    }

    [Fact]
    public void LastResult_RoundTrips()
    {
        var history = new RunHistory(_root, _db);
        var result = new RunResult
        {
            Novel = "GW", Kind = JobKind.Run, Outcome = RunOutcome.LimitReached,
            Started = new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.FromHours(-6)),
            Finished = new DateTimeOffset(2026, 12, 7, 9, 5, 0, TimeSpan.FromHours(-6)),
            ChaptersSaved = 10, FirstChapter = 502, LastChapter = 511, VolumesBuilt = 1, PendingUploads = 1,
        };
        history.SaveResult(result);
        Assert.Equal(result, history.LastResult("GW"));
        Assert.Equal(result, history.LastResult("gw")); // matched ignoring case, like novel ids
        Assert.False(File.Exists(Path.Combine(_root, "GW", RunHistory.LastRunFileName))); // in the database now
        var json = _db.Get(AppDatabase.RunResults, "GW")!;
        Assert.DoesNotContain("Summary", json);
        Assert.Contains("\"Outcome\": \"LimitReached\"", json); // names, not numbers, so the row reads by hand
    }
}

public class RunResultTests
{
    [Theory]
    [InlineData(RunOutcome.UpToDate, "", 0, "Up to date")]
    [InlineData(RunOutcome.LimitReached, "", 10, "Limit reached, saved 10 chapter(s) (502-511)")]
    [InlineData(RunOutcome.Stopped, "chapter 503 is locked", 0, "Stopped: chapter 503 is locked")]
    [InlineData(RunOutcome.Cancelled, "", 3, "Cancelled, saved 3 chapter(s) (502-504)")]
    [InlineData(RunOutcome.Failed, "Chrome crashed", 0, "Failed: Chrome crashed")]
    public void Summary_ReadsWell(RunOutcome outcome, string reason, int saved, string expected)
    {
        var result = new RunResult
        {
            Outcome = outcome, Reason = reason, ChaptersSaved = saved,
            FirstChapter = saved > 0 ? 502 : null, LastChapter = saved > 0 ? 501 + saved : null,
        };
        Assert.Equal(expected, result.Summary);
    }

    [Fact]
    public void Pause_EndsEarly_WhenStopped()
    {
        using var stop = new CancellationTokenSource();
        Assert.True(ChapterWait.Pause(TimeSpan.FromMilliseconds(1), stop.Token));
        stop.Cancel();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Assert.False(ChapterWait.Pause(TimeSpan.FromSeconds(30), stop.Token));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
    }
}

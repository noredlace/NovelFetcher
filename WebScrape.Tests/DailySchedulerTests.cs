using WebScrape;

namespace WebScrape.Tests;

/// <summary>Phase 5: the daily schedule, with a fake clock and the fake runner (no Chrome).</summary>
public class DailySchedulerTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly FakeRunner _runner = new();
    private readonly RunService _runs;
    private readonly CollectingScrapeLog _log = new();
    private AppSettings _settings = new() { ScheduleEnabled = true, DailyRunTime = "03:00" };
    private List<Novel> _novels = new()
    {
        new Novel { NovelIdentifier = "A", IsEnabled = true, UploadToCalibre = true },
        new Novel { NovelIdentifier = "B", IsEnabled = true },
        new Novel { NovelIdentifier = "C", IsEnabled = true },
        new Novel { NovelIdentifier = "Off", IsEnabled = false },
    };
    private DateTime _now = new(2026, 12, 9, 2, 59, 0);

    public DailySchedulerTests()
    {
        Directory.CreateDirectory(_root);
        _runs = new RunService(_runner, new RunHistory(_root, TestConfig.NewDatabase(_root)));
    }

    public void Dispose()
    {
        _runner.Release();
        foreach (var job in _runs.ActiveJobs) { job.Completion.Wait(Timeout); }
        Directory.Delete(_root, recursive: true);
    }

    private DailyScheduler NewScheduler() => new(_runs, () => _settings, () => _novels, _log, () => _now);

    private IEnumerable<string> Running() => _runs.ActiveJobs.Select(j => j.Novel).OrderBy(n => n);

    private void WaitUntilIdle()
    {
        foreach (var job in _runs.ActiveJobs) { Assert.True(job.Completion.Wait(Timeout), "job didn't finish"); }
    }

    [Fact]
    public void AtTheTime_EnabledNovelsRun_TwoAtATime_TheRestWait()
    {
        var scheduler = NewScheduler();
        scheduler.Tick();
        Assert.Empty(_runs.ActiveJobs); // 02:59, not yet

        _now = new DateTime(2026, 12, 9, 3, 0, 10);
        scheduler.Tick();

        Assert.Equal(new[] { "A", "B" }, Running());
        Assert.Equal(new[] { "C" }, scheduler.Waiting);
        Assert.DoesNotContain(_runs.ActiveJobs, j => j.Novel == "Off");
        Assert.All(_runs.ActiveJobs, j => Assert.True(j.Options.Scheduled));
        Assert.Contains(_log.Lines, l => l.Message.StartsWith("Daily run: 3 enabled novel(s), at most 2 at a time"));

        _runner.Release();
        WaitUntilIdle();
        _now = _now.AddSeconds(15);
        scheduler.Tick();
        WaitUntilIdle();

        Assert.Empty(scheduler.Waiting);
        Assert.Equal(3, _runner.SeenNovels.Count);
        Assert.True(_runs.History.LastResult("C")!.Scheduled); // shown as "scheduled" on the Novels page
        Assert.True(_runner.SeenNovels.Single(n => n.NovelIdentifier == "A").UploadToCalibre); // uploads follow the novel
    }

    [Fact]
    public void StartingAfterTheTime_DoesntRun_UntilTomorrow()
    {
        _now = new DateTime(2026, 12, 9, 3, 5, 0); // e.g. the container restarted after an update
        var scheduler = NewScheduler();
        scheduler.Tick();
        _now = _now.AddHours(5);
        scheduler.Tick();
        Assert.Empty(_runs.ActiveJobs);
        Assert.Equal(new DateTime(2026, 12, 10, 3, 0, 0), scheduler.NextRun);

        _now = new DateTime(2026, 12, 10, 3, 0, 5);
        scheduler.Tick();
        Assert.Equal(2, _runs.ActiveJobs.Count);
    }

    [Fact]
    public void OnceADay_EvenWithManyTicks()
    {
        _runner.WaitForRelease = false;
        var scheduler = NewScheduler();
        for (var t = new DateTime(2026, 12, 9, 2, 59, 0); t < new DateTime(2026, 12, 9, 4, 0, 0); t = t.AddSeconds(15))
        {
            _now = t;
            scheduler.Tick();
            WaitUntilIdle();
        }
        Assert.Equal(3, _runner.SeenNovels.Count); // A, B, C once each
    }

    [Fact]
    public void ManualRunsCountTowardTheLimit_AndARunningNovelIsSkipped()
    {
        var scheduler = NewScheduler();
        _runs.TryStart(_novels[0], JobKind.Run, RunOptions.None, out _); // A started by hand
        _now = new DateTime(2026, 12, 9, 3, 0, 1);

        scheduler.Tick();

        Assert.Equal(new[] { "A", "B" }, Running());                // only one more Chrome
        Assert.Contains(_log.Lines, l => l.Novel == "A" && l.Message.Contains("skipped") && l.Message.Contains("already has"));
        Assert.Equal(new[] { "C" }, scheduler.Waiting);
    }

    [Fact]
    public void ScheduleOff_OrNoEnabledNovels_RunsNothing()
    {
        _settings = new AppSettings { ScheduleEnabled = false, DailyRunTime = "03:00" };
        var scheduler = NewScheduler();
        _now = new DateTime(2026, 12, 9, 3, 0, 1);
        scheduler.Tick();
        Assert.Empty(_runs.ActiveJobs);
        Assert.Null(scheduler.NextRun);

        _settings = new AppSettings { ScheduleEnabled = true, DailyRunTime = "03:00" };
        _novels = _novels.Where(n => !n.IsEnabled).ToList();
        _now = new DateTime(2026, 12, 10, 3, 0, 1);
        scheduler.Tick();
        Assert.Empty(_runs.ActiveJobs);
        Assert.Contains(_log.Lines, l => l.Message.Contains("no novels are enabled"));
    }

    [Fact]
    public void ChangingTheTime_AppliesAtOnce()
    {
        _now = new DateTime(2026, 12, 9, 2, 58, 30);
        var scheduler = NewScheduler();
        _settings = new AppSettings { ScheduleEnabled = true, DailyRunTime = "02:59" };
        _now = new DateTime(2026, 12, 9, 2, 59, 30);
        scheduler.Tick();
        Assert.Equal(2, _runs.ActiveJobs.Count);
    }

    [Fact]
    public void ANovelDisabledWhileWaiting_IsSkipped()
    {
        var scheduler = NewScheduler();
        _now = new DateTime(2026, 12, 9, 3, 0, 1);
        scheduler.Tick();
        _novels[2].IsEnabled = false; // C, still waiting

        _runner.Release();
        WaitUntilIdle();
        scheduler.Tick();

        Assert.Empty(scheduler.Waiting);
        Assert.DoesNotContain(_runner.SeenNovels, n => n.NovelIdentifier == "C");
        Assert.Contains(_log.Lines, l => l.Novel == "C" && l.Message.Contains("no longer enabled"));
    }

    [Fact]
    public void ATickAcrossMidnight_StillCatchesAJustAfterMidnightTime()
    {
        _settings = new AppSettings { ScheduleEnabled = true, DailyRunTime = "00:00" };
        _now = new DateTime(2026, 12, 9, 23, 59, 50);
        var scheduler = NewScheduler();
        _now = new DateTime(2026, 12, 10, 0, 0, 5);
        scheduler.Tick();
        Assert.Equal(2, _runs.ActiveJobs.Count);
    }

    [Fact]
    public void ScheduledRuns_UseTheNovelsScheduledLimit()
    {
        _novels[0].Loop = 1000;        // manual limit
        _novels[0].ScheduledLoop = 7;  // daily limit
        var scheduler = NewScheduler();
        _now = new DateTime(2026, 12, 9, 3, 0, 1);
        scheduler.Tick();
        _runner.Release();
        WaitUntilIdle();

        Assert.Equal(7, _runner.SeenNovels.Single(n => n.NovelIdentifier == "A").Loop);
        Assert.Equal(1000, _novels[0].Loop); // the loaded novel isn't changed
    }
}

/// <summary>Two run limits per novel: manual (Loop, Run box overrides) and scheduled (ScheduledLoop).</summary>
public class RunLimitTests
{
    private static Novel Novel() => new() { NovelIdentifier = "GW", Loop = 50, ScheduledLoop = 10 };

    [Fact]
    public void AManualRun_UsesTheManualLimit() => Assert.Equal(50, RunOptions.None.ApplyTo(Novel()).Loop);

    [Fact]
    public void AScheduledRun_UsesTheScheduledLimit() => Assert.Equal(10, new RunOptions(Scheduled: true).ApplyTo(Novel()).Loop);

    [Fact]
    public void TheRunBox_WinsOverBoth()
    {
        Assert.Equal(300, new RunOptions(MaxNewChapters: 300).ApplyTo(Novel()).Loop);
        Assert.Equal(300, new RunOptions(MaxNewChapters: 300, Scheduled: true).ApplyTo(Novel()).Loop);
    }

    [Fact]
    public void ExistingNovels_GetTen_ForScheduledRuns_WithoutAnyChange()
    {
        // Stored entries from before this setting have no ScheduledLoop: they read as 10, and it isn't written back while it's 10.
        var stored = ConfigJson.Parse<Novel>("""{ "NovelIdentifier": "AR", "Loop": 992 }""", "test");
        Assert.Equal(10, stored.ScheduledLoop);
        Assert.Equal(992, stored.Loop);
        Assert.DoesNotContain("ScheduledLoop", NovelEditor.ToJson(stored).ToString());
    }
}

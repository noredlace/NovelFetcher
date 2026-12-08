using WebScrape;

namespace WebScrape.Tests;

/// <summary>The Settings page's settings (one row in the database): the daily schedule.</summary>
public class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly AppDatabase _db;

    public AppSettingsTests()
    {
        Directory.CreateDirectory(_dir);
        _db = TestConfig.NewDatabase(_dir);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void NothingSaved_MeansScheduleOff_At3am()
    {
        var settings = AppSettings.Load(_db);
        Assert.False(settings.ScheduleEnabled);
        Assert.Equal(new TimeOnly(3, 0), settings.RunTime);
        Assert.Equal(0, _db.Count(AppDatabase.Settings)); // loading saves nothing
    }

    [Fact]
    public void Saving_RoundTrips()
    {
        new AppSettings { ScheduleEnabled = true, DailyRunTime = "04:30" }.Save(_db);
        new AppSettings { ScheduleEnabled = true, DailyRunTime = "05:15" }.Save(_db);

        var loaded = AppSettings.Load(_db);
        Assert.True(loaded.ScheduleEnabled);
        Assert.Equal(new TimeOnly(5, 15), loaded.RunTime);
        Assert.Equal(1, _db.Count(AppDatabase.Settings));
        Assert.DoesNotContain("RunTime\"", _db.Get(AppDatabase.Settings, AppSettings.Key)!.Replace("DailyRunTime", "")); // computed property not stored
    }

    [Theory]
    [InlineData("3:00")]
    [InlineData("25:00")]
    [InlineData("3am")]
    [InlineData("")]
    public void BadTimes_AreRefused(string time)
    {
        var settings = new AppSettings { DailyRunTime = time };
        Assert.Single(settings.Validate());
        Assert.Throws<InvalidOperationException>(() => settings.Save(_db));
        Assert.Equal(0, _db.Count(AppDatabase.Settings));
    }

    [Fact]
    public void AnOldSettingsFile_IsReadForTheImport_WithTheSameChecks()
    {
        var path = Path.Combine(_dir, AppSettings.FileName);
        Assert.Null(AppSettings.ReadFile(path));

        File.WriteAllText(path, """{ "ScheduleEnabled": true, "DailyRunTime": "04:00" }""");
        Assert.Equal(new TimeOnly(4, 0), AppSettings.ReadFile(path)!.RunTime);

        File.WriteAllText(path, """{ "ScheduleEnabled": true, "DailyRunTime": "3am" }""");
        Assert.Contains("isn't a time", Assert.Throws<InvalidOperationException>(() => AppSettings.ReadFile(path)).Message);

        File.WriteAllText(path, """{ "ScheduleEnable": true }""");
        Assert.Throws<InvalidOperationException>(() => AppSettings.ReadFile(path)); // typo in a field name
    }

    [Fact]
    public void NextRun_IsTodayIfStillAhead_ElseTomorrow_AndNoneWhenOff()
    {
        var settings = new AppSettings { ScheduleEnabled = true, DailyRunTime = "03:00" };
        Assert.Equal(new DateTime(2026, 12, 8, 3, 0, 0), settings.NextRun(new DateTime(2026, 12, 8, 1, 0, 0)));
        Assert.Equal(new DateTime(2026, 12, 9, 3, 0, 0), settings.NextRun(new DateTime(2026, 12, 8, 3, 0, 0)));
        Assert.Equal(new DateTime(2026, 12, 9, 3, 0, 0), settings.NextRun(new DateTime(2026, 12, 8, 17, 0, 0)));

        settings.ScheduleEnabled = false;
        Assert.Null(settings.NextRun(new DateTime(2026, 12, 8, 1, 0, 0)));
    }
}

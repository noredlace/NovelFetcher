using WebScrape;

namespace WebScrape.Tests;

/// <summary>The Settings page's settings (novels/settings.json): the daily schedule.</summary>
public class AppSettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private string PathIn => Path.Combine(_dir, "data", AppSettings.FileName);

    public AppSettingsTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void NoFile_MeansScheduleOff_At3am()
    {
        var settings = AppSettings.Load(PathIn);
        Assert.False(settings.ScheduleEnabled);
        Assert.Equal(new TimeOnly(3, 0), settings.RunTime);
        Assert.False(File.Exists(PathIn)); // loading creates nothing
    }

    [Fact]
    public void Saving_RoundTrips_AndKeepsABackup()
    {
        new AppSettings { ScheduleEnabled = true, DailyRunTime = "04:30" }.Save(PathIn);
        new AppSettings { ScheduleEnabled = true, DailyRunTime = "05:15" }.Save(PathIn);

        var loaded = AppSettings.Load(PathIn);
        Assert.True(loaded.ScheduleEnabled);
        Assert.Equal(new TimeOnly(5, 15), loaded.RunTime);
        Assert.True(File.Exists(PathIn + ".bak"));
        Assert.DoesNotContain("RunTime\"", File.ReadAllText(PathIn).Replace("DailyRunTime", "")); // computed property not written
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
        Assert.Throws<InvalidOperationException>(() => settings.Save(PathIn));
        Assert.False(File.Exists(PathIn));
    }

    [Fact]
    public void ABadTimeInTheFile_IsALoadError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathIn)!);
        File.WriteAllText(PathIn, """{ "ScheduleEnabled": true, "DailyRunTime": "3am" }""");
        Assert.Contains("isn't a time", Assert.Throws<InvalidOperationException>(() => AppSettings.Load(PathIn)).Message);
    }

    [Fact]
    public void ATypoInTheFile_IsALoadError()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathIn)!);
        File.WriteAllText(PathIn, """{ "ScheduleEnable": true }""");
        Assert.Throws<InvalidOperationException>(() => AppSettings.Load(PathIn));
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

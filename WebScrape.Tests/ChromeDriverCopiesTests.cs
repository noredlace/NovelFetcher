using WebScrape;

namespace WebScrape.Tests;

/// <summary>
/// Per-novel ChromeDriver copies, so novels running in parallel don't patch/run the same file
/// ("Text file busy" on Linux, found in spike S1). Uses a fake driver file in a temp folder.
/// </summary>
public class ChromeDriverCopiesTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _driver;

    public ChromeDriverCopiesTests()
    {
        Directory.CreateDirectory(_dir);
        _driver = Path.Combine(_dir, OperatingSystem.IsWindows() ? "chromedriver.exe" : "chromedriver");
        File.WriteAllText(_driver, "driver v1");
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void EachNovel_GetsItsOwnCopy()
    {
        var a = ChromeDriverCopies.ForNovel(_driver, "AbsoluteRegression");
        var b = ChromeDriverCopies.ForNovel(_driver, "MagicAcademysGeniusBlinker");

        Assert.NotEqual(a, b);
        Assert.NotEqual(Path.GetFullPath(_driver), Path.GetFullPath(a));
        Assert.Equal(Path.GetFileName(_driver), Path.GetFileName(a)); // same file name, different folder
        Assert.Equal("driver v1", File.ReadAllText(a));
        Assert.Equal("driver v1", File.ReadAllText(b));
    }

    [Fact]
    public void SameNovelTwice_ReusesTheCopy_AndKeepsItsPatches()
    {
        var first = ChromeDriverCopies.ForNovel(_driver, "AbsoluteRegression");
        File.WriteAllText(first, "driver v1, patched by undetected driver"); // patched after the copy: newer than the original
        var second = ChromeDriverCopies.ForNovel(_driver, "AbsoluteRegression");

        Assert.Equal(first, second);
        Assert.Equal("driver v1, patched by undetected driver", File.ReadAllText(second));
    }

    [Fact]
    public void UpdatedOriginal_RefreshesTheCopy()
    {
        var copy = ChromeDriverCopies.ForNovel(_driver, "AbsoluteRegression");
        File.SetLastWriteTimeUtc(copy, DateTime.UtcNow.AddHours(-2));
        File.WriteAllText(_driver, "driver v2"); // e.g. Chrome updated, so ChromeDriverInstaller downloaded a new driver
        File.SetLastWriteTimeUtc(_driver, DateTime.UtcNow.AddHours(-1));

        ChromeDriverCopies.ForNovel(_driver, "AbsoluteRegression");
        Assert.Equal("driver v2", File.ReadAllText(copy));
    }

    [Fact]
    public void ManyNovelsAtOnce_AllGetWorkingCopies()
    {
        var ids = Enumerable.Range(1, 8).Select(i => $"Novel{i}").ToArray();
        var paths = new string[ids.Length];
        Parallel.For(0, ids.Length, i => paths[i] = ChromeDriverCopies.ForNovel(_driver, ids[i]));

        Assert.Equal(ids.Length, paths.Distinct().Count());
        Assert.All(paths, p => Assert.Equal("driver v1", File.ReadAllText(p)));
    }

    [Fact]
    public void OnLinux_TheCopyIsExecutable()
    {
        if (OperatingSystem.IsWindows()) { return; } // CI runs this on Linux
        var copy = ChromeDriverCopies.ForNovel(_driver, "AbsoluteRegression");
        Assert.True(File.GetUnixFileMode(copy).HasFlag(UnixFileMode.UserExecute));
    }

    [Theory]
    [InlineData("AbsoluteRegression", "AbsoluteRegression")]
    [InlineData("The Youngest Son of the Eunhae Merchant", "The Youngest Son of the Eunhae Merchant")]
    [InlineData("a/b", "a-b")]
    [InlineData("", "unnamed")]
    public void SafeName_KeepsReadableNames_AndReplacesInvalidCharacters(string id, string expected)
    {
        Assert.Equal(expected, ChromeDriverCopies.SafeName(id));
    }

    [Fact]
    public void EveryConfiguredNovel_GetsADistinctFolder()
    {
        // Two novels sharing a driver folder would share a driver file again.
        var names = new NovelCollection().Novels.Where(n => n.NovelIdentifier != "")
            .Select(n => ChromeDriverCopies.SafeName(n.NovelIdentifier).ToLowerInvariant()).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
    }
}

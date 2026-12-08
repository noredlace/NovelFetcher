using WebScrape;

namespace WebScrape.Tests;

/// <summary>Listing built volumes and uploading chosen ones by hand (fake upload, no Calibre).</summary>
public class VolumesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly NovelStore _store;
    private readonly List<string> _log = new();

    public VolumesTests()
    {
        _store = new NovelStore("GW", _root);
        foreach (var name in new[] { "GW (501 - 600).epub", "GW (1 - 100).epub", "GW (101 - 200).epub" })
        {
            File.WriteAllText(Path.Combine(_store.EpubDirectory, name), "epub");
        }
        File.WriteAllText(Path.Combine(_store.EpubDirectory, "notes.txt"), "not a volume");
        _store.SaveState(new NovelState { NovelIdentifier = "GW", PendingUploads = new List<string> { "GW (501 - 600).epub" } });
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private List<string> Pending() => _store.LoadState()!.PendingUploads;

    [Fact]
    public void List_IsInVolumeOrder_AndMarksQueuedOnes()
    {
        var volumes = Volumes.List(_root, "GW");

        Assert.Equal(new[] { "GW (1 - 100).epub", "GW (101 - 200).epub", "GW (501 - 600).epub" }, volumes.Select(v => v.FileName));
        Assert.Equal(new[] { false, false, true }, volumes.Select(v => v.Pending));
        Assert.Equal(1, volumes[0].FirstChapter);
    }

    [Fact]
    public void List_OfANovelThatNeverRan_IsEmpty_AndCreatesNothing()
    {
        Assert.Empty(Volumes.List(_root, "Never"));
        Assert.False(Directory.Exists(Path.Combine(_root, "Never")));
    }

    [Fact]
    public void UploadingChosenVolumes_UploadsOnlyThose_AndUnqueuesThem()
    {
        var uploaded = new List<string>();
        var result = Volumes.Upload(_store, new[] { "GW (1 - 100).epub", "GW (501 - 600).epub" }, dryRun: false,
            path => { uploaded.Add(Path.GetFileName(path)); return true; }, _log.Add);

        Assert.Equal(new[] { "GW (1 - 100).epub", "GW (501 - 600).epub" }, uploaded);
        Assert.Empty(Pending());
        Assert.Equal(RunOutcome.Done, result.Outcome);
        Assert.Equal("Uploaded 2 volume(s)", result.Reason);
        Assert.Contains(_log, l => l.Contains("GW (501 - 600).epub; it's no longer queued"));
    }

    [Fact]
    public void ADryRun_ChecksWithoutChangingTheQueue()
    {
        var result = Volumes.Upload(_store, new[] { "GW (501 - 600).epub" }, dryRun: true, _ => true, _log.Add);

        Assert.Equal(new[] { "GW (501 - 600).epub" }, Pending());
        Assert.Equal("Dry run: 1 volume(s) checked", result.Reason);
        Assert.Equal(1, result.PendingUploads);
    }

    [Fact]
    public void AFailedUpload_StaysQueued_AndTheJobSaysSo()
    {
        var result = Volumes.Upload(_store, new[] { "GW (501 - 600).epub", "GW (1 - 100).epub" }, dryRun: false,
            path => !path.Contains("501"), _log.Add);

        Assert.Equal(new[] { "GW (501 - 600).epub" }, Pending());
        Assert.Equal(RunOutcome.Stopped, result.Outcome);
        Assert.Equal("1 of 2 volume(s) failed to upload", result.Reason);
    }

    [Theory]
    [InlineData("../GB/epub/GB (1 - 100).epub")]
    [InlineData("..\\x.epub")]
    [InlineData("notes.txt")]
    [InlineData("GW (901 - 1000).epub")] // not built
    public void NamesOutsideTheBuiltVolumes_AreRefused(string name)
    {
        var called = false;
        var result = Volumes.Upload(_store, new[] { name }, dryRun: false, _ => called = true, _log.Add);

        Assert.False(called);
        Assert.Equal(RunOutcome.Stopped, result.Outcome);
        Assert.Contains(_log, l => l.Contains("isn't a built volume"));
    }

    [Theory]
    [InlineData("GW", "GW (1 - 100).epub", true)]
    [InlineData("GW", "../GB/epub/x.epub", false)]
    [InlineData("GW", "notes.txt", false)]
    [InlineData("GW", "GW (901 - 1000).epub", false)] // not built
    [InlineData("..", "GW (1 - 100).epub", false)]
    [InlineData("GW/../GW", "GW (1 - 100).epub", false)]
    public void Downloads_OnlyReachBuiltVolumes(string novel, string file, bool found)
    {
        var path = Volumes.PathOf(_root, novel, file);
        Assert.Equal(found, path != null);
        if (found) { Assert.Equal(Path.Combine(_store.EpubDirectory, file), path); }
    }

    [Fact]
    public void DownloadAll_ZipsEveryVolume_AndNothingElse()
    {
        using var zip = new MemoryStream();
        Assert.True(Volumes.WriteZip(_root, "GW", zip));

        zip.Position = 0;
        using var archive = new System.IO.Compression.ZipArchive(zip);
        Assert.Equal(new[] { "GW (1 - 100).epub", "GW (101 - 200).epub", "GW (501 - 600).epub" }, archive.Entries.Select(e => e.FullName));
        using var reader = new StreamReader(archive.Entries[0].Open());
        Assert.Equal("epub", reader.ReadToEnd());

        Assert.False(Volumes.WriteZip(_root, "Never", new MemoryStream()));
    }
}

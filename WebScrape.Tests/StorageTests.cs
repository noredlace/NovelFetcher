using WebScrape;

namespace WebScrape.Tests;

/// <summary>Stands in for ASP.NET Data Protection: reversible, but the stored text never equals the secret.</summary>
internal sealed class FakeProtector : ISecretProtector
{
    public string Protect(string plainText) => "enc:" + new string(plainText.Reverse().ToArray());

    public string Unprotect(string protectedText) =>
        protectedText.StartsWith("enc:") ? new string(protectedText[4..].Reverse().ToArray()) : throw new System.Security.Cryptography.CryptographicException("not ours");
}

/// <summary>ADR 0010: the database, the Calibre connection store, and the one-time import of the old files.</summary>
public class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "webscrape-tests-" + Guid.NewGuid().ToString("N"));
    private readonly string _data;
    private readonly FakeProtector _protector = new();
    private readonly CollectingScrapeLog _log = new();

    public StorageTests()
    {
        _data = Path.Combine(_dir, "data");
        Directory.CreateDirectory(_data);
    }

    public void Dispose()
    {
        CalibreSettings.Stored = null;
        Directory.Delete(_dir, recursive: true);
    }

    private string Write(string name, string text)
    {
        var path = Path.Combine(_dir, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private ImportSources Sources(string? stockNovels = null) => new(
        stockNovels ?? Write("stock-novels.json", """
            [
              { "NovelIdentifier": "A", "NovelName": "A", "URL": "https://x.example/a/1", "Loop": 10 },
              { "NovelIdentifier": "", "Loop": 1000 },
              { "NovelIdentifier": "B", "NovelName": "B", "URL": "https://x.example/b/1", "Loop": 20 }
            ]
            """),
        Path.Combine(_data, "novels.json"),
        Path.Combine(_data, "sites.json"),
        Path.Combine(_data, "site-overrides.json"),
        Path.Combine(_data, "settings.json"),
        Path.Combine(_dir, "calibre-config.json"),
        _data);

    private AppDatabase OpenApp(ImportSources? sources = null) =>
        AppStorage.Open(Path.Combine(_data, AppDatabase.FileName), sources ?? Sources(), _protector, _log);

    [Fact]
    public void AFreshInstall_IsSeededFromTheStarterList_InOrder_WithoutTheBlankEntry()
    {
        var db = OpenApp();

        Assert.Equal(new[] { "A", "B" }, NovelCatalog.LoadRaw(db).Select(n => n.NovelIdentifier));
        Assert.Contains(_log.Lines, l => l.Message.StartsWith("Imported 2 novel(s)"));
        Assert.NotNull(db.GetMeta(AppStorage.ImportedKey));
    }

    [Fact]
    public void TheOldLocalFiles_AreImported_AndLeftAsTheyWere()
    {
        var local = Write("data/novels.json", """[ { "NovelIdentifier": "B", "NovelName": "B mine", "URL": "https://x.example/b/1", "Loop": 99 }, { "NovelIdentifier": "C", "NovelName": "C", "URL": "https://x.example/c/1", "Loop": 5 } ]""");
        Write("data/sites.json", """{ "MySite": { "Version": 20261207, "TitleXPath": "//h1", "BodyXPath": "//main", "NextButtonXPath": "//a" } }""");
        Write("data/site-overrides.json", """{ "Fenrirealm": { "Mode": "Custom", "BasedOnVersion": 20261206, "TitleXPath": "//h3" } }""");
        Write("data/settings.json", """{ "ScheduleEnabled": true, "DailyRunTime": "04:15" }""");
        Write("data/B/last-run.json", """{ "Novel": "B", "Kind": "Run", "Outcome": "UpToDate" }""");
        Write("calibre-config.json", """{ "serverUrl": "http://calibre.invalid:8080", "library": "books", "username": "me", "password": "secret" }""");
        var before = File.ReadAllText(local);

        var db = OpenApp();

        Assert.Equal(new[] { "A", "B", "C" }, NovelCatalog.LoadRaw(db).Select(n => n.NovelIdentifier));
        Assert.Equal(99, NovelCatalog.LoadRaw(db)[1].Loop); // the local B replaced the stock one, as before
        Assert.Equal("//h1", db.Get(AppDatabase.Sites, "MySite") is { } site ? ConfigJson.Parse<SiteProfile>(site, "x").TitleXPath : null);
        Assert.NotNull(db.Get(AppDatabase.SiteOverrides, "Fenrirealm"));
        Assert.Equal(new TimeOnly(4, 15), AppSettings.Load(db).RunTime);
        Assert.Equal(RunOutcome.UpToDate, new RunHistory(_data, db).LastResult("B")!.Outcome);

        var calibre = CalibreSettingsStore.Read(db)!;
        Assert.Equal("http://calibre.invalid:8080", calibre.ServerUrl);
        Assert.True(calibre.HasPassword);
        Assert.Equal("secret", CalibreSettingsStore.Load(db, _protector)!.Password);

        Assert.True(AppSettings.Load(db).CalibreEnabled); // a Calibre config was imported, so uploads stay on
        Assert.Equal(before, File.ReadAllText(local)); // files untouched
        Assert.Contains(_log.Lines, l => l.Message.StartsWith("These files are no longer read"));
    }

    [Fact]
    public void AFreshInstall_StartsWithCalibreOff()
    {
        var db = OpenApp();
        Assert.False(AppSettings.Load(db).CalibreEnabled);
    }

    [Fact]
    public void TheImport_HappensOnce()
    {
        OpenApp();
        Write("data/novels.json", """[ { "NovelIdentifier": "Late", "NovelName": "Late", "URL": "https://x.example/l/1", "Loop": 5 } ]""");

        var db = OpenApp();

        Assert.Equal(new[] { "A", "B" }, NovelCatalog.LoadRaw(db).Select(n => n.NovelIdentifier));
        Assert.True(File.Exists(db.Path + ".bak")); // the second start backed up the existing database
    }

    [Fact]
    public void ABrokenOldFile_StopsTheImport_BeforeAnythingIsWritten()
    {
        Write("data/sites.json", """{ "MySite": { "Version": 20261207, "TitelXPath": "//h1" } }"""); // typo

        Assert.Throws<InvalidOperationException>(() => OpenApp());

        var db = new AppDatabase(Path.Combine(_data, AppDatabase.FileName));
        Assert.Equal(0, db.Count(AppDatabase.Novels));
        Assert.Null(db.GetMeta(AppStorage.ImportedKey)); // fix the file and start again
    }

    [Fact]
    public void Calibre_ThePasswordIsStoredEncrypted_AndNeverReadBack()
    {
        var db = OpenApp();
        CalibreSettingsStore.Save(db, _protector, " http://calibre.invalid:8080 ", "books", "me", "", "s3cret");

        var shown = CalibreSettingsStore.Read(db)!;
        Assert.True(shown.HasPassword);
        Assert.Equal("http://calibre.invalid:8080", shown.ServerUrl);
        Assert.DoesNotContain("s3cret", File.ReadAllText(db.Path)); // not in the database file
        Assert.Equal("s3cret", CalibreSettingsStore.Load(db, _protector)!.Password);

        // Saving without a new password keeps it; clearing removes it.
        CalibreSettingsStore.Save(db, _protector, "http://calibre.invalid:8080", "other", "me", "", newPassword: null);
        Assert.Equal("s3cret", CalibreSettingsStore.Load(db, _protector)!.Password);
        CalibreSettingsStore.Save(db, _protector, "http://calibre.invalid:8080", "other", "me", "", newPassword: null, clearPassword: true);
        Assert.False(CalibreSettingsStore.Read(db)!.HasPassword);
    }

    [Fact]
    public void Calibre_UploadsUseTheSavedConnection_ButEnvironmentVariablesWin()
    {
        var db = OpenApp();
        CalibreSettingsStore.Save(db, _protector, "http://saved.invalid:8080", "", "me", "", "pw");

        var resolved = CalibreSettings.Resolve(name => name == "CALIBRE_LIBRARY" ? "fromenv" : null, CalibreSettings.Stored!());

        Assert.Equal("http://saved.invalid:8080", resolved.ServerUrl);
        Assert.Equal("fromenv", resolved.Library);
        Assert.Equal("pw", resolved.Password);
        Assert.Equal(CalibreSettings.DefaultCalibredbPath, resolved.CalibredbPath); // empty = default
    }

    [Fact]
    public void Calibre_APasswordThatCantBeDecrypted_SaysSo()
    {
        var db = OpenApp();
        CalibreSettingsStore.Save(db, new OtherProtector(), "http://calibre.invalid:8080", "", "me", "", "pw");

        var ex = Assert.Throws<InvalidOperationException>(() => CalibreSettingsStore.Load(db, _protector));
        Assert.Contains("Set it again on the Settings page", ex.Message);
    }

    private sealed class OtherProtector : ISecretProtector
    {
        public string Protect(string plainText) => "other:" + plainText.Length;
        public string Unprotect(string protectedText) => throw new System.Security.Cryptography.CryptographicException();
    }

    [Fact]
    public void Rows_MatchKeysIgnoringCase_AndKeepTheirPlace()
    {
        var db = TestConfig.NewDatabase(_dir);
        db.Put(AppDatabase.Novels, "First", "{}");
        db.Put(AppDatabase.Novels, "Second", "{}");
        db.Put(AppDatabase.Novels, "FIRST", """{ "x": 1 }""");

        Assert.Equal(new[] { "First", "Second" }, db.All(AppDatabase.Novels).Select(r => r.Key));
        Assert.Equal("""{ "x": 1 }""", db.Get(AppDatabase.Novels, "first"));
        Assert.True(db.Delete(AppDatabase.Novels, "second"));
        Assert.Equal(1, db.Count(AppDatabase.Novels));
        Assert.Throws<ArgumentException>(() => db.Get("calibre_settings; --", "x"));
    }

    [Fact]
    public void ADatabaseFromANewerApp_IsRefused()
    {
        var db = TestConfig.NewDatabase(_dir);
        db.SetMeta("schema_version", "99");
        Assert.Contains("newer version", Assert.Throws<InvalidOperationException>(() => db.EnsureCreated()).Message);
    }
}

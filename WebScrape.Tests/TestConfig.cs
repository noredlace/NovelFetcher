using WebScrape;

namespace WebScrape.Tests;

/// <summary>
/// The stock config (config/novels.json and config/sites.json, copied next to the test assembly at build time), loaded
/// without any local files from the data folder, so tests see exactly what's in the repo.
/// </summary>
public static class TestConfig
{
    public static string StockNovelsPath => Path.Combine(AppContext.BaseDirectory, "config", NovelCatalog.FileName);
    public static string StockSitesPath => Path.Combine(AppContext.BaseDirectory, "config", SiteProfileSet.StockFileName);

    public static SiteProfileSet StockSites() => SiteProfileSet.LoadFrom(StockSitesPath, overridesPath: null);

    /// <summary>Stock novels with stock site profiles applied (what the app runs when there are no local files).</summary>
    public static List<Novel> StockNovels() => NovelCatalog.LoadFrom(StockNovelsPath, localPath: null, StockSites());

    /// <summary>Stock novels exactly as written (no site profiles applied).</summary>
    public static List<Novel> StockNovelsRaw() => NovelCatalog.LoadRaw(StockNovelsPath, localPath: null);

    /// <summary>A new, empty app database in `dir` (tables created, nothing imported).</summary>
    public static AppDatabase NewDatabase(string dir)
    {
        var db = new AppDatabase(Path.Combine(dir, AppDatabase.FileName));
        db.EnsureCreated();
        return db;
    }
}

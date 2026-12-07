using SeleniumUndetectedChromeDriver;
using WebScrape;

// Commands and options: see CommandLine.Usage (WebScrape.Core/CommandLine.cs).

var command = CommandLine.Parse(args);
if (command is UsageError usage)
{
    Console.WriteLine(usage.Message);
    Console.WriteLine();
    Console.WriteLine(CommandLine.Usage);
    return 1;
}

// All scraper/EPUB/upload progress goes through this; the program's own messages (usage, errors) stay plain console.
var log = new ConsoleScrapeLog();

// Novels: config/novels.json (stock, in the repo) plus novels/novels.json (local, optional), with site profiles applied.
var sites = SiteProfileSet.Load();
var novels = NovelCatalog.LoadFrom(NovelCatalog.StockPath, NovelCatalog.LocalPath, sites, log);

Novel? FindNovel(string identifier)
{
    var novel = novels.FirstOrDefault(n => n.NovelIdentifier.Length > 0 && n.NovelIdentifier == identifier);
    if (novel == null)
    {
        Console.WriteLine($"No novel with NovelIdentifier '{identifier}' in {NovelCatalog.FileName}. Run `list` to see them.");
    }
    return novel;
}

switch (command)
{
    case ListCommand:
    {
        Console.Write(NovelStatus.Table(NovelStatus.For(novels, sites)));
        return 0;
    }

    case BuildCommand build:
    {
        if (FindNovel(build.Novel) is not Novel novel) { return 1; }
        var store = new NovelStore(novel.NovelIdentifier);
        var state = store.LoadState();
        if (state == null || state.Chapters.Count == 0) { Console.WriteLine($"No saved chapters for {novel.NovelIdentifier}."); return 1; }
        EpubBuilder.BuildAllBuckets(novel, store, state, log);
        return 0;
    }

    case UploadCommand upload:
    {
        if (FindNovel(upload.Novel) is not Novel novel) { return 1; }
        var store = new NovelStore(novel.NovelIdentifier);
        var state = store.LoadState();
        if (state == null || state.PendingUploads.Count == 0) { Console.WriteLine($"Nothing queued for upload for {novel.NovelIdentifier}."); return 0; }
        CalibreUploader.UploadPending(store, state, log.For(novel.NovelIdentifier), upload.DryRun);
        return upload.DryRun || state.PendingUploads.Count == 0 ? 0 : 1;
    }

    case UploadFileCommand uploadFile:
    {
        var options = new UploadOptions(uploadFile.DryRun, uploadFile.Author, uploadFile.AllowDuplicate);
        return CalibreUploader.Upload(uploadFile.Path, options, log.For("Calibre")) ? 0 : 1;
    }

    case ImportCommand import:
    {
        if (FindNovel(import.Novel) is not Novel novel) { return 1; }
        var store = new NovelStore(novel.NovelIdentifier);
        if (store.LoadState() != null) { Console.WriteLine($"{store.StatePath} already exists; not importing over existing progress."); return 1; }
        var state = new NovelState { NovelIdentifier = novel.NovelIdentifier };
        var count = store.ImportLegacyFolder(state, import.Folder, import.UrlPattern, log);
        store.SaveState(state);
        Console.WriteLine($"Imported {count} chapter(s) into {store.NovelDirectory}; last chapter {state.LastChapterNumber} ({state.LastChapterUrl}).");
        EpubBuilder.BuildAllBuckets(novel, store, state, log);
        return 0;
    }

    case RunCommand run:
    {
        if (FindNovel(run.Novel) is not Novel novel) { return 1; }
        run.ApplyTo(novel);
        if (!novel.IsEnabled) { log.Info(novel.NovelIdentifier, "Not enabled in the novel list; running it because it was asked for by name."); }
        await Scrape(new[] { novel });
        return 0;
    }

    default: // ScrapeEnabledCommand
    {
        await Scrape(novels.Where(n => n.IsEnabled).ToList());
        return 0;
    }
}

// Catch up the given novels in parallel.
async Task Scrape(IReadOnlyList<Novel> toRun)
{
    if (toRun.Count == 0)
    {
        Console.WriteLine("No novels to run (none enabled). Use `run <Novel>` to run one anyway, or `list` to see them.");
        return;
    }

    // Download (or reuse) the ChromeDriver matching the installed Chrome version.
    // Done once up front so the scraper threads don't race to download it.
    var driverExecutablePath = await new ChromeDriverInstaller().Auto();

    var threads = toRun.Select(novel => new Thread(() =>
    {
        // Each novel gets its own ChromeDriver copy (the undetected driver patches the file it's given, and two novels
        // patching/running the same file fails). An error in one novel is logged and doesn't take the others down.
        try
        {
            novel.ScrapeWebNovel(ChromeDriverCopies.ForNovel(driverExecutablePath, novel.NovelIdentifier), log);
        }
        catch (Exception ex)
        {
            log.Stop(novel.NovelIdentifier, $"unexpected error: {ex}");
        }
    })).ToList();

    foreach (var thread in threads) { thread.Start(); }
    foreach (var thread in threads) { thread.Join(); }
}

using SeleniumUndetectedChromeDriver;
using WebScrape;

// Usage:
//   WebScrape                                              scrape new chapters for every enabled novel
//   WebScrape build  <NovelIdentifier>                     rebuild all bucket EPUBs from saved chapters (no web requests)
//   WebScrape upload <NovelIdentifier>                     retry volumes still queued for Calibre upload (no scraping)
//   WebScrape import <NovelIdentifier> <folder> <urlPattern>
//       one-time import of an old timestamped output folder; {n} in urlPattern = chapter number,
//       e.g. "https://fenrirealm.com/series/the-genius-warrior-who-remembers-everything/{n}"

// All scraper/EPUB/upload progress goes through this; the program's own messages (usage, errors) stay plain console.
var log = new ConsoleScrapeLog();

// Novels: config/novels.json (stock, in the repo) plus novels/novels.json (local, optional), with site profiles applied.
var novels = NovelCatalog.Load(log);

Novel FindNovel(string identifier) =>
    novels.FirstOrDefault(n => n.NovelIdentifier == identifier)
    ?? throw new ArgumentException($"No novel with NovelIdentifier '{identifier}' in {NovelCatalog.FileName}.");

if (args.Length >= 2 && args[0] == "build")
{
    var novel = FindNovel(args[1]);
    var store = new NovelStore(novel.NovelIdentifier);
    var state = store.LoadState();
    if (state == null || state.Chapters.Count == 0) { Console.WriteLine($"No saved chapters for {novel.NovelIdentifier}."); return 1; }
    EpubBuilder.BuildAllBuckets(novel, store, state, log);
    return 0;
}

if (args.Length >= 2 && args[0] == "upload")
{
    var novel = FindNovel(args[1]);
    var store = new NovelStore(novel.NovelIdentifier);
    var state = store.LoadState();
    if (state == null || state.PendingUploads.Count == 0) { Console.WriteLine($"Nothing queued for upload for {novel.NovelIdentifier}."); return 0; }
    CalibreUploader.UploadPending(store, state, log.For(novel.NovelIdentifier));
    return state.PendingUploads.Count == 0 ? 0 : 1;
}

if (args.Length >= 4 && args[0] == "import")
{
    var novel = FindNovel(args[1]);
    var store = new NovelStore(novel.NovelIdentifier);
    if (store.LoadState() != null) { Console.WriteLine($"{store.StatePath} already exists; not importing over existing progress."); return 1; }
    var state = new NovelState { NovelIdentifier = novel.NovelIdentifier };
    var count = store.ImportLegacyFolder(state, args[2], args[3], log);
    store.SaveState(state);
    Console.WriteLine($"Imported {count} chapter(s) into {store.NovelDirectory}; last chapter {state.LastChapterNumber} ({state.LastChapterUrl}).");
    EpubBuilder.BuildAllBuckets(novel, store, state, log);
    return 0;
}

if (args.Length > 0)
{
    Console.WriteLine("Unknown command. Run with no arguments to scrape, or: build <NovelIdentifier> | upload <NovelIdentifier> | import <NovelIdentifier> <folder> <urlPattern>");
    return 1;
}

// Download (or reuse) the ChromeDriver matching the installed Chrome version.
// Done once up front so the scraper threads don't race to download it.
var driverExecutablePath = await new ChromeDriverInstaller().Auto();

List<Thread> threads = new List<Thread>();

foreach (var novel in novels)
{
    if (!novel.IsEnabled)
    { continue; }

    threads.Add(new Thread(obj =>
    {
        // Novels run in parallel, so each gets its own ChromeDriver copy (the undetected driver patches the file it's
        // given, and two novels patching/running the same file fails). An error in one novel is logged and doesn't
        // take the others down.
        try
        {
            novel.ScrapeWebNovel(ChromeDriverCopies.ForNovel(driverExecutablePath, novel.NovelIdentifier), log);
        }
        catch (Exception ex)
        {
            log.Stop(novel.NovelIdentifier, $"unexpected error: {ex}");
        }
    }));
}

foreach (Thread thread in threads)
{
    thread.Start();
}

foreach (Thread thread in threads)
{
    thread.Join();
}

return 0;

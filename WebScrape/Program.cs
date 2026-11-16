using SeleniumUndetectedChromeDriver;
using WebScrape;

NovelSiteCollection novelSiteCollection = new NovelSiteCollection();

// Download (or reuse) the ChromeDriver matching the installed Chrome version.
// Done once up front so the scraper threads don't race to download it.
var driverExecutablePath = await new ChromeDriverInstaller().Auto();

List<Thread> threads = new List<Thread>();

foreach (var novel in novelSiteCollection.NovelSites)
{
    if (!novel.IsEnabled)
    { continue; }

    threads.Add(new Thread(obj => novel.ScrapeWebNovel(driverExecutablePath)));
}

foreach (Thread thread in threads)
{
    thread.Start();
}

foreach (Thread thread in threads)
{
    thread.Join();
}

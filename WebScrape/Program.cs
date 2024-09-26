using WebScrape;

NovelSiteCollection novelSiteCollection = new NovelSiteCollection();

List<Thread> threads = new List<Thread>();

foreach (var novel in novelSiteCollection.NovelSites)
{
    if (!novel.IsEnabled)
    { continue; }

    threads.Add(new Thread(obj => novel.ScrapeWebNovel()));
}

foreach (Thread thread in threads)
{
    thread.Start();
}

foreach (Thread thread in threads)
{
    thread.Join();
}

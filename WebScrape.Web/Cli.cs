namespace WebScrape
{
    /// <summary>The command-line app: run / list / build / upload / upload-file / import (everything except the web UI).</summary>
    public static class Cli
    {
        public static async Task<int> RunAsync(Command command)
        {
            // All scraper/EPUB/upload progress goes through this; the program's own messages (errors) stay plain console.
            var log = new ConsoleScrapeLog();

            // The database in the data folder (ADR 0010): novels, your sites and overrides, settings, the Calibre connection,
            // last results. The first start imports the old JSON files.
            var db = AppStorage.Open(SecretProtector.ForApp(), log);
            var sites = SiteProfileSet.Load(db);
            var novels = NovelCatalog.Load(db, sites, log);

            // Runs, rebuilds and uploads go through the run service (ADR 0009): one job per novel, a result in the
            // database and a log in novels/<id>/logs/ for each.
            var history = new RunHistory(NovelStore.RootDirectory, db);
            var service = new RunService(new NovelJobRunner(), history, echo: log, uploadsEnabled: () => AppSettings.Load(db).CalibreEnabled);

            // Ctrl+C: the first press asks running jobs to stop after the chapter in progress; a second press quits.
            var stopping = false;
            Console.CancelKeyPress += (_, e) =>
            {
                if (stopping || service.ActiveJobs.Count == 0) { return; }
                stopping = true;
                e.Cancel = true;
                Console.WriteLine("Stopping after the chapter in progress (Ctrl+C again to quit now)...");
                service.StopAll();
            };

            Novel? FindNovel(string identifier)
            {
                var novel = novels.FirstOrDefault(n => n.NovelIdentifier.Length > 0 && n.NovelIdentifier == identifier);
                if (novel == null)
                {
                    Console.WriteLine($"No novel with NovelIdentifier '{identifier}' in the novel list. Run `list` to see them.");
                }
                return novel;
            }

            // Start one job per novel (in parallel) and wait for all of them. A novel that can't start counts as Failed.
            async Task<IReadOnlyList<RunResult>> RunJobs(IReadOnlyList<Novel> toRun, JobKind kind, RunOptions options)
            {
                var jobs = new List<Task<RunResult>>();
                foreach (var novel in toRun)
                {
                    var job = service.TryStart(novel, kind, options, out var refusal);
                    if (job != null) { jobs.Add(job.Completion); continue; }
                    log.Stop(novel.NovelIdentifier, refusal ?? "couldn't start");
                    jobs.Add(Task.FromResult(new RunResult { Novel = novel.NovelIdentifier, Kind = kind, Outcome = RunOutcome.Failed, Reason = refusal ?? "" }));
                }
                return await Task.WhenAll(jobs);
            }

            switch (command)
            {
                case ListCommand:
                {
                    Console.Write(NovelStatus.Table(NovelStatus.For(novels, sites, history)));
                    return 0;
                }

                case BuildCommand build:
                {
                    if (FindNovel(build.Novel) is not Novel novel) { return 1; }
                    var results = await RunJobs(new[] { novel }, JobKind.Build, RunOptions.None);
                    return results.All(r => r.Outcome == RunOutcome.Done) ? 0 : 1;
                }

                case UploadCommand upload:
                {
                    if (FindNovel(upload.Novel) is not Novel novel) { return 1; }
                    var results = await RunJobs(new[] { novel }, JobKind.Upload, new RunOptions(DryRun: upload.DryRun));
                    return results.All(r => r.Outcome == RunOutcome.Done) ? 0 : 1;
                }

                case UploadFileCommand uploadFile:
                {
                    if (!service.UploadsEnabled) { Console.WriteLine(RunService.UploadsOffMessage); return 1; }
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
                    if (!novel.IsEnabled) { log.Info(novel.NovelIdentifier, "Not enabled in the novel list; running it because it was asked for by name."); }
                    var results = await RunJobs(new[] { novel }, JobKind.Run, run.Options);
                    return results.Any(r => r.Outcome == RunOutcome.Failed) ? 1 : 0;
                }

                case ScrapeEnabledCommand:
                {
                    var enabled = novels.Where(n => n.IsEnabled).ToList();
                    if (enabled.Count == 0)
                    {
                        Console.WriteLine("No novels to run (none enabled). Use `run <Novel>` to run one anyway, or `list` to see them.");
                        return 0;
                    }
                    var results = await RunJobs(enabled, JobKind.Run, RunOptions.None);
                    return results.Any(r => r.Outcome == RunOutcome.Failed) ? 1 : 0;
                }

                default:
                    Console.WriteLine($"Not a command-line command: {command}.");
                    return 1;
            }
        }
    }
}

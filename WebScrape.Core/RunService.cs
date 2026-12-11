using SeleniumUndetectedChromeDriver;

namespace WebScrape
{
    /// <summary>Does the actual work of a job. NovelJobRunner is the real one; tests use a fake (no Chrome).</summary>
    public interface INovelJobRunner
    {
        /// <summary>
        /// Run one job for `novel` (already a copy with the job's options applied). Should return Cancelled when
        /// `cancel` fires; exceptions are turned into a Failed result by the service.
        /// </summary>
        RunResult Run(Novel novel, JobKind kind, RunOptions options, IScrapeLog log, CancellationToken cancel);
    }

    /// <summary>
    /// Runs jobs for the CLI, the UI and the schedule (ADR 0009): one job per novel at a time, different novels in
    /// parallel, Stop between chapters, a result and a log file for every job.
    /// </summary>
    public sealed class RunService
    {
        private readonly INovelJobRunner _runner;
        private readonly IRunHistory _history;
        private readonly IScrapeLog? _echo;
        private readonly Func<DateTimeOffset> _clock;
        private readonly Func<bool> _uploadsEnabled;
        private readonly object _lock = new();
        private readonly Dictionary<string, RunJob> _active = new(StringComparer.OrdinalIgnoreCase);

        /// <param name="echo">Also gets every log line (the CLI passes the console).</param>
        /// <param name="uploadsEnabled">
        /// The Settings page's Calibre switch, read when each job starts (null = on). When it's off, upload jobs are
        /// refused and runs don't upload or queue volumes, whatever the novel's UploadToCalibre says.
        /// </param>
        public RunService(INovelJobRunner runner, IRunHistory history, IScrapeLog? echo = null, Func<DateTimeOffset>? clock = null, Func<bool>? uploadsEnabled = null)
        {
            _runner = runner;
            _history = history;
            _echo = echo;
            _clock = clock ?? (() => DateTimeOffset.Now);
            _uploadsEnabled = uploadsEnabled ?? (() => true);
        }

        /// <summary>The Calibre switch right now.</summary>
        public bool UploadsEnabled => _uploadsEnabled();

        public const string UploadsOffMessage = "Calibre uploads are turned off (Settings page).";

        /// <summary>Raised on the job's thread after its result is saved and it has left the active list.</summary>
        public event Action<RunJob, RunResult>? JobFinished;

        public IRunHistory History => _history;

        public IReadOnlyList<RunJob> ActiveJobs
        {
            get { lock (_lock) { return _active.Values.ToList(); } }
        }

        public RunJob? ActiveJob(string novel)
        {
            lock (_lock) { return _active.GetValueOrDefault(novel); }
        }

        /// <summary>
        /// Start a job, or return null with the reason when the novel already has one going. The job works on a copy of
        /// the novel with `options` applied; `novel` itself isn't changed.
        /// </summary>
        public RunJob? TryStart(Novel novel, JobKind kind, RunOptions? options, out string? refusal)
        {
            options ??= RunOptions.None;
            var id = novel.NovelIdentifier;
            if (id.Length == 0) { refusal = "The novel has no NovelIdentifier."; return null; }
            // A novel on an unknown site has no XPaths to scrape with; building and uploading saved volumes still work.
            if (kind == JobKind.Run && novel.Unavailable != null) { refusal = $"{id} can't run: {novel.Unavailable}"; return null; }

            // The Calibre switch: off means no upload of any kind (checks included, they log in to the server).
            var uploadsOff = !UploadsEnabled;
            if (uploadsOff && kind == JobKind.Upload) { refusal = UploadsOffMessage; return null; }
            var skipUpload = uploadsOff && kind == JobKind.Run && novel.UploadToCalibre && !options.NoUpload;
            if (skipUpload) { options = options with { NoUpload = true }; }

            RunJob job;
            lock (_lock)
            {
                if (_active.TryGetValue(id, out var running))
                {
                    refusal = $"{id} already has a {running.Kind.ToString().ToLowerInvariant()} job running (started {running.Started.LocalDateTime:HH:mm:ss}).";
                    return null;
                }
                var started = _clock();
                var logName = _history.StartLog(id, kind, started);
                job = new RunJob(id, kind, options, started, logName, new JobLog(_history, id, logName, _echo));
                _active[id] = job;
            }
            if (skipUpload) { job.Log.Info(id, "Calibre uploads are turned off in Settings, so this run won't upload or queue volumes."); }

            var copy = options.ApplyTo(novel);
            // Long-running: a scrape blocks its thread on Chrome for minutes or hours.
            Task.Factory.StartNew(() => Execute(job, copy), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            refusal = null;
            return job;
        }

        /// <summary>Ask the novel's job to stop (after the chapter in progress). False if nothing is running for it.</summary>
        public bool Stop(string novel)
        {
            var job = ActiveJob(novel);
            job?.RequestStop();
            return job != null;
        }

        public void StopAll()
        {
            foreach (var job in ActiveJobs) { job.RequestStop(); }
        }

        private void Execute(RunJob job, Novel novel)
        {
            RunResult result;
            try
            {
                result = _runner.Run(novel, job.Kind, job.Options, job.Log, job.CancellationToken);
            }
            catch (Exception ex)
            {
                job.Log.Stop(job.Novel, $"unexpected error: {ex}");
                result = new RunResult { Kind = job.Kind, Outcome = RunOutcome.Failed, Reason = ex.Message };
            }
            result = result with { Novel = job.Novel, Kind = job.Kind, Started = job.Started, Finished = _clock(), Scheduled = job.Options.Scheduled };

            try { _history.SaveResult(result); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                job.Log.Warn(job.Novel, $"couldn't save the run result: {ex.Message}");
            }
            job.Log.Info(job.Novel, $"Result: {result.Summary}");

            lock (_lock) { _active.Remove(job.Novel); }
            try { JobFinished?.Invoke(job, result); }
            finally { job.Complete(result); }
        }
    }

    /// <summary>A job that's running (or just finished): its live log, Stop, and its result when done.</summary>
    public sealed class RunJob
    {
        private readonly CancellationTokenSource _stop = new();
        private readonly TaskCompletionSource<RunResult> _done = new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal RunJob(string novel, JobKind kind, RunOptions options, DateTimeOffset started, string logName, JobLog log)
        {
            Novel = novel;
            Kind = kind;
            Options = options;
            Started = started;
            LogName = logName;
            Log = log;
        }

        public string Novel { get; }
        public JobKind Kind { get; }
        public RunOptions Options { get; }
        public DateTimeOffset Started { get; }
        /// <summary>The log file's name in the history (IRunHistory.ReadLog).</summary>
        public string LogName { get; }
        internal JobLog Log { get; }
        internal CancellationToken CancellationToken => _stop.Token;

        /// <summary>Every line logged so far.</summary>
        public IReadOnlyList<LogLine> Lines => Log.Lines;
        public bool StopRequested => _stop.IsCancellationRequested;
        /// <summary>Completes after the result is saved and the job has left the active list.</summary>
        public Task<RunResult> Completion => _done.Task;

        internal void RequestStop() => _stop.Cancel();
        internal void Complete(RunResult result) => _done.TrySetResult(result);
    }

    /// <summary>A job's log: kept in memory (live view), appended to its log file, and echoed (console).</summary>
    internal sealed class JobLog : IScrapeLog
    {
        private readonly IRunHistory _history;
        private readonly string _novel;
        private readonly string _logName;
        private readonly IScrapeLog? _echo;
        private readonly List<LogLine> _lines = new();
        private bool _fileFailed;

        public JobLog(IRunHistory history, string novel, string logName, IScrapeLog? echo)
        {
            _history = history;
            _novel = novel;
            _logName = logName;
            _echo = echo;
        }

        public IReadOnlyList<LogLine> Lines
        {
            get { lock (_lines) { return _lines.ToList(); } }
        }

        public void Write(LogLine line)
        {
            lock (_lines)
            {
                _lines.Add(line);
                if (!_fileFailed)
                {
                    // A full disk or locked file shouldn't stop a scrape; the in-memory log still has everything.
                    try { _history.AppendLog(_novel, _logName, line); }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _fileFailed = true; }
                }
            }
            _echo?.Write(line);
        }
    }

    /// <summary>The real jobs: scrape with Chrome, rebuild EPUBs, upload pending volumes.</summary>
    public sealed class NovelJobRunner : INovelJobRunner
    {
        private readonly object _driverLock = new();
        private string? _driverPath;

        public RunResult Run(Novel novel, JobKind kind, RunOptions options, IScrapeLog log, CancellationToken cancel) => kind switch
        {
            JobKind.Run => novel.ScrapeWebNovel(ChromeDriverCopies.ForNovel(DriverPath(), novel.NovelIdentifier), log, cancel),
            JobKind.Build => Build(novel, log),
            JobKind.Upload => Upload(novel, options, log),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

        /// <summary>
        /// The ChromeDriver matching installed Chrome, downloaded the first time a run (or a site test) needs it, not at
        /// startup. If it fails, the next one tries again. Callers use a copy of it (ChromeDriverCopies), never this file.
        /// </summary>
        public string DriverPath()
        {
            lock (_driverLock)
            {
                return _driverPath ??= new ChromeDriverInstaller().Auto().GetAwaiter().GetResult();
            }
        }

        private static RunResult Build(Novel novel, IScrapeLog log)
        {
            var store = new NovelStore(novel.NovelIdentifier);
            var state = store.LoadState();
            if (state == null || state.Chapters.Count == 0)
            {
                return new RunResult { Outcome = RunOutcome.Stopped, Reason = "no saved chapters to build from" };
            }
            var built = EpubBuilder.BuildAllBuckets(novel, store, state, log);
            return new RunResult { Outcome = RunOutcome.Done, VolumesBuilt = built.Count, PendingUploads = state.PendingUploads.Count };
        }

        private static RunResult Upload(Novel novel, RunOptions options, IScrapeLog log)
        {
            var store = new NovelStore(novel.NovelIdentifier);
            if (options.Volumes is { Count: > 0 } volumes)
            {
                // Chosen by hand (the UI's per-volume buttons): upload those, whether queued or not.
                var uploadLog = log.For(novel.NovelIdentifier);
                return Volumes.Upload(store, volumes, options.DryRun,
                    path => CalibreUploader.Upload(path, new UploadOptions(DryRun: options.DryRun), uploadLog), uploadLog);
            }
            var state = store.LoadState();
            if (state == null || state.PendingUploads.Count == 0)
            {
                return new RunResult { Outcome = RunOutcome.Done, Reason = "Nothing queued for upload" };
            }
            CalibreUploader.UploadPending(store, state, log.For(novel.NovelIdentifier), options.DryRun);
            var left = state.PendingUploads.Count;
            if (options.DryRun) { return new RunResult { Outcome = RunOutcome.Done, Reason = $"Dry run: {left} volume(s) queued", PendingUploads = left }; }
            return left == 0
                ? new RunResult { Outcome = RunOutcome.Done, Reason = "All queued volumes uploaded" }
                : new RunResult { Outcome = RunOutcome.Stopped, Reason = $"{left} upload(s) failed; still queued", PendingUploads = left };
        }
    }
}

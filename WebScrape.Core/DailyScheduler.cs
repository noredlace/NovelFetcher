namespace WebScrape
{
    /// <summary>
    /// The daily schedule (phase 5): at the time set on the Settings page, catch up every enabled novel, at most
    /// MaxConcurrentRuns Chromes at a time (the rest wait in line). Runs go through the RunService like a Run button, so
    /// uploads follow each novel's setting and the Calibre switch, and results show on the Novels page (marked scheduled).
    ///
    /// The web host calls Tick() every few seconds. A run is due only when the clock passes the daily time between two
    /// ticks while the app is running: starting the app after the time (a restart, an update) doesn't run it, and missed
    /// days aren't made up (the Run button is there for that). Settings are read on every tick, so changes apply at once.
    /// </summary>
    public sealed class DailyScheduler
    {
        /// <summary>Scheduled runs never start a Chrome while this many runs (scheduled or manual) are going.</summary>
        public const int MaxConcurrentRuns = 2;

        private readonly RunService _runs;
        private readonly Func<AppSettings> _settings;
        private readonly Func<IReadOnlyList<Novel>> _novels;
        private readonly IScrapeLog _log;
        private readonly Func<DateTime> _now;
        private readonly int _maxConcurrent;
        private readonly object _lock = new();
        private readonly List<string> _waiting = new();
        private DateTime _lastTick;

        /// <param name="settings">The schedule settings, read on every tick.</param>
        /// <param name="novels">The novel list (site profiles applied), read when a run is due and when one starts.</param>
        /// <param name="now">Local time (TZ in Docker).</param>
        public DailyScheduler(RunService runs, Func<AppSettings> settings, Func<IReadOnlyList<Novel>> novels, IScrapeLog log,
            Func<DateTime>? now = null, int maxConcurrent = MaxConcurrentRuns)
        {
            _runs = runs;
            _settings = settings;
            _novels = novels;
            _log = log;
            _now = now ?? (() => DateTime.Now);
            _maxConcurrent = maxConcurrent;
            _lastTick = _now(); // a time that already passed before the app started isn't due
        }

        /// <summary>Novels waiting for a free slot, in the order they'll start.</summary>
        public IReadOnlyList<string> Waiting
        {
            get { lock (_lock) { return _waiting.ToList(); } }
        }

        /// <summary>When the next daily run starts, or null when the schedule is off.</summary>
        public DateTime? NextRun => _settings().NextRun(_now());

        /// <summary>When the last daily run started (since the app started), or null.</summary>
        public DateTime? LastRun { get; private set; }

        /// <summary>Check whether the daily run is due, and start waiting novels while there's room. Safe to call often.</summary>
        public void Tick()
        {
            var now = _now();
            lock (_lock)
            {
                var settings = _settings();
                if (settings.ScheduleEnabled && settings.RunTime is TimeOnly time && now > _lastTick)
                {
                    // The daily time on the tick's day and the day before (a tick spanning midnight).
                    var today = now.Date + time.ToTimeSpan();
                    if (Crossed(today.AddDays(-1), now) || Crossed(today, now)) { StartDailyRun(now); }
                }
                if (now > _lastTick) { _lastTick = now; }
                StartWaiting();
            }
        }

        private bool Crossed(DateTime runTime, DateTime now) => _lastTick < runTime && runTime <= now;

        private void StartDailyRun(DateTime now)
        {
            LastRun = now;
            var enabled = _novels().Where(n => n.IsEnabled && n.NovelIdentifier.Length > 0).Select(n => n.NovelIdentifier).ToList();
            if (enabled.Count == 0)
            {
                _log.Info("", "Daily run: no novels are enabled, nothing to do.");
                return;
            }
            var added = enabled.Where(id => !_waiting.Contains(id, StringComparer.OrdinalIgnoreCase)).ToList();
            _waiting.AddRange(added);
            _log.Info("", $"Daily run: {enabled.Count} enabled novel(s), at most {_maxConcurrent} at a time: {string.Join(", ", enabled)}.");
        }

        /// <summary>Start waiting novels while fewer than the limit of runs are going (manual ones count too).</summary>
        private void StartWaiting()
        {
            while (_waiting.Count > 0 && _runs.ActiveJobs.Count(j => j.Kind == JobKind.Run) < _maxConcurrent)
            {
                var id = _waiting[0];
                _waiting.RemoveAt(0);
                // Looked up again now: a novel edited or disabled while it waited is taken as it is now.
                var novel = _novels().FirstOrDefault(n => n.NovelIdentifier.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (novel == null || !novel.IsEnabled)
                {
                    _log.Info(id, "Daily run: skipped, no longer enabled.");
                    continue;
                }
                if (_runs.TryStart(novel, JobKind.Run, new RunOptions(Scheduled: true), out var refusal) == null)
                {
                    _log.Info(id, $"Daily run: skipped, {refusal}");
                }
            }
        }
    }
}

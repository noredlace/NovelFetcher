namespace WebScrape
{
    /// <summary>
    /// Drives the DailyScheduler while the web UI runs: a tick every 15 seconds (is the daily run due? start waiting
    /// novels), plus one right after any job finishes, so the next waiting novel starts without waiting for the timer.
    /// </summary>
    public sealed class ScheduleTicker : BackgroundService
    {
        private static readonly TimeSpan Interval = TimeSpan.FromSeconds(15);

        private readonly DailyScheduler _scheduler;
        private readonly RunService _runs;

        public ScheduleTicker(DailyScheduler scheduler, RunService runs)
        {
            _scheduler = scheduler;
            _runs = runs;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _runs.JobFinished += OnJobFinished;
            try
            {
                using var timer = new PeriodicTimer(Interval);
                do { SafeTick(); }
                while (await timer.WaitForNextTickAsync(stoppingToken));
            }
            catch (OperationCanceledException) { /* shutting down */ }
            finally
            {
                _runs.JobFinished -= OnJobFinished;
            }
        }

        private void OnJobFinished(RunJob job, RunResult result) => SafeTick();

        /// <summary>A failing tick (e.g. a typo in the config) is logged and retried on the next one, never stops the app.</summary>
        private void SafeTick()
        {
            try { _scheduler.Tick(); }
            catch (Exception ex) { Console.WriteLine($"Schedule: {ex.Message}"); }
        }
    }
}

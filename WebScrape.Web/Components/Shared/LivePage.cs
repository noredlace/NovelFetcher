using Microsoft.AspNetCore.Components;

namespace WebScrape.Components.Shared
{
    /// <summary>
    /// Base for pages that show runs: reloads once a second while any job is running (live logs, status) and every
    /// 10 seconds otherwise (picks up config/progress changes made outside the UI), plus right after a job finishes.
    /// </summary>
    public abstract class LivePage : ComponentBase, IDisposable
    {
        [Inject] protected RunService Runs { get; set; } = default!;
        [Inject] protected NovelLibrary Library { get; set; } = default!;

        private Timer? _timer;
        private int _ticks;
        private bool _disposed;

        /// <summary>Re-read whatever the page shows (called before each render the timer triggers).</summary>
        protected abstract void Reload();

        protected override void OnInitialized() => Reload();

        protected override void OnAfterRender(bool firstRender)
        {
            // Only in the interactive session (not while prerendering).
            if (!firstRender) { return; }
            Runs.JobFinished += OnJobFinished;
            _timer = new Timer(_ => Tick(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        }

        private void Tick()
        {
            _ticks++;
            if (Runs.ActiveJobs.Count > 0 || _ticks % 10 == 0) { Refresh(); }
        }

        private void OnJobFinished(RunJob job, RunResult result) => Refresh();

        /// <summary>Reload and re-render on the page's own thread.</summary>
        protected void Refresh()
        {
            if (_disposed) { return; }
            _ = InvokeAsync(() =>
            {
                if (_disposed) { return; }
                Reload();
                StateHasChanged();
            });
        }

        public void Dispose()
        {
            _disposed = true;
            _timer?.Dispose();
            Runs.JobFinished -= OnJobFinished;
        }
    }
}

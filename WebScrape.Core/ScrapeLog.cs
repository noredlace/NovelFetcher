namespace WebScrape
{
    public enum LogLevel
    {
        Info,
        /// <summary>Something looks off but the run carries on (e.g. a chapter isn't valid XML, a chapter number was guessed).</summary>
        Warning,
        /// <summary>The run for this novel stopped here (locked chapter, missing page, numbering went backwards...).</summary>
        Stopped,
    }

    /// <summary>One line of a run log: which novel, how serious, what happened.</summary>
    public record LogLine(DateTimeOffset Time, string Novel, LogLevel Level, string Message)
    {
        /// <summary>The console format the scraper has always printed: "[Novel] WARNING: message".</summary>
        public override string ToString()
        {
            var prefix = Level switch
            {
                LogLevel.Warning => "WARNING: ",
                LogLevel.Stopped => "STOPPED: ",
                _ => "",
            };
            return Novel.Length > 0 ? $"[{Novel}] {prefix}{Message}" : prefix + Message;
        }
    }

    /// <summary>
    /// Where the scraper reports progress. The console app prints it; the web UI (phase 3) will show the same lines live
    /// and keep them per run. Kept as our own small interface so Core needs no logging package.
    /// </summary>
    public interface IScrapeLog
    {
        void Write(LogLine line);
    }

    public static class ScrapeLogExtensions
    {
        public static void Info(this IScrapeLog log, string novel, string message) => log.Write(new LogLine(DateTimeOffset.Now, novel, LogLevel.Info, message));
        public static void Warn(this IScrapeLog log, string novel, string message) => log.Write(new LogLine(DateTimeOffset.Now, novel, LogLevel.Warning, message));
        public static void Stop(this IScrapeLog log, string novel, string message) => log.Write(new LogLine(DateTimeOffset.Now, novel, LogLevel.Stopped, message));

        /// <summary>For code that takes a plain Action&lt;string&gt; (e.g. CalibreUploader): info lines for one novel.</summary>
        public static Action<string> For(this IScrapeLog log, string novel) => message => log.Info(novel, message);
    }

    /// <summary>Prints each line in the familiar "[Novel] message" format. Safe to share between novels running in parallel.</summary>
    public sealed class ConsoleScrapeLog : IScrapeLog
    {
        private readonly object _lock = new();

        public void Write(LogLine line)
        {
            lock (_lock) { Console.WriteLine(line.ToString()); }
        }
    }

    /// <summary>Keeps every line in memory (tests now; a run's log in the UI later). Thread-safe.</summary>
    public sealed class CollectingScrapeLog : IScrapeLog
    {
        private readonly List<LogLine> _lines = new();

        public void Write(LogLine line)
        {
            lock (_lines) { _lines.Add(line); }
        }

        public IReadOnlyList<LogLine> Lines
        {
            get { lock (_lines) { return _lines.ToList(); } }
        }
    }
}

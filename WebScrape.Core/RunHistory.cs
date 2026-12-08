using Newtonsoft.Json;

namespace WebScrape
{
    /// <summary>Where job results and logs are kept (ADR 0009; results in the database since ADR 0010).</summary>
    public interface IRunHistory
    {
        /// <summary>Start a new log for a job and return its name. Also prunes old logs.</summary>
        string StartLog(string novel, JobKind kind, DateTimeOffset started);
        void AppendLog(string novel, string logName, LogLine line);
        void SaveResult(RunResult result);
        /// <summary>The novel's last job result, or null if it never ran (since results were kept).</summary>
        RunResult? LastResult(string novel);
        /// <summary>Log names, newest first.</summary>
        IReadOnlyList<string> Logs(string novel);
        string ReadLog(string novel, string logName);
    }

    /// <summary>
    /// Logs in novels/&lt;id&gt;/logs/&lt;yyyyMMdd-HHmmss&gt;-&lt;kind&gt;.log (the newest KeepLogs per novel are
    /// kept), and each novel's last result in the database's run_results table (ADR 0010; before that
    /// novels/&lt;id&gt;/last-run.json, which the one-time import reads). Reading creates no folders.
    /// </summary>
    public sealed class RunHistory : IRunHistory
    {
        public const int KeepLogs = 20;
        public const string LastRunFileName = "last-run.json";
        private readonly string _root;
        private readonly AppDatabase _db;

        public RunHistory(string novelsRoot, AppDatabase db)
        {
            _root = novelsRoot;
            _db = db;
        }

        private string LogDirectory(string novel) => Path.Combine(_root, novel, "logs");

        public string StartLog(string novel, JobKind kind, DateTimeOffset started)
        {
            var dir = LogDirectory(novel);
            Directory.CreateDirectory(dir);
            var stem = $"{started.LocalDateTime:yyyyMMdd-HHmmss}-{kind.ToString().ToLowerInvariant()}";
            var name = stem + ".log";
            for (var i = 2; File.Exists(Path.Combine(dir, name)); i++) { name = $"{stem}-{i}.log"; }
            File.WriteAllText(Path.Combine(dir, name), "");

            foreach (var old in Logs(novel).Skip(KeepLogs))
            {
                try { File.Delete(Path.Combine(dir, old)); } catch (IOException) { }
            }
            return name;
        }

        public void AppendLog(string novel, string logName, LogLine line) =>
            File.AppendAllText(LogPath(novel, logName), $"{line.Time.LocalDateTime:HH:mm:ss} {line}{Environment.NewLine}");

        public void SaveResult(RunResult result) =>
            _db.Put(AppDatabase.RunResults, result.Novel, JsonConvert.SerializeObject(result, Formatting.Indented));

        public RunResult? LastResult(string novel)
        {
            var json = novel.Length == 0 ? null : _db.Get(AppDatabase.RunResults, novel);
            if (json == null) { return null; }
            try { return JsonConvert.DeserializeObject<RunResult>(json); }
            catch (JsonException) { return null; }
        }

        /// <summary>A novel's old last-run.json (one-time import), or null if there's none or it can't be read.</summary>
        public static RunResult? ReadLastRunFile(string novelsRoot, string novel)
        {
            var path = Path.Combine(novelsRoot, novel, LastRunFileName);
            if (!File.Exists(path)) { return null; }
            try { return JsonConvert.DeserializeObject<RunResult>(File.ReadAllText(path)); }
            catch (JsonException) { return null; }
        }

        public IReadOnlyList<string> Logs(string novel)
        {
            var dir = LogDirectory(novel);
            if (!Directory.Exists(dir)) { return Array.Empty<string>(); }
            // Names start with the timestamp, so name order is time order.
            return Directory.GetFiles(dir, "*.log").Select(Path.GetFileName).OfType<string>()
                .OrderByDescending(n => n, StringComparer.Ordinal).ToList();
        }

        public string ReadLog(string novel, string logName)
        {
            var path = LogPath(novel, logName);
            return File.Exists(path) ? File.ReadAllText(path) : "";
        }

        /// <summary>Log names come from the UI later, so only a plain file name in the novel's logs folder is accepted.</summary>
        private string LogPath(string novel, string logName)
        {
            // Same rule on every OS: no '/' or '\' (a backslash is a normal file name character on Linux) and no "..".
            if (logName.Length == 0 || logName.IndexOfAny(new[] { '/', '\\' }) >= 0 || logName.Contains("..")
                || !logName.EndsWith(".log", StringComparison.Ordinal))
            {
                throw new ArgumentException($"Not a log name: '{logName}'.", nameof(logName));
            }
            return Path.Combine(LogDirectory(novel), logName);
        }
    }
}

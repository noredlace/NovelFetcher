using System.Diagnostics;
using System.Text;
using Newtonsoft.Json.Linq;

namespace WebScrape
{
    /// <summary>
    /// Where the Calibre server is and how to log in. Each value comes from the first place it's set: environment
    /// variable (CALIBRE_SERVER_URL, CALIBRE_LIBRARY, CALIBRE_USERNAME, CALIBRE_PASSWORD, CALIBREDB_PATH), then
    /// config/calibre.json (git-ignored; template config/calibre.example.json), then the default.
    /// ToString never shows the password.
    /// </summary>
    public sealed record CalibreSettings(string ServerUrl, string Library, string Username, string Password, string CalibredbPath)
    {
        public const string ConfigFileName = "calibre.json";

        /// <summary>D:\Calibre\calibredb.exe on Windows (this PC); elsewhere (Docker) calibredb from PATH.</summary>
        public static string DefaultCalibredbPath => OperatingSystem.IsWindows() ? @"D:\Calibre\calibredb.exe" : "calibredb";

        public string LibraryUrl => $"{ServerUrl.TrimEnd('/')}/#{Library}";

        /// <summary>Settings for this machine: environment variables, then config/calibre.json next to the repo (if any).</summary>
        public static CalibreSettings Load()
        {
            string? configJson = null;
            try
            {
                var path = Path.Combine(NovelStore.FindRepoRoot(), "config", ConfigFileName);
                if (File.Exists(path)) { configJson = File.ReadAllText(path); }
            }
            catch (InvalidOperationException)
            {
                // No repo around the app (e.g. a container): environment variables only.
            }
            return Resolve(Environment.GetEnvironmentVariable, configJson);
        }

        public static CalibreSettings Resolve(Func<string, string?> environment, string? configJson)
        {
            var config = string.IsNullOrWhiteSpace(configJson) ? null : JObject.Parse(configJson);
            string Get(string envName, string configKey, string fallback)
            {
                var fromEnv = environment(envName);
                if (!string.IsNullOrEmpty(fromEnv)) { return fromEnv; }
                var fromConfig = (string?)config?[configKey];
                return string.IsNullOrEmpty(fromConfig) ? fallback : fromConfig;
            }

            return new CalibreSettings(
                Get("CALIBRE_SERVER_URL", "serverUrl", ""),
                Get("CALIBRE_LIBRARY", "library", "books"),
                Get("CALIBRE_USERNAME", "username", ""),
                Get("CALIBRE_PASSWORD", "password", ""),
                Get("CALIBREDB_PATH", "calibredbPath", DefaultCalibredbPath));
        }

        /// <summary>Why these settings can't be used, or null when they look usable.</summary>
        public string? Problem()
        {
            if (ServerUrl.Length == 0)
            {
                return "No Calibre server set. Copy config/calibre.example.json to config/calibre.json and fill in serverUrl (or set CALIBRE_SERVER_URL).";
            }
            if (Password.Length > 0 && Username.Length == 0)
            {
                return "A Calibre password is set but no username. Fill in 'username' in config/calibre.json (or set CALIBRE_USERNAME).";
            }
            // A bare name ("calibredb") is looked up on PATH when it runs; a path has to exist.
            if (CalibredbPath.IndexOfAny(new[] { '/', '\\' }) >= 0 && !File.Exists(CalibredbPath))
            {
                return $"calibredb not found at '{CalibredbPath}'. Set calibredbPath in config/calibre.json (or CALIBREDB_PATH).";
            }
            return null;
        }

        /// <summary>"scraper (password set)", "scraper (password NOT set)" or "none". Never the password itself.</summary>
        public string LoginDescription => Username.Length == 0
            ? "none"
            : $"{Username} (password {(Password.Length > 0 ? "set" : "NOT set")})";

        private bool PrintMembers(StringBuilder builder)
        {
            builder.Append($"ServerUrl = {ServerUrl}, Library = {Library}, Login = {LoginDescription}, CalibredbPath = {CalibredbPath}");
            return true;
        }
    }

    public sealed record CalibredbResult(int ExitCode, string Output, string Error);

    /// <summary>Runs one calibredb command against the server. Faked in tests.</summary>
    public interface ICalibredb
    {
        CalibredbResult Run(IReadOnlyList<string> arguments);
    }

    /// <summary>
    /// The only calibredb commands the app may run: reading the library's titles, and add-or-replace of one EPUB.
    /// Anything else (remove, set_metadata, add without automerge overwrite, ...) is refused before calibredb starts.
    /// Writing to Calibre beyond this needs the user's explicit OK (see CLAUDE.md).
    /// </summary>
    public static class CalibredbCommands
    {
        public static IReadOnlyList<string> ListTitles() =>
            new[] { "list", "--fields", "title,authors", "--for-machine", "--limit", "1000000" };

        /// <summary>
        /// Add the EPUB as a new book, or replace the EPUB of the book with the same title + author
        /// (--automerge overwrite). Title, author and series are passed explicitly so Calibre doesn't guess them.
        /// </summary>
        public static IReadOnlyList<string> AddOrReplace(string epubPath, string title, string author, string series, string seriesIndex)
        {
            var args = new List<string> { "add", "--automerge", "overwrite", "--title", title, "--authors", author };
            if (series.Length > 0) { args.AddRange(new[] { "--series", series }); }
            if (seriesIndex.Length > 0) { args.AddRange(new[] { "--series-index", seriesIndex }); }
            args.Add(epubPath);
            return args;
        }

        private static readonly HashSet<string> AddOptionsWithValue = new() { "--title", "--authors", "--series", "--series-index" };

        public static bool IsAllowed(IReadOnlyList<string> args)
        {
            if (args.SequenceEqual(ListTitles())) { return true; }

            // add --automerge overwrite [--title X] [--authors X] [--series X] [--series-index X] <one .epub file>
            if (args.Count < 4 || args[0] != "add" || args[1] != "--automerge" || args[2] != "overwrite") { return false; }
            var i = 3;
            while (i < args.Count - 1)
            {
                if (!AddOptionsWithValue.Contains(args[i]) || i + 1 >= args.Count - 1) { return false; }
                i += 2;
            }
            var file = args[^1];
            return i == args.Count - 1 && !file.StartsWith("-") && file.EndsWith(".epub", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Runs the real calibredb executable with the server and login from CalibreSettings.</summary>
    public sealed class ProcessCalibredb : ICalibredb
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);
        private readonly CalibreSettings _settings;

        public ProcessCalibredb(CalibreSettings settings) => _settings = settings;

        public CalibredbResult Run(IReadOnlyList<string> arguments)
        {
            if (!CalibredbCommands.IsAllowed(arguments))
            {
                throw new InvalidOperationException($"Refusing to run calibredb '{arguments.FirstOrDefault()}': only listing titles and add-or-replace uploads are allowed.");
            }

            var psi = new ProcessStartInfo(_settings.CalibredbPath)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var arg in arguments) { psi.ArgumentList.Add(arg); }
            psi.ArgumentList.Add("--with-library");
            psi.ArgumentList.Add(_settings.LibraryUrl);
            if (_settings.Username.Length > 0)
            {
                psi.ArgumentList.Add("--username");
                psi.ArgumentList.Add(_settings.Username);
            }

            // calibredb's "<stdin>" password option opens an interactive prompt, so the password goes through its
            // "<f:path>" option: a temp file only this user can read, deleted right after the call. It never appears
            // on the command line or in logs.
            string? passwordFile = null;
            try
            {
                if (_settings.Password.Length > 0)
                {
                    passwordFile = Path.GetTempFileName();
                    if (!OperatingSystem.IsWindows())
                    {
                        File.SetUnixFileMode(passwordFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                    }
                    File.WriteAllText(passwordFile, _settings.Password);
                    psi.ArgumentList.Add("--password");
                    psi.ArgumentList.Add($"<f:{passwordFile}>");
                }

                using var process = Process.Start(psi) ?? throw new InvalidOperationException($"Could not start {_settings.CalibredbPath}.");
                // Read both streams at once so a full buffer on one can't block calibredb.
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(Timeout))
                {
                    process.Kill(entireProcessTree: true);
                    return new CalibredbResult(-1, "", $"calibredb timed out after {Timeout.TotalMinutes} minutes.");
                }
                return new CalibredbResult(process.ExitCode, stdout.Result, stderr.Result);
            }
            finally
            {
                if (passwordFile != null)
                {
                    try { File.Delete(passwordFile); } catch (IOException) { }
                }
            }
        }
    }
}

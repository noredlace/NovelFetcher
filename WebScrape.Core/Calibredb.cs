using System.Diagnostics;
using System.Text;
using Newtonsoft.Json.Linq;

namespace WebScrape
{
    /// <summary>
    /// Where the Calibre server is and how to log in. Each value comes from the first place it's set: environment
    /// variable (CALIBRE_SERVER_URL, CALIBRE_LIBRARY, CALIBRE_USERNAME, CALIBRE_PASSWORD, CALIBREDB_PATH), then the
    /// connection saved on the Settings page (database, password encrypted; ADR 0010), then the default. The old
    /// config/calibre.json is only read once, by the import into the database. ToString never shows the password.
    /// </summary>
    public sealed record CalibreSettings(string ServerUrl, string Library, string Username, string Password, string CalibredbPath)
    {
        public const string ConfigFileName = "calibre.json";

        /// <summary>The environment variables, in field order; any that is set wins over the saved value.</summary>
        public static readonly IReadOnlyList<string> EnvironmentVariables =
            new[] { "CALIBRE_SERVER_URL", "CALIBRE_LIBRARY", "CALIBRE_USERNAME", "CALIBRE_PASSWORD", "CALIBREDB_PATH" };

        /// <summary>D:\Calibre\calibredb.exe on Windows (this PC); elsewhere (Docker) calibredb from PATH.</summary>
        public static string DefaultCalibredbPath => OperatingSystem.IsWindows() ? @"D:\Calibre\calibredb.exe" : "calibredb";

        /// <summary>
        /// Where the saved connection comes from: set at startup to read the database (CalibreSettingsStore.Load with the
        /// app's secret protector). Null (tests, or before startup) = environment variables and defaults only.
        /// </summary>
        public static Func<CalibreSettings?>? Stored { get; set; }

        public string LibraryUrl => $"{ServerUrl.TrimEnd('/')}/#{Library}";

        /// <summary>Settings for this machine: environment variables, then the saved connection, then defaults.</summary>
        public static CalibreSettings Load() => Resolve(Environment.GetEnvironmentVariable, Stored?.Invoke());

        /// <summary>The old config file's location (repo config/calibre.json), for the one-time import; null without a repo (e.g. a container).</summary>
        public static string? ConfigFilePath
        {
            get
            {
                try { return Path.Combine(NovelStore.FindRepoRoot(), "config", ConfigFileName); }
                catch (InvalidOperationException) { return null; }
            }
        }

        /// <summary>The values in an old config file's JSON as written (empty for missing ones); null for no/empty JSON.</summary>
        public static CalibreSettings? FromConfigJson(string? configJson)
        {
            if (string.IsNullOrWhiteSpace(configJson)) { return null; }
            var config = JObject.Parse(configJson);
            string Value(string key) => (string?)config[key] ?? "";
            return new CalibreSettings(Value("serverUrl"), Value("library"), Value("username"), Value("password"), Value("calibredbPath"));
        }

        public static CalibreSettings Resolve(Func<string, string?> environment, string? configJson) =>
            Resolve(environment, FromConfigJson(configJson));

        public static CalibreSettings Resolve(Func<string, string?> environment, CalibreSettings? stored)
        {
            string Get(string envName, string? saved, string fallback)
            {
                var fromEnv = environment(envName);
                if (!string.IsNullOrEmpty(fromEnv)) { return fromEnv; }
                return string.IsNullOrEmpty(saved) ? fallback : saved;
            }

            return new CalibreSettings(
                Get("CALIBRE_SERVER_URL", stored?.ServerUrl, ""),
                Get("CALIBRE_LIBRARY", stored?.Library, "books"),
                Get("CALIBRE_USERNAME", stored?.Username, ""),
                Get("CALIBRE_PASSWORD", stored?.Password, ""),
                Get("CALIBREDB_PATH", stored?.CalibredbPath, DefaultCalibredbPath));
        }

        /// <summary>Why these settings can't be used, or null when they look usable.</summary>
        public string? Problem()
        {
            if (ServerUrl.Length == 0)
            {
                return "No Calibre server set. Fill in the server URL on the Settings page (or set CALIBRE_SERVER_URL).";
            }
            if (Password.Length > 0 && Username.Length == 0)
            {
                return "A Calibre password is set but no username. Fill in the username on the Settings page (or set CALIBRE_USERNAME).";
            }
            // A bare name ("calibredb") is looked up on PATH when it runs; a path has to exist.
            if (CalibredbPath.IndexOfAny(new[] { '/', '\\' }) >= 0 && !File.Exists(CalibredbPath))
            {
                return $"calibredb not found at '{CalibredbPath}'. Set the calibredb path on the Settings page (or CALIBREDB_PATH).";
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
    /// The only calibredb commands the app may run: reading the library's titles, add-or-replace of one EPUB, and setting
    /// the description (comments) of one book by id, which the uploader does only for the book an upload just replaced
    /// (user-approved 2026-12-08: --automerge overwrite replaces the file but keeps the old description, so a growing
    /// volume kept saying "Chapters 501–501"). Anything else (remove, other set_metadata fields or an OPF, add without
    /// automerge overwrite, ...) is refused before calibredb starts. Writing to Calibre beyond this needs the user's
    /// explicit OK (see CLAUDE.md).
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

        /// <summary>Set one book's description (Calibre's "comments" field) and nothing else.</summary>
        public static IReadOnlyList<string> SetDescription(int bookId, string description) =>
            new[] { "set_metadata", "--field", "comments:" + description, bookId.ToString(System.Globalization.CultureInfo.InvariantCulture) };

        private static readonly HashSet<string> AddOptionsWithValue = new() { "--title", "--authors", "--series", "--series-index" };

        public static bool IsAllowed(IReadOnlyList<string> args)
        {
            if (args.SequenceEqual(ListTitles())) { return true; }

            // set_metadata --field comments:<text> <book id>: exactly this shape, only the comments field, one numeric id.
            if (args.Count > 0 && args[0] == "set_metadata")
            {
                return args.Count == 4 && args[1] == "--field" && args[2].StartsWith("comments:", StringComparison.Ordinal)
                    && int.TryParse(args[3], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0;
            }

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

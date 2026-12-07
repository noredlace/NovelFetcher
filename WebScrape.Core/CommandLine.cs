namespace WebScrape
{
    /// <summary>What the program was asked to do (parsed from its arguments).</summary>
    public abstract record Command;

    /// <summary>No arguments (or `serve`): start the web UI. HostArgs go to ASP.NET (e.g. --urls http://0.0.0.0:5080).</summary>
    public sealed record ServeCommand(IReadOnlyList<string> HostArgs) : Command
    {
        public bool Equals(ServeCommand? other) => other != null && HostArgs.SequenceEqual(other.HostArgs);
        public override int GetHashCode() => HostArgs.Count;
    }

    /// <summary>`run --enabled`: catch up every enabled novel (what no arguments did before the web UI).</summary>
    public sealed record ScrapeEnabledCommand : Command;

    /// <summary>
    /// `run &lt;NovelIdentifier&gt; [--max N] [--no-upload]`: catch up one novel, enabled or not. The options only apply to
    /// this run (RunOptions); config/novels.json and the loaded novel are never changed.
    /// </summary>
    public sealed record RunCommand(string Novel, int? MaxNewChapters, bool NoUpload) : Command
    {
        public RunOptions Options => new(MaxNewChapters, NoUpload);
    }

    public sealed record ListCommand : Command;
    public sealed record BuildCommand(string Novel) : Command;
    /// <summary>`upload &lt;Novel&gt; [--dry-run]`: upload (or just check) the volumes queued in the novel's PendingUploads.</summary>
    public sealed record UploadCommand(string Novel, bool DryRun = false) : Command;

    /// <summary>`upload-file &lt;path.epub&gt; [--dry-run] [--author "X"] [--allow-duplicate]`: upload one EPUB by hand.</summary>
    public sealed record UploadFileCommand(string Path, bool DryRun = false, string? Author = null, bool AllowDuplicate = false) : Command;
    public sealed record ImportCommand(string Novel, string Folder, string UrlPattern) : Command;

    /// <summary>The arguments didn't make sense; Message says why (the usage text is printed after it).</summary>
    public sealed record UsageError(string Message) : Command;

    public static class CommandLine
    {
        public const string Usage = """
            Usage:
              WebScrape                                     start the web UI (http://localhost:5080)
              WebScrape serve [--urls http://0.0.0.0:5080]  the same, with ASP.NET options (e.g. to listen on the network)
              WebScrape run --enabled                       catch up every enabled novel
              WebScrape run <Novel> [--max N] [--no-upload] catch up one novel, enabled or not
                                                              --max N      at most N new chapters this run
                                                              --no-upload  don't upload to Calibre this run
              WebScrape list                                every novel: enabled, site, chapters, last run, uploads
              WebScrape build <Novel>                       rebuild all EPUBs from saved chapters (no web requests)
              WebScrape upload <Novel> [--dry-run]          upload volumes still queued for Calibre (--dry-run: only show what it would do)
              WebScrape upload-file <path.epub> [--dry-run] [--author "Name"] [--allow-duplicate]
                  upload one EPUB: adds a new book, or replaces the EPUB of the book with the same title + author.
                  Refuses if it would duplicate a same-title book with another author, unless --allow-duplicate.
              WebScrape import <Novel> <folder> <urlPattern>
                  one-time import of an old output folder; {n} in urlPattern = chapter number
            <Novel> is the novel's NovelIdentifier from config/novels.json (or novels/novels.json).
            """;

        public static Command Parse(IReadOnlyList<string> args)
        {
            if (args.Count == 0) { return new ServeCommand(Array.Empty<string>()); }

            var name = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToList();
            return name switch
            {
                "serve" => new ServeCommand(rest),
                "run" => ParseRun(rest),
                "list" => rest.Count == 0 ? new ListCommand() : new UsageError("list takes no arguments."),
                "build" => rest.Count == 1 ? new BuildCommand(rest[0]) : new UsageError("build needs exactly one <Novel>."),
                "upload" => ParseUpload(rest),
                "upload-file" => ParseUploadFile(rest),
                "import" => rest.Count == 3 ? new ImportCommand(rest[0], rest[1], rest[2]) : new UsageError("import needs <Novel> <folder> <urlPattern>."),
                _ => new UsageError($"Unknown command '{args[0]}'."),
            };
        }

        private static Command ParseUpload(List<string> args)
        {
            var dryRun = args.Remove("--dry-run");
            if (args.FirstOrDefault(a => a.StartsWith("--")) is string unknown) { return new UsageError($"Unknown option '{unknown}' for upload."); }
            return args.Count == 1 ? new UploadCommand(args[0], dryRun) : new UsageError("upload needs exactly one <Novel>.");
        }

        private static Command ParseUploadFile(List<string> args)
        {
            string? path = null;
            string? author = null;
            bool dryRun = false, allowDuplicate = false;
            for (var i = 0; i < args.Count; i++)
            {
                switch (args[i])
                {
                    case "--dry-run": dryRun = true; break;
                    case "--allow-duplicate": allowDuplicate = true; break;
                    case "--author":
                        if (i + 1 >= args.Count || args[i + 1].Length == 0) { return new UsageError("--author needs a name."); }
                        author = args[++i];
                        break;
                    default:
                        if (args[i].StartsWith("--")) { return new UsageError($"Unknown option '{args[i]}' for upload-file."); }
                        if (path != null) { return new UsageError("upload-file takes one <path.epub>."); }
                        path = args[i];
                        break;
                }
            }
            return path == null ? new UsageError("upload-file needs a <path.epub>.") : new UploadFileCommand(path, dryRun, author, allowDuplicate);
        }

        private static Command ParseRun(List<string> args)
        {
            if (args.Contains("--enabled"))
            {
                return args.Count == 1 ? new ScrapeEnabledCommand() : new UsageError("run --enabled takes no other arguments.");
            }

            string? novel = null;
            int? max = null;
            var noUpload = false;

            for (var i = 0; i < args.Count; i++)
            {
                switch (args[i])
                {
                    case "--max":
                        if (i + 1 >= args.Count || !int.TryParse(args[i + 1], out var n) || n < 1)
                        {
                            return new UsageError("--max needs a number of chapters (1 or more).");
                        }
                        max = n;
                        i++;
                        break;
                    case "--no-upload":
                        noUpload = true;
                        break;
                    default:
                        if (args[i].StartsWith("--")) { return new UsageError($"Unknown option '{args[i]}' for run."); }
                        if (novel != null) { return new UsageError("run takes one <Novel>."); }
                        novel = args[i];
                        break;
                }
            }
            return novel == null ? new UsageError("run needs a <Novel>.") : new RunCommand(novel, max, noUpload);
        }
    }
}

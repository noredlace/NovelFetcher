namespace WebScrape
{
    /// <summary>What the program was asked to do (parsed from its arguments).</summary>
    public abstract record Command;

    /// <summary>No arguments: catch up every enabled novel.</summary>
    public sealed record ScrapeEnabledCommand : Command;

    /// <summary>
    /// `run &lt;NovelIdentifier&gt; [--max N] [--no-upload]`: catch up one novel, enabled or not. The options only change this
    /// run (in memory); config/novels.json is never touched.
    /// </summary>
    public sealed record RunCommand(string Novel, int? MaxNewChapters, bool NoUpload) : Command
    {
        /// <summary>Apply this run's options to the loaded novel (in memory only).</summary>
        public void ApplyTo(Novel novel)
        {
            if (MaxNewChapters is int max)
            {
                novel.Loop = max;
                novel.RunFirstChapterOnly = false; // --max decides how many chapters this time
            }
            if (NoUpload) { novel.UploadToCalibre = false; }
        }
    }

    public sealed record ListCommand : Command;
    public sealed record BuildCommand(string Novel) : Command;
    public sealed record UploadCommand(string Novel) : Command;
    public sealed record ImportCommand(string Novel, string Folder, string UrlPattern) : Command;

    /// <summary>The arguments didn't make sense; Message says why (the usage text is printed after it).</summary>
    public sealed record UsageError(string Message) : Command;

    public static class CommandLine
    {
        public const string Usage = """
            Usage:
              WebScrape                                     catch up every enabled novel
              WebScrape run <Novel> [--max N] [--no-upload] catch up one novel, enabled or not
                                                              --max N      at most N new chapters this run
                                                              --no-upload  don't upload to Calibre this run
              WebScrape list                                every novel: enabled, site, chapters, last run, uploads
              WebScrape build <Novel>                       rebuild all EPUBs from saved chapters (no web requests)
              WebScrape upload <Novel>                      retry volumes still queued for Calibre upload
              WebScrape import <Novel> <folder> <urlPattern>
                  one-time import of an old output folder; {n} in urlPattern = chapter number
            <Novel> is the novel's NovelIdentifier from config/novels.json (or novels/novels.json).
            """;

        public static Command Parse(IReadOnlyList<string> args)
        {
            if (args.Count == 0) { return new ScrapeEnabledCommand(); }

            var name = args[0].ToLowerInvariant();
            var rest = args.Skip(1).ToList();
            return name switch
            {
                "run" => ParseRun(rest),
                "list" => rest.Count == 0 ? new ListCommand() : new UsageError("list takes no arguments."),
                "build" => rest.Count == 1 ? new BuildCommand(rest[0]) : new UsageError("build needs exactly one <Novel>."),
                "upload" => rest.Count == 1 ? new UploadCommand(rest[0]) : new UsageError("upload needs exactly one <Novel>."),
                "import" => rest.Count == 3 ? new ImportCommand(rest[0], rest[1], rest[2]) : new UsageError("import needs <Novel> <folder> <urlPattern>."),
                _ => new UsageError($"Unknown command '{args[0]}'."),
            };
        }

        private static Command ParseRun(List<string> args)
        {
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

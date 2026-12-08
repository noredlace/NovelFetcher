using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace WebScrape
{
    /// <summary>What a job does for one novel (ADR 0009).</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum JobKind
    {
        /// <summary>Scrape new chapters, rebuild changed volumes, upload if the novel has UploadToCalibre.</summary>
        Run,
        /// <summary>Rebuild every volume from saved chapters (no web requests, no upload).</summary>
        Build,
        /// <summary>Upload (or with DryRun, check) the volumes queued in PendingUploads.</summary>
        Upload,
    }

    /// <summary>How a job ended.</summary>
    [JsonConverter(typeof(StringEnumConverter))]
    public enum RunOutcome
    {
        /// <summary>Run: no newer chapter on the site (could still have saved some first).</summary>
        UpToDate,
        /// <summary>Run: saved as many chapters as Loop / --max / RunFirstChapterOnly allowed.</summary>
        LimitReached,
        /// <summary>The job stopped on purpose; Reason says why (locked chapter, layout not found, failed uploads...).</summary>
        Stopped,
        /// <summary>Stop was pressed (or Ctrl+C); everything saved before that is kept.</summary>
        Cancelled,
        /// <summary>Unexpected error; Reason has the message.</summary>
        Failed,
        /// <summary>Build / Upload finished.</summary>
        Done,
    }

    /// <summary>
    /// Options for one job only. The loaded novel list is never changed by them. Volumes (upload jobs): upload just these
    /// EPUB file names from the novel's epub folder instead of the queued ones.
    /// </summary>
    public sealed record RunOptions(int? MaxNewChapters = null, bool NoUpload = false, bool DryRun = false, IReadOnlyList<string>? Volumes = null, bool Scheduled = false)
    {
        public static readonly RunOptions None = new();

        /// <summary>A copy of the novel with this job's options applied; the original is left alone.</summary>
        public Novel ApplyTo(Novel novel)
        {
            var copy = novel.Copy();
            if (Scheduled && MaxNewChapters == null) { copy.Loop = copy.ScheduledLoop; } // the daily run's own, smaller limit
            if (MaxNewChapters is int max)
            {
                copy.Loop = max;
                copy.RunFirstChapterOnly = false; // --max decides how many chapters this time
            }
            if (NoUpload) { copy.UploadToCalibre = false; }
            return copy;
        }
    }

    /// <summary>The result of one job, kept as novels/&lt;id&gt;/last-run.json and shown by `list` and the UI.</summary>
    public sealed record RunResult
    {
        public string Novel { get; init; } = "";
        public JobKind Kind { get; init; }
        public RunOutcome Outcome { get; init; }
        /// <summary>Why it stopped or failed; empty otherwise.</summary>
        public string Reason { get; init; } = "";
        public DateTimeOffset Started { get; init; }
        public DateTimeOffset Finished { get; init; }
        public int ChaptersSaved { get; init; }
        public int? FirstChapter { get; init; }
        public int? LastChapter { get; init; }
        public int VolumesBuilt { get; init; }
        /// <summary>Volumes still queued for upload when the job ended.</summary>
        public int PendingUploads { get; init; }
        /// <summary>Started by the daily schedule (phase 5) rather than a button or a command.</summary>
        public bool Scheduled { get; init; }

        /// <summary>One line for `list` and the Novels page, e.g. "Stopped: chapter 503 'x' is locked (...)".</summary>
        [JsonIgnore]
        public string Summary
        {
            get
            {
                var saved = ChaptersSaved == 0 ? "" : $", saved {ChaptersSaved} chapter(s) ({FirstChapter}-{LastChapter})";
                return Outcome switch
                {
                    RunOutcome.UpToDate => $"Up to date{saved}",
                    RunOutcome.LimitReached => $"Limit reached{saved}",
                    RunOutcome.Stopped => $"Stopped: {Reason}{saved}",
                    RunOutcome.Cancelled => $"Cancelled{saved}",
                    RunOutcome.Failed => $"Failed: {Reason}{saved}",
                    _ => Kind == JobKind.Build ? $"Rebuilt {VolumesBuilt} volume(s)" : (Reason.Length > 0 ? Reason : "Done"),
                };
            }
        }

        [JsonIgnore]
        public bool IsProblem => Outcome is RunOutcome.Stopped or RunOutcome.Failed;
    }
}

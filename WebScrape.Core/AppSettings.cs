using System.Globalization;
using Newtonsoft.Json;

namespace WebScrape
{
    /// <summary>
    /// App settings edited on the web UI's Settings page, kept in the data folder (novels/settings.json, git-ignored).
    /// The daily schedule (phase 5) runs every enabled novel once a day at DailyRunTime, when ScheduleEnabled.
    /// </summary>
    public sealed class AppSettings
    {
        public const string FileName = "settings.json";
        public const string TimeFormat = "HH:mm";

        /// <summary>Run the enabled novels once a day. Off until turned on.</summary>
        public bool ScheduleEnabled { get; set; }

        /// <summary>When the daily run starts, local time, as HH:mm (24-hour).</summary>
        public string DailyRunTime { get; set; } = "03:00";

        public static string DefaultPath => Path.Combine(NovelStore.RootDirectory, FileName);

        /// <summary>The daily time as a TimeOnly; null if it isn't a valid HH:mm.</summary>
        [JsonIgnore]
        public TimeOnly? RunTime =>
            TimeOnly.TryParseExact(DailyRunTime, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

        /// <summary>The settings in `path`, or the defaults if there's no file yet. A typo in the file is an error, like the other config files.</summary>
        public static AppSettings Load(string path)
        {
            var settings = File.Exists(path) ? ConfigJson.Read<AppSettings>(path) ?? new AppSettings() : new AppSettings();
            if (settings.RunTime == null)
            {
                throw new InvalidOperationException($"{path}: DailyRunTime '{settings.DailyRunTime}' isn't a time as HH:mm (e.g. 03:00).");
            }
            return settings;
        }

        public static AppSettings Load() => Load(DefaultPath);

        public IReadOnlyList<string> Validate()
        {
            var problems = new List<string>();
            if (RunTime == null) { problems.Add($"Daily run time '{DailyRunTime}' isn't a time as HH:mm (24-hour, e.g. 03:00)."); }
            return problems;
        }

        /// <summary>Save to `path` (previous file kept as .bak). Throws InvalidOperationException when invalid.</summary>
        public void Save(string path)
        {
            var problems = Validate();
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }
            ConfigJson.Update(path, _ => JsonConvert.SerializeObject(this, Formatting.Indented) + Environment.NewLine);
        }

        public void Save() => Save(DefaultPath);

        /// <summary>The next time the daily run would start after `now` (today if it's still ahead, else tomorrow); null when off or invalid.</summary>
        public DateTime? NextRun(DateTime now)
        {
            if (!ScheduleEnabled || RunTime is not TimeOnly time) { return null; }
            var today = now.Date + time.ToTimeSpan();
            return today > now ? today : today.AddDays(1);
        }
    }
}

using System.Globalization;
using Newtonsoft.Json;

namespace WebScrape
{
    /// <summary>
    /// App settings edited on the web UI's Settings page, stored as one row in the database (ADR 0010; before that
    /// novels/settings.json, which the one-time import reads). The daily schedule (phase 5) runs every enabled novel
    /// once a day at DailyRunTime, when ScheduleEnabled.
    /// </summary>
    public sealed class AppSettings
    {
        public const string FileName = "settings.json";
        /// <summary>The row in the settings table.</summary>
        public const string Key = "app";
        public const string TimeFormat = "HH:mm";

        /// <summary>Run the enabled novels once a day. Off until turned on.</summary>
        public bool ScheduleEnabled { get; set; }

        /// <summary>When the daily run starts, local time, as HH:mm (24-hour).</summary>
        public string DailyRunTime { get; set; } = "03:00";

        /// <summary>
        /// Calibre is optional: off = no uploads anywhere (runs, buttons, the CLI's upload commands); the novels keep their
        /// UploadToCalibre setting for when it's turned back on. Off on a fresh install; on after importing a Calibre config.
        /// </summary>
        public bool CalibreEnabled { get; set; }

        /// <summary>The pre-database settings file in the data folder; only read by the one-time import.</summary>
        public static string FilePath => Path.Combine(NovelStore.RootDirectory, FileName);

        /// <summary>The daily time as a TimeOnly; null if it isn't a valid HH:mm.</summary>
        [JsonIgnore]
        public TimeOnly? RunTime =>
            TimeOnly.TryParseExact(DailyRunTime, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time) ? time : null;

        /// <summary>The saved settings, or the defaults if none were saved yet.</summary>
        public static AppSettings Load(AppDatabase db)
        {
            var json = db.Get(AppDatabase.Settings, Key);
            return json == null ? new AppSettings() : Checked(ConfigJson.Parse<AppSettings>(json, $"settings in {db.Path}"), db.Path);
        }

        /// <summary>The settings in an old settings file (one-time import), or null if there's none. A typo is an error.</summary>
        public static AppSettings? ReadFile(string path) =>
            File.Exists(path) ? Checked(ConfigJson.Read<AppSettings>(path) ?? new AppSettings(), path) : null;

        private static AppSettings Checked(AppSettings settings, string source)
        {
            if (settings.RunTime == null)
            {
                throw new InvalidOperationException($"{source}: DailyRunTime '{settings.DailyRunTime}' isn't a time as HH:mm (e.g. 03:00).");
            }
            return settings;
        }

        public IReadOnlyList<string> Validate()
        {
            var problems = new List<string>();
            if (RunTime == null) { problems.Add($"Daily run time '{DailyRunTime}' isn't a time as HH:mm (24-hour, e.g. 03:00)."); }
            return problems;
        }

        /// <summary>Save. Throws InvalidOperationException when invalid.</summary>
        public void Save(AppDatabase db)
        {
            var problems = Validate();
            if (problems.Count > 0) { throw new InvalidOperationException(string.Join(" ", problems)); }
            db.Put(AppDatabase.Settings, Key, JsonConvert.SerializeObject(this, Formatting.Indented));
        }

        /// <summary>The next time the daily run would start after `now` (today if it's still ahead, else tomorrow); null when off or invalid.</summary>
        public DateTime? NextRun(DateTime now)
        {
            if (!ScheduleEnabled || RunTime is not TimeOnly time) { return null; }
            var today = now.Date + time.ToTimeSpan();
            return today > now ? today : today.AddDays(1);
        }
    }
}

namespace WebScrape
{
    /// <summary>
    /// One ChromeDriver copy per novel. The undetected driver patches the chromedriver file in place when it starts
    /// Chrome, so two novels starting at the same time would patch (and run) the same file: Linux refuses with
    /// "Text file busy" (found in spike S1, ADR 0005) and Windows locks a running exe. Each novel gets its own copy
    /// next to the original, refreshed whenever the original changes (e.g. after a Chrome update).
    /// </summary>
    public static class ChromeDriverCopies
    {
        private static readonly object CopyLock = new();

        /// <summary>
        /// Path of this novel's own copy of the driver at `driverPath`, creating or refreshing it if needed.
        /// Copies live in a "per-novel" folder next to the original.
        /// </summary>
        public static string ForNovel(string driverPath, string novelIdentifier)
        {
            var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(driverPath)) ?? ".", "per-novel", SafeName(novelIdentifier));
            var copyPath = Path.Combine(folder, Path.GetFileName(driverPath));

            // Copies are made one at a time (cheap: a few MB), so no two threads write the same copy.
            lock (CopyLock)
            {
                if (!IsUpToDate(driverPath, copyPath))
                {
                    Directory.CreateDirectory(folder);
                    File.Copy(driverPath, copyPath, overwrite: true);
                    if (!OperatingSystem.IsWindows())
                    {
                        File.SetUnixFileMode(copyPath, File.GetUnixFileMode(driverPath) | UnixFileMode.UserExecute);
                    }
                }
            }
            return copyPath;
        }

        /// <summary>
        /// The copy is current if it exists and was written after the original last changed. (The undetected driver
        /// patches the copy itself afterwards, so sizes and contents are expected to differ.)
        /// </summary>
        private static bool IsUpToDate(string driverPath, string copyPath) =>
            File.Exists(copyPath) && File.GetLastWriteTimeUtc(copyPath) >= File.GetLastWriteTimeUtc(driverPath);

        /// <summary>Folder-safe version of a novel identifier ("The Youngest Son..." keeps its spaces; invalid characters become '-').</summary>
        public static string SafeName(string novelIdentifier)
        {
            var name = string.Join("-", novelIdentifier.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
            return name.Length > 0 ? name : "unnamed";
        }
    }
}

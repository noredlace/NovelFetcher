using System.Diagnostics;

namespace WebScrape
{
    /// <summary>
    /// Uploads EPUBs to Calibre by running scripts/calibre-upload.ps1, the project's only approved way to write
    /// to Calibre. The script reads the server and login from config/calibre.json, adds or replaces the book,
    /// and refuses uploads that would create a duplicate.
    /// </summary>
    public static class CalibreUploader
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

        public static string ScriptPath => Path.Combine(NovelStore.FindRepoRoot(), "scripts", "calibre-upload.ps1");

        /// <summary>Upload one EPUB; true if the script succeeded. Script output is passed to log line by line.</summary>
        public static bool Upload(string epubPath, Action<string> log)
        {
            var psi = new ProcessStartInfo("pwsh")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            foreach (var arg in new[] { "-NoProfile", "-NonInteractive", "-File", ScriptPath, "-Path", epubPath })
            {
                psi.ArgumentList.Add(arg);
            }

            try
            {
                using var process = Process.Start(psi) ?? throw new InvalidOperationException("Could not start pwsh.");
                // Read both streams concurrently so a full buffer on one can't block the script.
                var stdout = process.StandardOutput.ReadToEndAsync();
                var stderr = process.StandardError.ReadToEndAsync();
                if (!process.WaitForExit(Timeout))
                {
                    process.Kill(entireProcessTree: true);
                    log($"Upload timed out after {Timeout.TotalMinutes} minutes.");
                    return false;
                }

                foreach (var line in (stdout.Result + "\n" + stderr.Result).Split('\n'))
                {
                    var trimmed = line.TrimEnd('\r');
                    if (!string.IsNullOrWhiteSpace(trimmed)) { log("  " + trimmed); }
                }
                return process.ExitCode == 0;
            }
            catch (Exception ex)
            {
                log($"Upload could not run: {ex.Message} (needs PowerShell 7 'pwsh' on PATH).");
                return false;
            }
        }

        /// <summary>
        /// Upload every volume waiting in state.PendingUploads. Successful ones are removed from the list
        /// (saved after each), failed ones stay and are retried on the next run.
        /// </summary>
        public static void UploadPending(NovelStore store, NovelState state, Action<string> log)
        {
            if (state.PendingUploads.Count == 0) { return; }

            foreach (var fileName in state.PendingUploads.ToList())
            {
                var path = Path.Combine(store.EpubDirectory, fileName);
                if (!File.Exists(path))
                {
                    log($"Pending upload {fileName} no longer exists; dropping it from the list.");
                    state.PendingUploads.Remove(fileName);
                    store.SaveState(state);
                    continue;
                }

                log($"Uploading {fileName} to Calibre...");
                if (Upload(path, log))
                {
                    state.PendingUploads.Remove(fileName);
                    store.SaveState(state);
                    log($"Uploaded {fileName}.");
                }
                else
                {
                    log($"Upload of {fileName} FAILED; it stays queued and will be retried on the next run.");
                }
            }
        }
    }
}

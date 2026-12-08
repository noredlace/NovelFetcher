using Microsoft.AspNetCore.DataProtection;
using WebScrape.Components;

namespace WebScrape
{
    /// <summary>
    /// The web UI host (ADR 0007): Blazor with interactive server rendering, plain HTTP, no login. Meant for this PC
    /// and the home network only (remote access through the VPN, never exposed). Listens on localhost unless
    /// --urls / ASPNETCORE_URLS says otherwise (e.g. http://0.0.0.0:5080 in Docker).
    /// </summary>
    public static class WebUi
    {
        public const string DefaultUrl = "http://localhost:5080";

        public static async Task RunAsync(string[] args)
        {
            // Content root = the program's folder (appsettings.json is there), not wherever it was started from.
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
            if (string.IsNullOrEmpty(builder.Configuration["urls"])) { builder.WebHost.UseUrls(DefaultUrl); }
            // Serve wwwroot and the scoped CSS from the build output too (not only after `dotnet publish`).
            builder.WebHost.UseStaticWebAssets();

            builder.Services.AddRazorComponents().AddInteractiveServerComponents();
            // ASP.NET's own keys (form tokens, circuits) in the data folder too, next to the Calibre password's, so they
            // survive a container restart instead of being thrown away (and warned about) each time.
            builder.Services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(SecretProtector.KeysDirectory))
                .SetApplicationName("WebScrape");
            // The database (ADR 0010), opened once at startup (imports the old JSON files the first time).
            var protector = SecretProtector.ForApp();
            var db = AppStorage.Open(protector, new ConsoleScrapeLog());
            builder.Services.AddSingleton(db);
            builder.Services.AddSingleton<ISecretProtector>(protector);
            builder.Services.AddSingleton<NovelLibrary>();
            builder.Services.AddSingleton<NovelJobRunner>();
            // Site tests open Chrome too; they share the runner's ChromeDriver download (each uses its own copy).
            builder.Services.AddSingleton(sp => new SiteTester(sp.GetRequiredService<NovelJobRunner>().DriverPath));
            builder.Services.AddSingleton(sp => new RunService(
                sp.GetRequiredService<NovelJobRunner>(),
                new RunHistory(NovelStore.RootDirectory, db),
                echo: new ConsoleScrapeLog(), // job lines also go to the console, as with the CLI
                uploadsEnabled: () => AppSettings.Load(db).CalibreEnabled));
            // The daily schedule (phase 5): only the web host runs it, not the one-off CLI commands.
            builder.Services.AddSingleton(sp => new DailyScheduler(
                sp.GetRequiredService<RunService>(),
                () => AppSettings.Load(db),
                () => sp.GetRequiredService<NovelLibrary>().Load().Novels,
                new ConsoleScrapeLog()));
            builder.Services.AddHostedService<ScheduleTicker>();

            var app = builder.Build();
            if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Error", createScopeForErrors: true); }
            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            app.UseAntiforgery();
            app.MapStaticAssets();
            MapDownloads(app, db);
            app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

            // Shutting down (Ctrl+C, docker stop): ask running jobs to stop after their chapter in progress and give them
            // a minute, so nothing is left half-saved.
            var runs = app.Services.GetRequiredService<RunService>();
            app.Lifetime.ApplicationStopping.Register(() =>
            {
                var active = runs.ActiveJobs;
                if (active.Count == 0) { return; }
                Console.WriteLine($"Stopping {active.Count} running job(s) after the chapter in progress...");
                runs.StopAll();
                Task.WaitAll(active.Select(j => (Task)j.Completion).ToArray(), TimeSpan.FromMinutes(1));
            });

            Console.WriteLine($"Web UI: {string.Join(", ", app.Urls.DefaultIfEmpty(builder.Configuration["urls"] ?? DefaultUrl))}  (Ctrl+C to quit)");
            await app.RunAsync();
        }

        /// <summary>The download link for one built volume.</summary>
        public static string DownloadUrl(string novel, string fileName) => $"download/{Uri.EscapeDataString(novel)}/{Uri.EscapeDataString(fileName)}";

        /// <summary>The download link for all of a novel's volumes as a zip.</summary>
        public static string DownloadAllUrl(string novel) => $"download/{Uri.EscapeDataString(novel)}";

        /// <summary>
        /// Downloads of the built EPUBs, so they can be saved from the browser (Calibre is optional). Only novels in the list
        /// and plain .epub names in their epub folder are served (Volumes.PathOf), so nothing else on the disk is reachable.
        /// </summary>
        private static void MapDownloads(WebApplication app, AppDatabase db)
        {
            string? KnownNovel(string id) => NovelCatalog.LoadRaw(db).FirstOrDefault(n => n.NovelIdentifier.Length > 0 && n.NovelIdentifier.Equals(id, StringComparison.OrdinalIgnoreCase))?.NovelIdentifier;

            app.MapGet("/download/{novel}/{file}", (string novel, string file) =>
            {
                var id = KnownNovel(novel);
                var path = id == null ? null : Volumes.PathOf(NovelStore.RootDirectory, id, file);
                return path == null ? Results.NotFound() : Results.File(path, "application/epub+zip", Path.GetFileName(path));
            });

            app.MapGet("/download/{novel}", (string novel) =>
            {
                var id = KnownNovel(novel);
                if (id == null) { return Results.NotFound(); }
                var buffer = new MemoryStream();
                if (!Volumes.WriteZip(NovelStore.RootDirectory, id, buffer)) { return Results.NotFound(); }
                buffer.Position = 0;
                return Results.File(buffer, "application/zip", $"{id} EPUBs.zip");
            });
        }
    }

    /// <summary>The novel list and site profiles, loaded fresh from the database (and config/sites.json) each time.</summary>
    public sealed class NovelLibrary
    {
        private readonly AppDatabase _db;

        public NovelLibrary(AppDatabase db) => _db = db;

        public AppDatabase Database => _db;

        public sealed record Snapshot(SiteProfileSet? Sites, IReadOnlyList<Novel> Novels, IReadOnlyList<string> Warnings, string? Error)
        {
            public Novel? Find(string id) => Novels.FirstOrDefault(n => n.NovelIdentifier.Length > 0 && n.NovelIdentifier.Equals(id, StringComparison.OrdinalIgnoreCase));
        }

        public Snapshot Load()
        {
            var log = new CollectingScrapeLog();
            try
            {
                var sites = SiteProfileSet.Load(_db);
                var novels = NovelCatalog.Load(_db, sites, log);
                return new Snapshot(sites, novels, log.Lines.Select(l => l.Message).ToList(), null);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or Newtonsoft.Json.JsonException or Microsoft.Data.Sqlite.SqliteException)
            {
                // A typo in a config file shouldn't take the UI down; show it instead.
                return new Snapshot(null, Array.Empty<Novel>(), log.Lines.Select(l => l.Message).ToList(), ex.Message);
            }
        }
    }
}

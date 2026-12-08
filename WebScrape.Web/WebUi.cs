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
            builder.Services.AddSingleton<NovelLibrary>();
            builder.Services.AddSingleton<NovelJobRunner>();
            // Site tests open Chrome too; they share the runner's ChromeDriver download (each uses its own copy).
            builder.Services.AddSingleton(sp => new SiteTester(sp.GetRequiredService<NovelJobRunner>().DriverPath));
            builder.Services.AddSingleton(sp => new RunService(
                sp.GetRequiredService<NovelJobRunner>(),
                new FileRunHistory(NovelStore.RootDirectory),
                echo: new ConsoleScrapeLog())); // job lines also go to the console, as with the CLI

            var app = builder.Build();
            if (!app.Environment.IsDevelopment()) { app.UseExceptionHandler("/Error", createScopeForErrors: true); }
            app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
            app.UseAntiforgery();
            app.MapStaticAssets();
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
    }

    /// <summary>The novel list and site profiles, loaded fresh each time so edits to the JSON files show up on refresh.</summary>
    public sealed class NovelLibrary
    {
        public sealed record Snapshot(SiteProfileSet? Sites, IReadOnlyList<Novel> Novels, IReadOnlyList<string> Warnings, string? Error)
        {
            public Novel? Find(string id) => Novels.FirstOrDefault(n => n.NovelIdentifier.Length > 0 && n.NovelIdentifier.Equals(id, StringComparison.OrdinalIgnoreCase));
        }

        public Snapshot Load()
        {
            var log = new CollectingScrapeLog();
            try
            {
                var sites = SiteProfileSet.Load();
                var novels = NovelCatalog.LoadFrom(NovelCatalog.StockPath, NovelCatalog.LocalPath, sites, log);
                return new Snapshot(sites, novels, log.Lines.Select(l => l.Message).ToList(), null);
            }
            catch (Exception ex) when (ex is InvalidOperationException or IOException or Newtonsoft.Json.JsonException)
            {
                // A typo in a config file shouldn't take the UI down; show it instead.
                return new Snapshot(null, Array.Empty<Novel>(), log.Lines.Select(l => l.Message).ToList(), ex.Message);
            }
        }
    }
}

# CLAUDE.md

Novel web scraper: walks a novel site chapter by chapter with undetected Chrome (Selenium), saves each new chapter, and builds 100-chapter "volume" EPUBs. See README.md for goals.

Projects: `WebScrape.Core` (all the logic, a class library), `WebScrape.Web` (the program: today the command-line app, later the Blazor UI host), `WebScrape.Tests` (xUnit, references Core). Namespace is `WebScrape` everywhere.

- `config/novels.json` — the stock novel list (in the repo; copied next to the program at build). Optional `novels/novels.json` in the data folder (git-ignored) adds novels or replaces a stock one with the same `NovelIdentifier`. Loaded by `WebScrape.Core/NovelCatalog.cs`; unknown fields are an error (catches typos).
- `config/sites.json` — stock site profiles keyed by name (`"Fenrirealm"`, `"JadeScrolls"`): XPaths, `ExcludedSelectors`, `LockedSelector`, `NotReadySelector` (loading placeholders like fenrirealm's "Verifying access…" spinner), CSS, and a `Version` (the date the profile last changed, as yyyyMMdd, e.g. `20261206`). A novel sets `"Site": "Fenrirealm"`; anything it sets itself overrides the profile; `""` = no profile (older entries carry their own XPaths). Optional `novels/site-overrides.json` holds my per-site override with `Mode` Default/Custom and `BasedOnVersion` (also yyyyMMdd); an override made against an older stock `Version` logs a "try Default" warning. Versions that aren't valid yyyyMMdd dates are load errors. Code: `WebScrape.Core/SiteProfile.cs` (ADR 0003).
- `WebScrape.Core/Novel.cs` — `ScrapeWebNovel()`: resumes from saved progress, scrapes only new chapters, cleans them
- `WebScrape.Core/NovelStore.cs` — per-novel storage and progress (`state.json`), chapter number parsing, legacy import
- `WebScrape.Core/EpubBuilder.cs` — builds bucket EPUBs (title, author, cover, description, Calibre series metadata)
- `WebScrape.Core/CoverGenerator.cs` — draws the text cover with SkiaSharp + embedded DejaVu fonts (`WebScrape.Core/Fonts/`), so it works on Linux/Docker too
- `WebScrape.Core/ScrapeLog.cs` — run logging: `IScrapeLog` with `LogLine` (time, novel, Info/Warning/Stopped, message). Core never writes to the console itself; `ConsoleScrapeLog` prints the familiar `[Novel] WARNING: ...` format, `CollectingScrapeLog` keeps lines (tests, later the UI). Pass the log in; don't add `Console.WriteLine` to Core.
- `WebScrape.Core/CalibreUploader.cs` — runs `scripts/calibre-upload.ps1` (via `pwsh`) for volumes queued in `state.json` `PendingUploads`
- `WebScrape.Web/Program.cs` — the program (output `WebScrape.dll`; run with `dotnet run --project WebScrape.Web`). Commands: no args = scrape enabled novels; `build <NovelIdentifier>` = rebuild all EPUBs from saved chapters (no web requests, no upload); `upload <NovelIdentifier>` = retry queued uploads (no scraping); `import <NovelIdentifier> <folder> <urlPattern>` = one-time import of an old timestamped output folder

## Output layout (`novels/`, git-ignored, at the repo root)
- `novels/<NovelIdentifier>/state.json` — last chapter number/URL/title and the list of saved chapters. Saved after every chapter, so a crashed run resumes where it stopped.
- `novels/<NovelIdentifier>/chapters/00001.xhtml` — cleaned chapters. `novels/<NovelIdentifier>/epub/` — built volumes.
- A run resumes at `LastChapterUrl`, checks the page really is that chapter, then clicks Next. `Loop` = max NEW chapters per run. Chapter numbers come from the title ("Chapter 501"), falling back to previous + 1 with a warning. A chapter with less visible text than `MinChapterTextLength` (default 500; 0 = off) stops the run instead of being saved.
- Volumes are 100 chapters, titled by the full range even when partly filled (`Name (501 - 600)`), so re-uploading replaces the same Calibre book. Description says how full it is; series = novel name, series index = volume number.
- Only volumes that got new chapters are rebuilt. `build` rebuilds all of them, and re-applies the invisible-character filter to already-saved chapters.
- Novels with `UploadToCalibre = true` queue each rebuilt volume in `PendingUploads` and upload it at the end of the run (add or replace; the script refuses uploads that would duplicate a same-title book). Failed uploads stay queued and are retried on the next run or with `upload <NovelIdentifier>`. So **running the scraper also writes to Calibre** for those novels.

## Running the scraper
- Ask before running the app. It launches real Chrome and hits live sites; full runs can be 1000+ requests.
- To verify a change, run a single novel with `RunFirstChapterOnly = true`. No full loops unless asked.
- Don't toggle `IsEnabled` on novels without asking; which novels are active is the user's call.
- Don't add or tune site-protection bypasses (FlareSolverr, undetected-driver settings, CAPTCHA handling) unless asked.
- Keep the throttling: after Next, `ChapterWait` polls until a different chapter has loaded (title + body fingerprint, stable for two reads, 30s timeout), then a random 1.5-3s politeness pause between chapters (user-approved 2026-12-06; was a fixed 5s + 2s). Don't shorten or remove the pause without asking.

## Code & config
- `config/novels.json` and `config/sites.json` are user data: add/edit entries when asked, never delete or "clean up" existing ones (including disabled novels, the blank template entry and `Notes`). When a stock site profile changes, set its `Version` to that day's date (yyyyMMdd) so Custom overrides made against the old one get flagged. Don't edit the frozen copies in `WebScrape.Tests/Legacy/` (they only back the migration tests).
- Long-term plan in `ROADMAP.md` (spikes S1-S3 first, then JSON configs with per-site override toggle, commands, Blazor UI, Docker on Unraid). Don't start it unless asked, but avoid changes that make it harder.
- Decisions are recorded in `docs/adr/` (one file each, with status). Check there before revisiting one (e.g. ImageSharp, forking lightnovel-crawler, self-hosted runners). A changed decision gets a new ADR that supersedes the old one; spike results go into the ADR they belong to.
- .NET 10 (upgraded from 7 on 2026-11-15, user-approved), C#, nullable enabled. No Windows-only code: covers use SkiaSharp (MIT) with `SkiaSharp.NativeAssets.Linux.NoDependencies` (2026-12-06, replaced System.Drawing). Keep it cross-platform. Don't switch to ImageSharp 3.2+/4.x: Release builds (CI, Docker) need a paid-tier Six Labors license key. No framework changes or new NuGet packages without asking.
- ChromeDriver is not pinned: `Program.cs` calls `ChromeDriverInstaller().Auto()` (from Selenium.UndetectedChromeDriver) once at startup to fetch the driver matching installed Chrome. Don't re-add the `Selenium.WebDriver.ChromeDriver` package. Enabled novels run in parallel threads, each with its own copy of that driver (`ChromeDriverCopies`): the undetected driver patches the file it's given, so never pass the shared driver path to two novels.
- Keep `dotnet build WebScrape.sln` and `dotnet test WebScrape.sln` passing. `WebScrape.Tests` (xUnit) covers the offline logic: chapter-number parsing, HTML cleanup/XML validity, title normalization, site profiles and config sanity, volume ranges, and `ChapterWait` (fake page + fake clock, no browser). Add a test when fixing a bug in that logic. GitHub Actions (`.github/workflows/tests.yml`) runs the same build + tests on pull requests into master, on pushes to master (after merges), and on demand, on ubuntu-latest. Its `test` job is a required status check: `master` is protected by a ruleset (PR required, `test` must pass, no force-push/delete; the user merges), so never push to `master` directly, and don't add path filters that could skip the check. The repo is public (since 2026-12-06), so standard runners are free, but don't change triggers or runners without asking. Keep the tests offline (no Chrome, web, or Calibre) so they run on Linux.
- Don't touch `bin/`, `obj/`, `.vs/`, or generated output (`novels/`, old timestamped folders, `.epub` files), except through the app's own commands. Never hand-edit `state.json`.

## Calibre server (allowlist only)
- The only allowed writes to Calibre are uploads via `scripts/calibre-upload.ps1`: run directly (dry run first), or by the app's auto-upload, which calls the same script. Read-only `calibredb` lookups (`list`, `search`, `show_metadata`, `list_categories`) are fine. See `.claude/skills/calibre/SKILL.md`.
- Never delete books, remove formats, edit metadata, or call the Content Server's `/cdb/` API directly. These are blocked in `.claude/settings.json`; don't work around the block. Anything beyond upload needs the user's explicit approval for that specific action.
- Never write to the desktop's local Calibre library (it's a one-way Syncthing copy of the server).

## Workflow
- `TODO.md` is the task list. Keep it updated as tasks are done or discovered.
- Small, targeted changes; explain what changed and why.
- Don't commit or push unless asked. `git` works through the Bash tool (it isn't on PowerShell's PATH); the user also uses Fork.

## Content cleaning
`Novel.CleanBodyScript` removes elements hidden on the live page (anti-scraping junk text, aria-hidden, display:none, sr-only clipping), script/style tags, and `ExcludedSelectors`. `StripInvisibleChars` removes invisible watermark characters: zero-width chars, soft hyphens, and variation selectors (U+FE00-FE0F, U+E0000-E01EF). `CleanChapterHtml` (used on save and on EPUB build) runs that and also makes the HTML valid XML: `&nbsp;` becomes `&#160;` and void elements are self-closed (`<br>` to `<br />`). Chrome's innerHTML writes both the HTML way, which strict XML parsers (Edge on .xhtml, Kobo's .epub renderer) reject. Fenrirealm hides more junk than real text (~125k junk chars vs ~30k real per chapter), so hidden-text volume alone is not a sign of a problem. It also embeds a binary watermark of U+E0100-E0102 characters (~4,500 per chapter) that browsers don't draw but Kobo e-readers show as boxes. When checking EPUBs, scan for any private-use or astral (surrogate-pair) characters, not just known ones.

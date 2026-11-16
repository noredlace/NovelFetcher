# CLAUDE.md

Novel web scraper: walks a novel site chapter by chapter with undetected Chrome (Selenium), saves each chapter as `.xhtml`, and builds an EPUB. See README.md for goals (EPUB generation, Calibre upload are WIP).

- `WebScrape/NovelSiteCollection.cs` — hardcoded novel configs (URL, XPaths, loop count, flags)
- `WebScrape/NovelSite.cs` — `ScrapeWebNovel()` does the scraping and EPUB export
- `WebScrape/Program.cs` — one thread per enabled novel

## Running the scraper
- Ask before running the app. It launches real Chrome and hits live sites; full runs can be 1000+ requests.
- To verify a change, run a single novel with `RunFirstChapterOnly = true`. No full loops unless asked.
- Don't toggle `IsEnabled` on novels without asking; which novels are active is the user's call.
- Don't add or tune site-protection bypasses (FlareSolverr, undetected-driver settings, CAPTCHA handling) unless asked.
- Keep the existing throttling delays (5s before / 2s after each chapter) unless a change is approved.

## Code & config
- `NovelSiteCollection.cs` is user data: add/edit entries when asked, never delete or "clean up" existing ones (including commented-out URLs).
- Long-term goal (not current focus): move novel configs out of code into JSON (e.g. `novel.json`) so updating a novel doesn't require a commit. Don't start this unless asked, but avoid changes that make it harder.
- Long-term goal (not current focus): auto-upload finished EPUBs to the user's local, self-hosted Calibre server. When this is built, keep server URL/credentials out of source code (config or environment variables, never committed).
- .NET 7, C#, nullable enabled. No framework upgrades or new NuGet packages without asking.
- ChromeDriver is not pinned: `Program.cs` calls `ChromeDriverInstaller().Auto()` (from Selenium.UndetectedChromeDriver) once at startup to fetch the driver matching installed Chrome. Don't re-add the `Selenium.WebDriver.ChromeDriver` package.
- Keep `dotnet build WebScrape.sln` passing. There are no tests yet.
- Don't touch `bin/`, `obj/`, `.vs/`, or generated output (timestamped folders, `.epub` files).

## Calibre server (allowlist only)
- The only allowed writes to Calibre are uploads via `scripts/calibre-upload.ps1` (dry run first). Read-only `calibredb` lookups (`list`, `search`, `show_metadata`, `list_categories`) are fine. See `.claude/skills/calibre/SKILL.md`.
- Never delete books, remove formats, edit metadata, or call the Content Server's `/cdb/` API directly. These are blocked in `.claude/settings.json`; don't work around the block. Anything beyond upload needs the user's explicit approval for that specific action.
- Never write to the desktop's local Calibre library (it's a one-way Syncthing copy of the server).

## Workflow
- `TODO.md` is the task list (Calibre upload, 100-chapter buckets, small fixes). Keep it updated as tasks are done or discovered.
- Small, targeted changes; explain what changed and why.
- Don't commit or push unless asked. `git` is not on PATH in the shell; the user manages git via Fork.

## Known issues (not yet fixed)
- `CSS != null` is always true (`CSS` defaults to `""`).
- All threads write the same `style.css` in the working directory, which can collide during parallel runs.
- Generated `.xhtml` puts `<h1>` inside `<head>` (EPUB sections are unaffected).

## Content cleaning
`NovelSite.CleanBodyScript` removes elements hidden on the live page (anti-scraping junk text, aria-hidden, display:none, sr-only clipping), script/style tags, and `ExcludedSelectors`; `StripInvisibleChars` removes zero-width watermark characters. The same cleaned HTML goes to both the `.xhtml` files and the EPUB. Fenrirealm hides more junk than real text (~125k junk chars vs ~30k real per chapter), so hidden-text volume alone is not a sign of a problem.

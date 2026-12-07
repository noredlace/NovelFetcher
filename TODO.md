# TODO

## Next up

- Nothing queued.

## Later
- Maybe move the other repeated configs into profiles too (lightnovelworld x3, wetriedtls/reaperscans x3, woopread/novelmx). Those sites may have changed since, so check them when one is next used.
- Fenrirealm puts chapters after a certain point behind a login: Absolute Regression's Next on 882 went to `/auth/login` (2026-11-15). The run stopped cleanly and saved everything up to 882. Maybe log a clearer "login required" message when the URL is `/auth/login`. Logging in or getting around the wall is a site-access decision for the user, so don't add it unless asked.
- Maybe: a read-only `-Find` option on the upload script, since direct `calibredb` lookups need the login Claude can't read.
- The upload script's duplicate refusal hasn't been triggered for real (testing it risks creating a duplicate Claude can't delete).
- Move novel configs out of `NovelCollection.cs` into JSON (e.g. `novel.json`) so updating a novel doesn't need a commit.

## To check during upcoming runs
- GitHub Actions test workflow hasn't run on GitHub yet. It runs on PRs into master (Linux runner), so the first PR from v261206 is its first real run; Linux wasn't verified locally (Docker Desktop off, WSL has no .NET).
- New chapter waits: tested live on jadescrolls only (single chapter, resume + Next). Not yet run on fenrirealm (content swapped in place, heavy hidden junk) or over a multi-chapter run, so the politeness pause between chapters hasn't run live yet.
- Magic Academy's Genius Blinker (jadescrolls): chapters 1-14 scraped; a 10-chapter run (5-14) took 29s with no duplicates and valid XML. Set to full runs (Loop 1000, no upload). Chapters 1-3 on disk still have `&nbsp;` (saved before the fix; the EPUB is cleaned at build). Still to check: whether chapter numbers restart in each of the site's volumes, and that `LockedSelector` stops the run at the first paid chapter (not tested on a live locked chapter yet).
- The "up to date" path (Next disabled or missing on the newest chapter) hasn't been hit on a live site yet.
- The low-visible-text warning (`keptTextLength < 500`) hasn't been triggered yet.

## Done
- 2026-12-06: Dropped the generated volume covers (user doesn't use them): removed `CoverGenerator.cs`, the System.Drawing.Common package, and the Windows-only checks that existed for it. EPUBs build without a cover image. Already-uploaded Calibre books keep the cover Calibre stored for them.
- 2026-12-06: Added `WebScrape.Tests` (xUnit, user-approved packages: xunit, xunit.runner.visualstudio, Microsoft.NET.Test.Sdk). 46 tests, all offline. Checked that they catch regressions by breaking the chapter-change check and the `&nbsp;` fix on purpose (5 failures), then restoring.
- 2026-12-06: Faster chapter waits. `ChapterWait` replaces the fixed 5s/2s sleeps: after Next it polls (250ms) until the title and a whole-body fingerprint both differ from the previous chapter and read the same twice in a row, then a random 1.5-3s pause before the next click. Outcomes: Ready / Unchanged (Next did nothing: up to date) / Missing (title or body never appeared: stop). A new chapter whose number doesn't go up now stops the run instead of being treated as the end (protects against per-volume numbering). Live test: resume at 3 + Next to 4 took 6s total including Chrome start.
- 2026-12-06: Chapters are now valid XML. Chrome's innerHTML writes `&nbsp;` and unclosed `<br>`, which strict XML parsers reject (Edge on .xhtml, Kobo's .epub renderer, epubcheck). `Novel.CleanChapterHtml` (on save and on build) turns `&nbsp;` into `&#160;` and self-closes void elements, and the EPUB build warns about any chapter that still isn't valid XML. Simulated on all 1,554 saved chapters: 0 left invalid. Only the Genius Blinker EPUB was rebuilt; the others (and their Calibre copies) still have the old markup until they're rebuilt (`build <NovelIdentifier>`). User said re-uploading the old ones isn't needed.
- 2026-12-06: Renamed `NovelSite` to `Novel` and `NovelSiteCollection` to `NovelCollection` (files too).
- 2026-12-06: Site profiles. `SiteProfile.cs` holds shared XPaths/selectors per site (`Site.Fenrirealm`, `Site.JadeScrolls`); the 3 fenrirealm novels and Genius Blinker now just set `Site`. Tested with a Genius Blinker single-chapter run (chapter 3). Fenrirealm novels weren't re-run; their values were moved unchanged.
- 2026-12-06: Added Magic Academy's Genius Blinker (jadescrolls.com, client-rendered Next.js site). New `LockedSelector` setting stops a run before saving a paywalled chapter, new `Summary` setting goes into each EPUB's description, and multi-line titles are collapsed to one line. Single-chapter test: the prologue ("Chapter 1 Prologue") saved with ~8.9k chars and no hidden or private-use characters. Upload is off for now.
- 2026-11-15: Auto-upload. Novels with `UploadToCalibre = true` upload the volumes that changed at the end of each run, through `scripts/calibre-upload.ps1`. Failed uploads stay queued in `state.json` and are retried. The script now passes series/series index explicitly and refuses uploads that would create a duplicate. Tested with Absolute Regression: chapter 1 first (book 354), then a full run to 882 (the newest chapter without a login). Volume 1 replaced 354 and volumes 2-9 were added as 355-362, all with no leftover hidden characters. Genius Warrior volumes 1-6 were uploaded manually earlier (book ids 348-353).
- 2026-11-15: Progress tracking + 100-chapter volumes. Chapters live in `novels/<NovelIdentifier>/`, runs resume from `state.json` and fetch only new chapters, and only changed volumes are rebuilt. Volumes have a generated cover, a description saying how full they are, and Calibre series metadata. The existing 500 Genius Warrior chapters were imported, and a live test resumed at 500 and fetched 501.
- 2026-11-15: Upgraded to .NET 10. System.Drawing.Common 10 doesn't work on .NET 7, which broke cover drawing.
- 2026-11-15: Fenrirealm's variation-selector watermark (U+E0100-E0102, in every chapter; shown as boxes on Kobo) is now stripped, including from already-saved chapters at build time.
- 2026-11-15: Fixed the shared `style.css` collision and the always-true `CSS != null` check (CSS is now added per EPUB in memory), and `<h1>` inside `<head>` (chapter files now have a proper `<title>`).
- 2026-11-15: Calibre upload script + guardrails. `scripts/calibre-upload.ps1` (dry run, explicit title/author, add or replace, duplicate warning), login in git-ignored `config/calibre.json`, and every other Calibre write blocked in `.claude/settings.json`. Details in `.claude/skills/calibre/SKILL.md`.
- Calibre server: Docker on Unraid at `192.168.50.240`. Content Server on `9081` (uploads), GUI on `9080`/`9181`. Library `books`. The desktop's local library is a one-way Syncthing copy, so never write to it.

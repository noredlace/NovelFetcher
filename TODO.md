# TODO

## Next up

### Auto-upload changed volumes to Calibre
After a run, upload only the volumes that got new chapters, using the same logic as `scripts/calibre-upload.ps1` (dry-run check first, warn instead of creating duplicates).
- Pass series and series index explicitly when uploading (`calibredb add -s / -S`), in case Calibre doesn't pick them up from the EPUB metadata. Check after the first upload that the series grouping shows in Calibre.
- First upload of volumes 1-5 replaces the old single `(1 - 500)` book (book id 347). The user deletes 347 in Calibre themselves; Claude can't delete books.
- Maybe: a read-only `-Find` option on the script, since direct `calibredb` lookups need the login Claude can't read.

### Faster chapter waits
The fixed waits (5s before reading, 2s after saving) add ~1 hour to a 500-chapter run. Less urgent now that runs only fetch new chapters.
- The 5s wait also prevents duplicates: fenrirealm swaps chapter content in place, so right after clicking Next the old chapter is still on the page.
- Replace it with a real wait: note the current chapter (URL / `data-chapter-id` / title), click Next, wait until it changes and `document.readyState` is `complete`.
- Keep a short randomized politeness delay (e.g. 1.5–3s) between chapters; don't drop to zero (rate-limit / block risk).
- User approved revisiting the delays (2026-11-15); confirm the final numbers before changing them.

## Later
- Move novel configs out of `NovelSiteCollection.cs` into JSON (e.g. `novel.json`) so updating a novel doesn't need a commit.
- Cover drawing uses System.Drawing (Windows-only). If the scraper ever runs on Unraid/Docker/Linux, it needs a cross-platform image library (new package; ask first).

## To check during upcoming runs
- The "up to date" path (Next disabled or missing on the newest chapter) hasn't been hit on a live site yet.
- The low-visible-text warning (`keptTextLength < 500`) hasn't been triggered yet.

## Done
- 2026-11-15: Progress tracking + 100-chapter volumes. Chapters live in `novels/<NovelIdentifier>/`, runs resume from `state.json` and fetch only new chapters, and only changed volumes are rebuilt. Volumes have a generated cover, a description saying how full they are, and Calibre series metadata. The existing 500 Genius Warrior chapters were imported, and a live test resumed at 500 and fetched 501.
- 2026-11-15: Upgraded to .NET 10. System.Drawing.Common 10 doesn't work on .NET 7, which broke cover drawing.
- 2026-11-15: Fenrirealm's variation-selector watermark (U+E0100-E0102, in every chapter; shown as boxes on Kobo) is now stripped, including from already-saved chapters at build time.
- 2026-11-15: Fixed the shared `style.css` collision and the always-true `CSS != null` check (CSS is now added per EPUB in memory), and `<h1>` inside `<head>` (chapter files now have a proper `<title>`).
- 2026-11-15: Calibre upload script + guardrails. `scripts/calibre-upload.ps1` (dry run, explicit title/author, add or replace, duplicate warning), login in git-ignored `config/calibre.json`, and every other Calibre write blocked in `.claude/settings.json`. Details in `.claude/skills/calibre/SKILL.md`.
- Calibre server: Docker on Unraid at `192.168.50.240`. Content Server on `9081` (uploads), GUI on `9080`/`9181`. Library `books`. The desktop's local library is a one-way Syncthing copy, so never write to it.

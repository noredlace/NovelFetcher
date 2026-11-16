# TODO

## Next up

### Track progress per novel (incremental scraping)
Goal: getting chapters 251–260 shouldn't mean re-scraping 1–250.
- Store chapters in one permanent folder per novel (e.g. `novels/<NovelIdentifier>/chapters/00201.xhtml`) instead of a new timestamped folder per run.
- Keep a progress file per novel (e.g. `novels/<NovelIdentifier>/state.json`): last chapter number, last chapter URL, last updated time.
- A run resumes from the last chapter URL, clicks Next, and scrapes only new chapters until there's no Next button.
- Rebuild only the buckets that changed, from the saved chapter files (see buckets below), and upload only those.
- Keep config (what to scrape, in code or JSON later) separate from progress (written by the app). Add `novels/` to `.gitignore`.
- Decide on chapter numbering: the counter from `StartingChapterNumber` drifts if a site has side stories or skipped numbers; parsing the number from the chapter title is more reliable.
- Import the existing 500-chapter Genius Warrior run's `.xhtml` files so tracking starts at chapter 500.

### Faster chapter waits
The fixed waits (5s before reading, 2s after saving) add ~1 hour to a 500-chapter run.
- The 5s wait also prevents duplicates: fenrirealm swaps chapter content in place, so right after clicking Next the old chapter is still on the page.
- Replace it with a real wait: note the current chapter (URL / `data-chapter-id` / title), click Next, wait until it changes and `document.readyState` is `complete`.
- Keep a short randomized politeness delay (e.g. 1.5–3s) between chapters; don't drop to zero (rate-limit / block risk).
- Estimated: ~3s per chapter instead of ~7–8s (500 chapters ≈ 25 min instead of ≈ 60 min).
- User approved revisiting the delays (2026-11-15); confirm the final numbers before changing them.

### Calibre auto-upload
Upload finished EPUBs to the self-hosted Calibre server after each run.

What we know (2026-11-15):
- Calibre runs in Docker on Unraid at `192.168.50.240` (linuxserver image).
  - `9080` = Calibre GUI in the browser (HTTP), `9181` = same over HTTPS
  - `9081` = Content Server (container port 8081): **this is the one uploads use**
- Content Server is enabled and set to start automatically; no login required right now.
- Libraries: `books` (default, ~298 books, the real library) and `Calibre_Library` (1 book). Upload target is likely `books`; confirm.
- Read access works: `calibredb list --with-library "http://192.168.50.240:9081/#books"`
- The desktop's Calibre library is a one-way Syncthing copy from the server, so **never write to the local library**; always upload to the server.
- `calibredb` is installed on the desktop at `D:\Calibre\calibredb.exe` (calibre 9.3.1).

Done:
- `scripts/calibre-upload.ps1`: manual upload script (dry run, reads the title from the EPUB, add or replace via `--automerge overwrite`, password via stdin from `CALIBRE_PASSWORD`).
- Guardrails: `.claude/settings.json` blocks every other Calibre write (delete, metadata edits, direct `/cdb/` API calls); `.claude/skills/calibre/SKILL.md` documents the allowed actions. Both Bash and PowerShell blocks tested.
- Test upload of the 500-chapter EPUB (2026-11-15): the server answered **Forbidden**, because writes from another machine need a login.

- Login set up (Calibre user with write permission, stored in git-ignored `config/calibre.json`). The server needed a restart before "require username and password" took effect.
- First upload worked (2026-11-15): Genius Warrior (1 - 500) is book id 347 in `books`. A re-upload of the same title is detected and would replace its EPUB.

Plan:
1. Call the same upload logic automatically after EPUB export (after the buckets/tracking work).
2. Maybe: add a read-only `-Find` option to the script, since direct `calibredb` lookups now need the login.
4. Keep the server URL, library and username in config, not hardcoded (fits the JSON-config goal below).

### Split EPUBs into 100-chapter buckets
Instead of one big EPUB per run, write one EPUB per 100 chapters: `(1 - 100)`, `(101 - 200)`, ...
- Bucket boundaries should follow chapter numbers (based on `StartingChapterNumber`), not run order, so the same bucket always gets the same title.
- Stable titles make Calibre's replace-on-upload work: re-scraping a bucket replaces that book instead of adding a duplicate.
- Decide what to do with a partial last bucket (e.g. chapters 401–437): probably name it by its actual range and replace it once the bucket fills.

## Later
- Move novel configs out of `NovelSiteCollection.cs` into JSON (e.g. `novel.json`) so updating a novel doesn't need a commit.

## Small fixes
- The low-visible-text warning (`keptTextLength < 500`) hasn't been exercised in a run yet; check it during the next run.
- `CSS != null` is always true (`CSS` defaults to `""`).
- All threads write the same `style.css` in the working directory, so parallel runs can collide.
- Generated `.xhtml` puts `<h1>` inside `<head>`.

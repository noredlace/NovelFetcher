# 0010: SQLite for the local config, the Calibre connection and run results

Status: Accepted (2026-12-07)
Date: 2026-12-07

Supersedes the storage parts of [0003](0003-site-profiles-with-overrides.md) (overrides in
`novels/site-overrides.json`) and [0009](0009-run-service.md) ("Storage: JSON now, SQLite later").

## Context

[0009](0009-run-service.md) kept local data in JSON files until the web UI could edit it. It can now: novels (add/edit),
your own sites, Default/Custom overrides of stock sites, and settings (daily schedule) all have pages, so nothing
needs hand-editing anymore. What's left on JSON:

- `config/novels.json` in the repo holds my real novel list, and the UI layers edits on top in `novels/novels.json`.
  Two places for one list, and a local copy silently freezes a stock entry.
- `novels/sites.json`, `novels/site-overrides.json`, `novels/settings.json`, and a `last-run.json` per novel.
- The Calibre connection is only in `config/calibre.json` (password in plain text) or environment variables. The
  container (phase 4) has no repo `config/` folder, and there's no way to set it from the UI.

Phase 4 puts the app on Unraid with one mounted `/data` folder, so this is the moment to settle the format: one
database file there instead of a set of JSON files, before anything is deployed.

## Options

- **Stay on JSON files.** Works, readable, but several files with their own write/backup logic, two places for the
  novel list, and the Calibre connection still can't be set from the UI.
- **SQLite with Microsoft.Data.Sqlite (chosen).** One file, transactions, safe with the CLI and the UI open at the
  same time (WAL mode). Microsoft's small ADO.NET driver (MIT), hand-written SQL for a handful of tables. Native
  SQLite comes bundled for Windows and Linux (x64/arm64), so tests and the container need nothing extra.
- **SQLite with EF Core.** Migrations and LINQ, but a much bigger dependency for six small tables.

## Decision

SQLite in the data folder: `novels/webscrape.db` (`/data/webscrape.db` in the container), through
Microsoft.Data.Sqlite (user-approved new package, 2026-12-07).

**What moves in:**

| Data | Today | Then |
|---|---|---|
| Novel list | `config/novels.json` (stock) + `novels/novels.json` (local) | `novels` table, the only list |
| Your own sites | `novels/sites.json` | `sites` table |
| Overrides of stock sites | `novels/site-overrides.json` | `site_overrides` table |
| Settings (daily schedule) | `novels/settings.json` | `settings` table |
| Calibre connection | `config/calibre.json` / env vars | `calibre_settings` table (password encrypted); env vars still win |
| Last result per novel | `novels/<id>/last-run.json` | `run_results` table |

**What stays files:** each novel's progress (`state.json`, saved after every chapter; crash-safe and easy to inspect),
chapters, EPUBs and the per-job logs. The stock site profiles stay `config/sites.json` in the repo, so site fixes
ship with app updates; the database only holds your own sites and overrides.

**Novel list: the database is the only list, seeded once.** On first start (empty database) it's filled from
`config/novels.json` plus `novels/novels.json` (same layering as today). After that the database is the list; the
repo file is just the starter set for a fresh install and is no longer read. Changing it in a PR doesn't change an
existing install.

**Rows hold the entry as JSON** (same shape as today's files) under a key column: a novel is `(id, sort, json)`, a site
`(name, json)`. Adding a field to `Novel` or `SiteProfile` needs no schema change, the strict config reader still
catches typos, and the import is a straight copy. A `meta` table records the schema version for later changes.

**One-time import, then the files are left alone.** The first start imports the local files above (and the Calibre
connection from `config/calibre.json` if it exists, read by the app) and logs what it imported. The old files are
not deleted or changed; they're just no longer read, and the log says so. Re-running the import never overwrites
the database.

**Stock site profiles keep coming with updates.** They're never copied into the database: every start reads
`config/sites.json` from the app, so a fixed profile arrives with the next image. When a site changes before that,
the fix is a Custom override (Sites page: change the broken field, Test, Save), used right away; once the stock
profile is updated (new `Version` date), the override is flagged "stock changed since: try Default". The database
only ever holds deliberate changes, never a stale copy of a stock profile.

**A site of yours that later ships as a stock site becomes an override.** If your own site has the same name as a
stock site (one added in an update, e.g. after promoting yours), the app doesn't refuse to start: your site is moved
to a Custom override of the stock one (unless you already have an override for it, which then wins and your site is
dropped with a warning), keeps working as before, and is flagged so you can try Default.

**Calibre password: encrypted with ASP.NET Data Protection** (part of the framework, no new package), keys in the
data folder next to the database (`novels/keys/`). The UI field is write-only: it shows whether a password is set,
never the password. Environment variables (`CALIBRE_*`) still win over the database, so the Unraid template can
hold the login instead. Honest limit: the keys sit next to the database, so anyone with the whole data folder can
decrypt it; the point is that the password isn't readable in the database file, in copies of it, or by Claude.

**Calibre is optional** (added the same day): a switch next to the connection (stored with the settings) turns
uploads off everywhere, so the app works as a plain EPUB maker; the novels' own upload setting is kept for when it's
turned back on, and the built EPUBs can be downloaded from the browser. It's off on a fresh install and on after
importing an old Calibre config (Calibre was in use).

**Backups:** on startup the app copies the database to `webscrape.db.bak` with SQLite's backup API (a consistent copy
even while open), replacing the `.bak` files each JSON save made.

## Consequences

- One file to back up and mount. On Unraid it must sit on a cache/appdata path (`/mnt/cache/appdata/...`), not a
  `/mnt/user` share: SQLite's file locking is unreliable there.
- No more hand-editing: the UI (or the CLI) is the way to change things. `list` and the pages read the database.
  For a look inside, any SQLite viewer works (the JSON columns are readable).
- `config/novels.json` stops being "my list" after the import. New stock novels in it only reach fresh installs.
  The migration tests that compare it to the old C# list keep it honest as a starter set.
- Code: a small storage layer in Core (`AppDatabase`: open, schema, import, per-table stores) replaces
  `NovelCatalog`'s local layering, `NovelEditor`/`SiteEditor`/`AppSettings` file writes and `FileRunHistory`'s
  `last-run.json`; the pages and the CLI keep the same calls. Tests use a temp database file (offline, Linux too).
- Guardrails: the database and its keys hold the Calibre login. Claude must not read the `calibre_settings` table,
  the keys folder, or decrypt the password; commands naming them are denied in `.claude/settings.json`, and edits to
  the Calibre settings code ask first, as for `Calibredb.cs` today.

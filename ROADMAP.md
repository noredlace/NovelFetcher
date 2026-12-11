# Roadmap

What's planned next, in order. Scoped 2026-12-06, nothing started yet.

The plan is spikes first, then phases. The spikes answer the risky questions (mostly "does this work in Docker?")
before building a UI around the answer. Decisions and their reasons live in [docs/adr](docs/adr/README.md); this file
is just the plan.

## Goal

Run the scraper on Unraid with a small web UI: add a novel (first-chapter URL, name, author, summary, site), press Run
to catch it up, rebuild its EPUBs, upload to Calibre. Site layouts change often, so per-site selectors need to be easy
to override, and easy to switch back to the default once the default is fixed.

## Spikes

Throwaway code on `spike/...` branches, never merged. Each one is time-boxed and ends with its result written into the
ADR, pass or fail.

| Spike | Question | ADR | Time box |
|---|---|---|---|
| S1: Chrome in a container | Do jadescrolls and fenrirealm still let the scraper through when it runs in Docker on Unraid? | [0005](docs/adr/0005-run-in-docker-on-unraid.md) | 0.5-1 session |
| S2: Calibre from the container | Does `calibredb` in the image upload to the server, and how big does the image get? | [0006](docs/adr/0006-calibre-upload-from-container.md) | 0.5 session |
| S3 (optional): Blazor run page | Run/Stop and a live log over the current scraper | [0007](docs/adr/0007-blazor-ui-and-project-split.md) | 0.5 session |

S1 passed on 2026-12-06 (Chrome on Xvfb, both sites; details and follow-ups in ADR 0005). S2 passed on 2026-12-07
(calibredb in the image uploads to the server; image ~2.7 GB with Chrome and Calibre; see ADR 0006). S3 is optional.

## Phase 1: configs out of code, layered site profiles

Novels and site profiles were C# (`NovelCollection.cs`, `SiteProfile.cs`), so every change needed a rebuild and a
commit. Design in [0003](docs/adr/0003-site-profiles-with-overrides.md).

- ~~Split the solution into `WebScrape.Core`, `WebScrape.Web` and `WebScrape.Tests`~~ done 2026-12-07 (1a) ([0007](docs/adr/0007-blazor-ui-and-project-split.md)).
- ~~Site profiles and the novel list move to JSON~~ done 2026-12-07 (1d): stock `config/sites.json` (versioned) and
  `config/novels.json` in the repo; optional `novels/site-overrides.json` (Default/Custom, stale warning) and
  `novels/novels.json` (local additions/replacements) in the data folder. Every entry migrated, comments kept as
  `Notes`; migration tests compare against frozen copies of the old C#. Moving the stock novel list itself to the
  data folder later is just moving entries between the two files.
- ~~Scraper reports progress through a logger instead of writing to the console, so the UI can show it~~ done
  2026-12-07 (1b): `IScrapeLog` in Core, no logging package needed.
- ~~Move the Calibre upload from the PowerShell script into `WebScrape.Core` (C#, still calling `calibredb`), with tests~~
  done 2026-12-07 (1c) ([0006](docs/adr/0006-calibre-upload-from-container.md)): script deleted; adds `upload --dry-run`
  and `upload-file`.
- `state.json`, chapters and EPUBs don't change.

## Phase 2: commands

Done 2026-12-07.

- `run <NovelIdentifier> [--max N] [--no-upload]`: catch up one novel whether it's enabled or not; the options apply to
  that run only.
- `list`: each novel with enabled, site (and active override), chapters, last chapter, last run, upload, pending
  uploads.
- Existing: `build <id>` (rebuild EPUBs, no web requests), `upload <id>`.
- The UI's buttons call these, so they come first.

## Phase 3: web UI (Blazor)

[0007](docs/adr/0007-blazor-ui-and-project-split.md). Served by the app; PC and home network only, no login (remote
access via VPN). Plain Bootstrap.

- ~~3a, before any page: a run service in Core~~ done 2026-12-07 ([0009](docs/adr/0009-run-service.md)). One job (run, rebuild or
  upload) per novel at a time, Stop between chapters, a result for each run (up to date, stopped with the reason,
  failed), and a log file per run. The CLI moves onto it first.
- ~~3b: the web host and the first pages~~ done 2026-12-07: no arguments start the UI (`run --enabled` is the old
  default); Novels list with status and Run/Stop; a page per novel with run options, Rebuild, Upload pending, live
  log and past logs.
- ~~3c: add/edit novel~~ done 2026-12-07: a form for every novel setting, saved to the local `novels/novels.json`
  (a stock novel gets a local copy).
- ~~3d: sites~~ done 2026-12-07: Sites page (stock and your own sites, overrides, novels using each); add/edit your
  own sites (`novels/sites.json`, made in the UI); Default/Custom override of a stock site with the stock values shown
  beside yours. Test a chapter page with the form's settings (title, number, kept text, start/end, Next; saves
  nothing).
- ~~3e: settings~~ done 2026-12-07: the daily schedule (on/off + time, `novels/settings.json`), Calibre and folders
  shown read-only. Phase 3 done; editing the Calibre login in the UI is left for later (needs a decision).

- Novel list with status (idle / running / stopped with the reason, e.g. login wall or layout change), last run,
  next scheduled run; Run, Rebuild EPUBs and Upload pending buttons. Failed runs show here, no notifications.
- Add/edit novel: name, author, summary, first-chapter URL, site, Loop, Calibre upload toggle, schedule on/off.
- Settings page: Calibre server and login, the daily schedule time, data folder.
- Live run log with a Stop button (stops between chapters).
- Site profiles page: Default/Custom switch, custom vs default side by side, stale-override warning.
- Test URL: run a profile against one page and show the title, first paragraph and whether Next was found.
- "Start over" (delete a novel's chapters and progress, re-scrape) only behind a confirmation. It's destructive and
  can be 1000+ requests. Cleanup fixes don't need it; `build` re-cleans saved chapters.
- Calibre upload stays a per-novel setting plus an explicit button, so a run never writes to Calibre by surprise.
- One run per novel at a time.

## Before phase 4: SQLite for local data

~~Done 2026-12-07~~ ([0010](docs/adr/0010-sqlite-for-local-data.md)): novels, your sites, overrides, settings, the
Calibre connection (editable on the Settings page, password encrypted) and last results moved into
`novels/webscrape.db`; the first start imports the old JSON files. `config/novels.json` is now only the starter
list (trimmed to the six novels that work); stock site profiles stay in `config/sites.json` and keep arriving with
updates. Progress, chapters, EPUBs and logs stay files.

## Phase 4: Docker on Unraid

Depends on S1 and S2. [0005](docs/adr/0005-run-in-docker-on-unraid.md), [0006](docs/adr/0006-calibre-upload-from-container.md),
[0008](docs/adr/0008-image-publishing-and-updates.md).

- Image: app, Chrome on a virtual display (Xvfb), Calibre's `calibredb` (pinned version), no PowerShell: the upload
  script moves to C# first (ADR 0006). About 2.5-2.7 GB; split into a
  tools base image and an app layer.
- Baked in: code and default site profiles. Mounted `/data`: novel list, site overrides, Calibre settings, `novels/`.
- Workflow builds the image after a merge to master (tests must pass) and pushes `latest` and `sha-<commit>` to
  Docker Hub (ADR 0008; was ghcr.io).
- Unraid follows `latest` and updates with the Auto Update plugin or by hand.

Progress:
- 4a (2026-12-08): `docker/base/Dockerfile` (ASP.NET 10 runtime, Chrome 158 + Xvfb, calibredb 9.20 pinned, tini,
  tzdata; ~2 GB) and `Dockerfile` (the app, linux-x64 only, ~31 MB on top). `docker/entrypoint.sh` runs the app as
  PUID/PGID (default 99/100) with Xvfb next to it, the app as tini's child so `docker stop` shuts it down cleanly.
  Checked on Docker Desktop: fresh `/data` seeds the starter list, pages load, healthy, clean stop.
- 4b (2026-12-08): publishing to Docker Hub (`.github/workflows/docker.yml`, ADR 0008 changed from ghcr.io), Unraid
  template (`docker/unraid/novelfetcher.xml`) and guide (`docs/unraid.md`).

## Phase 5: schedule

- One daily time (set in Settings) catches up every novel with the schedule switched on, inside the app.
- Uploads follow each novel's `UploadToCalibre`, same as manual runs.
- A failed scheduled run shows on the Novels page with its reason and log. No notifications.
- Per-novel schedules: later, if needed.

~~Done 2026-12-08~~: `DailyScheduler` (Core) + `ScheduleTicker` (web host, every 15 s and after each job). Enabled =
scheduled; at most 2 runs at a time (manual ones count), the rest wait in line. Due only when the clock passes the time
while the app runs: no catch-up after a restart or a missed day (the user's call; Run is there for that). Results are
marked "scheduled"; the Novels page shows the next run and who's waiting.

## Later ideas

- Chapter viewer (the user's idea, 2026-12-08): on a novel's page, drill down from a volume to its chapters (number,
  title, size, when saved) and open one to read the saved, cleaned chapter as it goes into the EPUB, to review
  cleanup and spot bad saves. (Viewing done 2026-12-11; still to do:) Per chapter, "fetch again": re-scrape just that chapter's URL (a new job kind through
  RunService, live site, so a confirm step), replace the saved file, rebuild that volume and queue its upload.
  Maybe "fetch again from here" for a bad stretch.

## Open questions

- Stable releases (version tags, a stable image tag) or just `latest`? Can wait until it's running.

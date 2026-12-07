# Roadmap

Planned major changes, in order. Not started; scoped 2026-12-06. Each stage is useful on its own, and stages 1-3 work on the
desktop, so Docker isn't required until stage 4.

## Goal

Run the scraper on Unraid with a small web UI: add a novel (first-chapter URL, name, author, summary, site), press Run to
catch it up, rebuild its EPUBs, upload to Calibre. Site layouts change often, so per-site selectors must be easy to
override and easy to switch back to the default once the default is fixed.

## Decisions so far

- **Keep this codebase; don't fork lightnovel-crawler.** Its strength is hundreds of community sources, but only a handful
  of sites are used here, and the features that matter are ours: 100-chapter volumes that replace the same Calibre book,
  resume from `state.json`, fenrirealm hidden-text/watermark cleanup, paid-chapter stop, summary + series metadata.
  LNC's source files are still a handy reference for finding a site's selectors.
- **Overrides are per site only** (not per novel) in the UI.
- **Covers are cross-platform** (SkiaSharp + embedded fonts since 2026-12-06), so nothing ties the app to Windows.
- **The repo being private isn't for a secret**: no credentials are in it (`config/calibre.json` is git-ignored).
  A public image would still expose the code and site profiles; decide registry visibility in stage 4.

## Stage 1: configs out of code, with layered site profiles

Today novels and site profiles are C# (`NovelCollection.cs`, `SiteProfile.cs`), so every change needs a rebuild/commit.

- **Default site profiles** ship with the app (embedded JSON or code). Each has a version/date. Updating defaults = new release.
- **Site overrides** (user data, editable, mounted in Docker): per site, only the fields that differ from the default,
  e.g. just `NextButtonXPath`. Everything not overridden keeps following the default, including future fixes.
- **Per-site mode: Default or Custom.** Switching to Default keeps the override stored, so it can be flipped back
  without retyping. Effective profile = default, with the override's fields on top when mode is Custom.
- **Stale-override warning:** record the default's version when an override is made; when a newer default ships, flag
  "the default changed since this override was made, try Default?".
- **No automatic fallback** from Custom to Default when selectors find nothing: stop with a clear message instead
  (silent fallback hides breakage).
- **Novel list** moves to `novels.json` (user data, editable from the UI later). Migration must keep every existing
  `NovelCollection` entry, including disabled ones and the commented-out URLs (as a `Notes` field), with a test that
  the migrated list matches the old one.
- `state.json`, chapters and EPUBs are unchanged.

## Stage 2: commands

- `run <NovelIdentifier>`: catch up one novel regardless of `IsEnabled` ("run this novel").
- `list`: each novel with last chapter, last run, pending uploads, site + profile mode.
- Existing: `build <id>` (rebuild EPUBs from saved chapters, no web requests), `upload <id>`.
- The UI's buttons call these, so they come first.

## Stage 3: local web UI

ASP.NET Core (ships with .NET, no new NuGet packages), served by the app on localhost (LAN optional).

- Novel list with status; Run / Rebuild EPUBs / Upload pending buttons.
- Add/edit novel: name, author, summary, first-chapter URL, site dropdown, Loop, Calibre upload toggle.
- Live run log with a Stop button (the scrape loop stops cleanly between chapters; `state.json` already makes
  stopping/crashing safe).
- Site profiles page: Default/Custom toggle, side-by-side custom vs default, stale-override warning.
- **Test URL** button: run the effective profile against one page and preview the title, first paragraph and whether
  Next was found, so switching profiles is safe before a run.
- "Start over" (delete saved chapters/progress and re-scrape) only behind a confirmation: it's destructive and can be
  1000+ requests. Cleanup fixes don't need it (`build` re-cleans saved chapters).
- Calibre upload stays an explicit per-novel setting + "Upload pending" button, so a run never writes to Calibre by surprise.
- One run per novel at a time.
- Unknown sites still need selector work by hand; the Test button makes it faster, not automatic.

## Stage 4: Docker image on Unraid

- **Image:** the app + pinned Chrome + matching ChromeDriver (the startup auto-download is fragile in containers).
  Expect ~1-1.5 GB. Run Chrome normally on a virtual display (Xvfb) rather than headless; headless is easier for
  sites to detect, and fenrirealm-style protection is the main risk here.
- **Baked in:** code + default site profiles.
- **Mounted** (one data folder): `novels.json`, site overrides, Calibre settings, and `novels/` (chapters, `state.json`,
  EPUBs). Anything not mounted is lost when the container is updated.
- **Calibre upload without PowerShell.** Today `scripts/calibre-upload.ps1` shells out to `calibredb.exe`. Options:
  (a) install Calibre's CLI in the image (simple, big image); (b) C# talks to the Content Server directly. (b) uses the
  same `/cdb/` endpoints Claude is blocked from, so it needs an explicit decision on what the app may do (add/replace
  only, keep the duplicate-title refusal).
- **Registry:** GitHub Actions builds and pushes the image only on merge to master or a release tag (not every push;
  private-repo minutes are capped; Linux runner). Public Docker Hub works since nothing secret is in the code;
  private options are GitHub Container Registry or Docker Hub's one free private repo (Unraid pulls with a token).

## Stage 5: schedule

- "Catch up all enabled novels" on a timer (e.g. nightly) once it runs on Unraid. Uploads still follow each novel's setting.

## Open questions

- Public vs private image.
- Calibre in Docker: CLI in the image, or direct C# upload (and what it's allowed to do).
- UI reachable only on the Unraid box/LAN, or also from the phone?

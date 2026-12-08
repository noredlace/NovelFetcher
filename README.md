# Web Scraper for my Novels

Scrapes web novels chapter by chapter, keeps the chapters on disk, and builds them into 100-chapter EPUB volumes
that can be uploaded to my self-hosted Calibre server.

- Walks a novel with Chrome (Selenium + undetected ChromeDriver), clicking Next page by page
- Saves each chapter as a cleaned xhtml file and remembers where it stopped, so the next run only fetches new chapters
- Builds volumes of 100 chapters (`Name (1 - 100)`, `Name (101 - 200)`, ...) with a generated cover, summary and
  Calibre series info
- Uploads changed volumes to Calibre (optional, per novel)

## Requirements

- .NET 10 SDK
- Google Chrome (the matching ChromeDriver is downloaded at startup)
- For Calibre uploads: Calibre's `calibredb` and `config/calibre.json` (copy `config/calibre.example.json`
  and fill it in; the real file is git-ignored). The `CALIBRE_*` environment variables override it.

## Running it

```
dotnet run --project WebScrape.Web                                  # web UI on http://localhost:5080
dotnet run --project WebScrape.Web -- run --enabled                 # catch up every enabled novel
dotnet run --project WebScrape.Web -- run <Novel>                   # catch up one novel, enabled or not
dotnet run --project WebScrape.Web -- run <Novel> --max 10 --no-upload   # at most 10 new chapters, no Calibre
dotnet run --project WebScrape.Web -- list                          # every novel: enabled, site, chapters, last run, last result
dotnet run --project WebScrape.Web -- build <Novel>                 # rebuild all EPUBs from saved chapters (no web requests)
dotnet run --project WebScrape.Web -- upload <Novel> [--dry-run]    # retry Calibre uploads that failed
dotnet run --project WebScrape.Web -- upload-file <path.epub> --dry-run   # upload one EPUB (drop --dry-run to do it)
dotnet run --project WebScrape.Web -- import <Novel> <folder> <urlPattern>   # one-time import of an old output folder
```

`<Novel>` is the novel's `NovelIdentifier`. `--max` and `--no-upload` only change that one run; the novel list isn't
edited. Set `WEBSCRAPE_NOVELS_DIR` to use a different data folder (handy for a test run).

A run stops by itself at the newest chapter, at a paid/locked chapter, or if something looks wrong (missing title,
chapter numbers going backwards). Everything saved up to that point is kept.

## Web UI

Start it with no arguments and open http://localhost:5080. The Novels page lists every novel with its progress and
how its last run ended, with Run and Stop buttons. Each novel's page has the run options (max chapters, Calibre
upload on/off for that run), Rebuild EPUBs, uploading queued volumes, the built volumes with a Check (dry run)
and Upload button each (to re-upload any volume by hand, e.g. after a rebuild), a live log while a job runs, and the
logs of earlier runs. "Add novel" and each novel's Edit button open a form for the novel's settings; it saves to the local
`novels/novels.json` (see below), never to `config/novels.json`.

The Settings page holds the daily schedule (on/off and the time; the scheduler itself comes in phase 5) and shows
the Calibre settings and folders in use.

It has no login and is meant for this PC and the home network only. It listens on localhost unless told otherwise:
`serve --urls http://0.0.0.0:5080` makes it reachable from the network (for remote access, use a VPN, never port
forwarding). Closing it (Ctrl+C) stops running jobs after their chapter in progress.

## Adding a novel

The easiest way is the web UI's "Add novel" form. By hand: novels are listed in `config/novels.json`. For a site that already has a profile in `config/sites.json`
(Fenrirealm, JadeScrolls, AsuraScans) an entry only needs the basics:

```json
{
  "NovelIdentifier": "MagicAcademysGeniusBlinker",
  "NovelName": "Magic Academy's Genius Blinker",
  "Author": "Eunmilhi",
  "URL": "https://jadescrolls.com/novel/magic-academys-genius-blinker/prologue",
  "Site": "JadeScrolls",
  "IsEnabled": true,
  "RunFirstChapterOnly": true,
  "Loop": 1000,
  "UploadToCalibre": false,
  "Summary": "...",
  "Notes": ["anything worth remembering, e.g. old URLs"]
}
```

- `NovelIdentifier` is the folder name under `novels/`. `URL` is the first chapter. `RunFirstChapterOnly` is for
  testing with one chapter; `Loop` is the max new chapters per run.
- Misspelled field names are reported as errors instead of being ignored.
- `config/novels.json` is in the repo. For local changes that shouldn't be committed, put entries in
  `novels/novels.json`: same format, and an entry with the same `NovelIdentifier` replaces the stock one. This is
  the file the web UI's form writes (keeping the previous version as `novels.json.bak`); editing a stock novel there
  saves a full local copy of it.
  [`config/examples/`](config/examples/README.md) has samples to copy for both local files, with steps.
- A new site needs a profile: XPaths for the chapter title, the chapter text and the Next button. Add it on the web
  UI's Sites page ("Add site"), which saves it to `novels/sites.json` in the data folder (same format as
  `config/sites.json`; a name can't match a stock site). Stock sites in `config/sites.json` are added in the repo.
  Before saving, "Test a chapter page" on the same page opens one chapter in Chrome with the settings as typed and
  shows the title and chapter number it found, how much text it kept, how the text starts and ends, and whether it
  found Next. It saves nothing and doesn't click Next.
- If a site changes its layout before the stock profile is fixed, override just the broken fields (Sites page, or by
  hand in `novels/site-overrides.json`) and switch back to the stock profile later:

```json
{ "Fenrirealm": { "Mode": "Custom", "BasedOnVersion": 20261206, "NextButtonXPath": "//a[@rel='next']" } }
```

  `"Mode": "Default"` turns the override off but keeps it. A profile's `Version` is the date it last changed
  (yyyyMMdd); set `BasedOnVersion` to the stock `Version` you overrode. When the stock profile gets a later date, you
  get a warning to try Default again. Saving an override on the Sites page sets `BasedOnVersion` for you.

## Projects

- `WebScrape.Core`: the scraper, cleanup, storage, EPUB building, covers and Calibre upload
- `WebScrape.Web`: the program you run: the web UI, and the commands above
- `WebScrape.Tests`: offline tests

## Output

Everything goes in `novels/` at the repo root (git-ignored):

```
novels/<NovelIdentifier>/state.json        progress: last chapter, saved chapters, pending uploads
novels/<NovelIdentifier>/chapters/         00001.xhtml, 00002.xhtml, ...
novels/<NovelIdentifier>/epub/             the volumes
novels/<NovelIdentifier>/last-run.json     how the last run/build/upload ended (shown by `list`)
novels/<NovelIdentifier>/logs/             one log per run/build/upload, newest 20 kept
```

Ctrl+C during a run stops it after the chapter in progress has been saved (the upload is skipped, and the volumes
stay queued for next time). Press it again to quit at once.

## Tests

```
dotnet test WebScrape.sln
```

The tests are offline (no browser, no web, no Calibre). GitHub Actions runs them on every pull request and after each merge to `master`;
`master` only takes changes through a pull request with passing tests.

## Docs

- [ROADMAP.md](ROADMAP.md): what's planned next (spikes first, then a web UI and running it in Docker on Unraid)
- [docs/adr](docs/adr/README.md): decisions made along the way and why
- [TODO.md](TODO.md): smaller tasks and things to check

# NovelFetcher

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
- For Calibre uploads: Calibre's `calibredb`; the server and login are set on the Settings page (or with the
  `CALIBRE_*` environment variables, which win).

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

The Settings page holds the daily schedule: when it's on, every enabled novel is caught up once a day at that time,
two at a time (the rest wait their turn), with uploads following each novel's setting. Each novel has two limits:
a scheduled run saves at most its "scheduled run limit" (default 10) new chapters, a manual Run at most its "manual
run limit" (default 50); for a big catch-up, enter a larger number in the Run box for that run. It runs only while the app is
running; a day the app was stopped at that time is skipped (use Run instead). The Novels page shows the next run, and
scheduled results are marked "scheduled". The Settings page also shows
the Calibre settings and folders in use.

It has no login and is meant for this PC and the home network only. It listens on localhost unless told otherwise:
`serve --urls http://0.0.0.0:5080` makes it reachable from the network (for remote access, use a VPN, never port
forwarding). Closing it (Ctrl+C) stops running jobs after their chapter in progress.

## Adding a novel or a site

Everything is edited in the web UI and kept in the app's database (`novels/webscrape.db`, see
[ADR 0010](docs/adr/0010-sqlite-for-local-data.md)):

- **Novels:** "Add novel" on the Novels page, Edit on a novel's page. `NovelIdentifier` is the novel's folder under
  `novels/`; `URL` is the first chapter; the max new chapters per run, Calibre upload and enabled are settings there.
  `config/novels.json` in the repo is only the starter list: a fresh install imports it once, then the database is
  the list.
- **Sites:** a site profile says where a site's chapter title, chapter text and Next button are, so a novel on that
  site only needs its name and first chapter. Stock profiles (Fenrirealm, JadeScrolls, AsuraScans, PenguinSquad) are in
  `config/sites.json` in the repo and arrive with app updates. For a site the app doesn't know, use "Add site" on the
  Sites page. Before saving, "Test a chapter page" opens one chapter in Chrome with the settings as typed and shows
  the title and chapter number it found, how much text it kept, how the text starts and ends, and whether it found
  Next (it saves nothing and doesn't click Next).
- **When a site changes its layout:** on the Sites page, switch that site to Custom, fix just the broken field, Test,
  Save. Runs use it right away. Once the stock profile is fixed in an update (its `Version`, the date it last
  changed, gets newer), the page and the logs say "try Default"; switch back and your override is kept for later. If
  a site you made yourself later ships as a stock site, yours becomes a Custom override of it.
- **Calibre (optional):** the Settings page has an "Upload to Calibre" switch. Off (the default on a fresh install),
  nothing is ever uploaded and the upload buttons are hidden; each novel keeps its own upload setting for when it's
  turned on. Either way, each novel's page lets you download its EPUBs (one volume, or all as a .zip). The page also
  holds the server, library, login and the path to `calibredb`. The password is stored
  encrypted (keys in the data folder's `keys` folder) and never shown again. `CALIBRE_*` environment variables win
  over it (e.g. in Docker).

Upgrading from the JSON files: the first start imports `novels/novels.json`, `novels/sites.json`,
`novels/site-overrides.json`, `novels/settings.json`, each novel's `last-run.json` and the old Calibre config file,
logs what it imported, and leaves the files as they were (no longer read; delete them when you like).

## Docker (Unraid)

Setup on Unraid (template, paths, Calibre, moving from the PC, updates): [docs/unraid.md](docs/unraid.md). Images are
published to Docker Hub by `.github/workflows/docker.yml` after each merge.

The app runs in a container: the web UI on port 5080, everything that's yours in `/data` (the database, the
encryption keys, and each novel's progress, chapters, EPUBs and logs). Chrome runs on a virtual display inside it,
and Calibre's `calibredb` is included for the optional uploads.

```
docker build -t novelfetcher-base:local docker/base                                  # tools: Chrome, Xvfb, calibredb (~2 GB, rarely)
docker build --build-arg BASE_IMAGE=novelfetcher-base:local -t novelfetcher:local .    # the app on top (~31 MB)
docker run -d --name novelfetcher --shm-size=2g --stop-timeout 90 -p 5080:5080   -v /mnt/cache/appdata/novelfetcher:/data -e TZ=America/Chicago -e PUID=99 -e PGID=100 novelfetcher:local
```

- `--shm-size=2g`: Chrome needs more shared memory than Docker's default 64 MB.
- `--stop-timeout 90`: on stop or update, running jobs finish their chapter in progress first (up to a minute).
- `/data` on Unraid: a cache/appdata path (`/mnt/cache/appdata/...`), not a `/mnt/user` share; SQLite's file locks
  aren't reliable there.
- `PUID`/`PGID` (default 99/100, Unraid's nobody:users) own the files the app writes. `TZ` makes the daily run time
  local time.
- Calibre is off on a fresh install; turn it on and set the server on the Settings page, or pass the `CALIBRE_*`
  environment variables (they win).
- Moving from the PC: stop the app, copy the contents of the PC's `novels/` folder (without `keys/`) into the `/data` folder, start the container and enter the Calibre password again on the Settings page (Windows-made keys don't work on Linux). Details in [docs/unraid.md](docs/unraid.md).
  Don't run both against the same novels at once.

## Projects

- `WebScrape.Core`: the scraper, cleanup, storage, EPUB building, covers and Calibre upload
- `WebScrape.Web`: the program you run: the web UI, and the commands above
- `WebScrape.Tests`: offline tests

## Output

Everything goes in `novels/` at the repo root (git-ignored), or the folder in `WEBSCRAPE_NOVELS_DIR`:

```
novels/webscrape.db                        the database: novels, your sites and overrides, settings, Calibre, last results
novels/keys/                               encryption keys for the Calibre password (keep them with the database)
novels/<NovelIdentifier>/state.json        progress: last chapter, saved chapters, pending uploads
novels/<NovelIdentifier>/chapters/         00001.xhtml, 00002.xhtml, ...
novels/<NovelIdentifier>/epub/             the volumes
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

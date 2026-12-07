# 0005: Run the scraper in Docker on Unraid

Status: Accepted (Chrome on Xvfb; one confirmation run on Unraid still to do)
Date: 2026-12-06

## Context

The scraper runs on my desktop today. I'd like it on Unraid as a container so it can run on a schedule and have a
web UI I can reach from anywhere at home. The risky part isn't building the image, it's whether the sites still let
Chrome through when it runs inside a container. Fenrirealm in particular has bot protection.

## Options

- Keep it on the desktop: works today, no scheduling unless the PC is on.
- Docker with headless Chrome: simplest, but headless is easier for sites to detect.
- Docker with normal Chrome on a virtual display (Xvfb): closer to the desktop setup, bigger image.

## Decision

Run it in Docker with normal Chrome on a virtual display (Xvfb). Spike S1 passed on both sites without headless mode.

What the container looks like:
- Image: the app, Chrome from Google's apt repo, Xvfb. The app's ChromeDriver auto-download worked in the spike, so
  no pinned driver is needed. About 1.5 GB.
- Baked in: code and default site profiles.
- Mounted `/data`: novel list, site overrides, Calibre settings, and `novels/` (chapters, state, EPUBs).
  Anything not mounted is lost when the container updates.

## Spike S1: Chrome in a container

- Question: can the current scraper, unchanged apart from the container setup, scrape from jadescrolls and fenrirealm
  when it runs in Docker on Unraid?
- How: a throwaway Dockerfile on a `spike/docker-chrome` branch (not merged). Try Xvfb first, headless second.
  One chapter from Genius Blinker (jadescrolls) and one from a fenrirealm novel, with `RunFirstChapterOnly`.
- Time box: half a session to one session.
- Pass: both chapters save, the text is clean (no hidden junk, valid XML) and matches what the desktop gets.
- If it fails: record what blocked it. The plan becomes "UI on the desktop first, Docker later". Changing
  undetected-driver or bot-protection settings to get through needs a separate OK.

Result (2026-12-06): passed, in Docker Desktop on the PC (same home IP as Unraid).

| Site | Chapter | Mode | Result |
|---|---|---|---|
| jadescrolls | Genius Blinker prologue | Xvfb | pass, first try |
| fenrirealm | Absolute Regression ch. 1 | Xvfb | pass on the second try (see the spinner below) |

- Saved text is identical to what the desktop scraper saved for the same chapters. Valid XML, no hidden characters,
  fenrirealm's hidden junk removed as usual. Headless was never needed.
- Chrome 158 from Google's apt repo; the app's existing `ChromeDriverInstaller().Auto()` downloaded the matching
  driver on Linux, so nothing had to be pinned.
- Image (`webscrape-spike:s1`): 1.54 GB. Build ~1 minute, rebuilds seconds. One chapter per site took 7-8 s
  including Chrome start.
- Code: branch `spike/docker-chrome` (not merged). Dockerfile: .NET 10 SDK build stage, .NET 10 runtime stage plus
  `google-chrome-stable`, `xvfb`, `xauth`; runs as the image's `app` user; `WEBSCRAPE_NOVELS_DIR=/data`; entrypoint
  `xvfb-run -a dotnet WebScrape.dll`.

What the real version needs (found by the spike):
1. Run the container with `--init` (otherwise `xvfb-run` hangs waiting for Xvfb) and `--shm-size=2g` for Chrome.
2. Use the image's existing `app` user (UID 1000 is already taken).
3. Novels can't start Chrome at the same time: Program.cs runs one thread per novel, and on Linux both patch the same
   chromedriver file ("Text file busy"), which crashes the app. Needs a lock around driver creation or one driver
   copy per novel.
4. Fenrirealm first shows a "Verifying access..." spinner in the chapter area. `ChapterWait` took it as a loaded
   chapter and saved a 21-character stub. This affects the desktop too (fenrirealm hasn't run with the new waits
   yet; the old fixed sleep hid it). Fix before the next fenrirealm run: a per-site "not ready" marker in the site
   profile, with a test.
5. A nearly empty chapter (the low-text warning) should stop the run instead of being saved.

Follow-up: one run on Unraid itself to confirm, once there's a real image (phase 4).

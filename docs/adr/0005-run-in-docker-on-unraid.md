# 0005: Run the scraper in Docker on Unraid

Status: Proposed (needs spike S1)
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

Not decided. Leaning towards Docker with Chrome on Xvfb, if the spike shows the sites accept it.

What the container would look like if it goes ahead:
- Image: the app, a pinned Chrome and matching ChromeDriver (the startup auto-download is fragile in containers).
  Probably 1-1.5 GB.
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

Result: not run yet.

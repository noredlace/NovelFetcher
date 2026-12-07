# 0007: Blazor web UI, split into Core and Web projects

Status: Accepted (2026-12-07)
Date: 2026-12-06

## Context

I want to add a novel, press Run, watch it go, and rebuild or upload, without editing code. It has to work in Docker
on Unraid and from a browser on my network. Today everything is one console project, and the scraping code writes
straight to the console.

## Options

- Blazor (interactive server): all C#, ships with .NET, no JavaScript build. Live updates are built in, which suits a
  live run log and Run/Stop buttons. Needs a connection to the server, fine on a home network.
- Razor Pages + htmx: very light, server-rendered. Live logs and Stop need more wiring by hand.
- React/Vue/Svelte with a .NET API: a second toolchain (Node/npm) and a second build in Docker. Too much for this.
- Desktop app (WPF/Avalonia/MAUI): doesn't fit Docker.

## Decision

Blazor with interactive server rendering, and the solution split into:

```
WebScrape.Core    config, scraper, cleanup, store, EPUB, covers, Calibre upload
WebScrape.Web     the UI, background jobs, schedule; also keeps the CLI commands (no args = start the web server)
WebScrape.Tests   tests against Core
```

One executable and one Docker image. Bootstrap from the template to start with; a component library like
MudBlazor only if the plain look gets in the way (it's a new package, so ask first).

## Consequences

- Before the UI, the scraper has to stop writing to the console directly and report progress through a logger the
  UI can show, and novel settings need to be separate from the scraping code.
- One background service runs jobs, one run per novel at a time; Stop cancels between chapters (`state.json`
  already makes that safe).
- No database at first; JSON files in `/data`. SQLite if it ever needs run history or search.
- Home network only. Outside access would go through a reverse proxy with a login, or a VPN, never exposed directly.

Low risk, so no spike planned. If wanted: a throwaway page with Run/Stop and a live log over the current scraper.

## UI decisions (2026-12-07)

- Look: plain Bootstrap from the template. Revisit (e.g. MudBlazor, a new package) only if it feels too plain.
- Access: PC and home network only, no login in the app. Remote access goes through my VPN, never by exposing
  the app.
- Schedule: one daily time for all novels that have the schedule switched on. Per-novel schedules can come later.
- Failures (scheduled or manual): shown on the Novels page (status with the stop reason, link to the run log). No
  notifications for now.
- Scheduled runs upload to Calibre like manual runs: only for novels with `UploadToCalibre` on.

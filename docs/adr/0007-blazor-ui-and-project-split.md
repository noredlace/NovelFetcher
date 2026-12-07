# 0007: Blazor web UI, split into Core and Web projects

Status: Proposed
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

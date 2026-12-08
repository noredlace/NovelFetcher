# Architecture decisions

Short records of the bigger decisions on this project: what the options were, what was picked, and why. Check here
before reopening a decision. If a decision changes, write a new record that supersedes the old one instead of
editing it.

Status is one of: Proposed, Accepted, Rejected, Superseded. A Proposed record usually has a spike attached that
settles it.

| # | Decision | Status |
|---|---|---|
| [0001](0001-keep-own-codebase.md) | Keep this codebase instead of forking lightnovel-crawler | Accepted |
| [0002](0002-covers-with-skiasharp.md) | Draw covers with SkiaSharp and embedded fonts | Accepted |
| [0003](0003-site-profiles-with-overrides.md) | Per-site profiles with a Default/Custom override | Accepted |
| [0004](0004-public-repo-protected-master.md) | Public repo, master only through PRs with passing tests | Accepted |
| [0005](0005-run-in-docker-on-unraid.md) | Run the scraper in Docker on Unraid | Accepted (S1 passed) |
| [0006](0006-calibre-upload-from-container.md) | How to upload to Calibre from the container | Accepted (S2 passed; upload moved to C#) |
| [0007](0007-blazor-ui-and-project-split.md) | Blazor web UI, split into Core and Web projects | Accepted |
| [0008](0008-image-publishing-and-updates.md) | Publish images to Docker Hub, Unraid pulls updates | Accepted |
| [0009](0009-run-service.md) | One run service for the CLI, the UI and the schedule | Accepted |
| [0010](0010-sqlite-for-local-data.md) | SQLite for the local config, the Calibre connection and run results | Accepted |

New record: copy [template.md](template.md) to the next number.

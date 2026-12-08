# 0008: Publish images to Docker Hub, Unraid pulls updates

Status: Accepted (2026-12-08; registry changed from ghcr.io to Docker Hub, see below)
Date: 2026-12-06

## Context

If the app runs in Docker on Unraid, new versions need to get there without me building images by hand. Unraid
sits behind my router and shouldn't be reachable from GitHub.

## Options

Where the image lives:
- GitHub Container Registry (ghcr.io): signs in with the workflow's built-in token, no extra secret.
- Docker Hub: needs an access token stored as a repo secret. Otherwise the same.

How Unraid gets new versions:
- Unraid pulls: the Docker tab shows "update ready" (manual), or the Community Applications Auto Update plugin
  updates on a schedule.
- Watchtower: common, but the original project isn't actively maintained; would need a maintained fork.
- Self-hosted GitHub runner on Unraid that redeploys: instant, but on a public repo someone else's PR could run code
  on my server. Not doing this.

## Decision

- A workflow builds the image after a merge to `master`, only if the tests pass, and pushes it to
  `ghcr.io/noredlace/webscraper` as `latest` plus a `sha-<commit>` tag for rollbacks.
- Unraid follows `latest` and updates through the Auto Update plugin (or by hand).
- Releases are optional for later: publishing a GitHub Release would add version tags (`v1.3.0`, `v1`) and a stable
  tag to the image that was already built for that commit, not a rebuild.

## Change (2026-12-08): Docker Hub instead of ghcr.io

I already publish my other images to Docker Hub, so this one goes there too: one place to look, and Unraid's app
search finds Docker Hub images. The cost is two repository secrets (`DOCKER_USERNAME`, `DOCKER_PASSWORD`, a
Read & Write access token); the user name comes from the secret, so it isn't written in the repo.

Built as `.github/workflows/docker.yml`, triggered when the Tests workflow passes on master (`workflow_run`), monthly,
or by hand. Two images, because the tools are ~2 GB and the app ~31 MB:
- `<user>/novelfetcher-base` (ASP.NET runtime, Chrome + Xvfb, calibredb): rebuilt only when `docker/base/` changed, when
  it doesn't exist yet, monthly (new Chrome), or on request; tags `latest` and the date.
- `<user>/novelfetcher` (the app on it): every time; tags `latest` and `sha-<commit>`.
Unraid setup and the secrets: [docs/unraid.md](../unraid.md).

## Consequences

- Merge to master → image on ghcr.io within a few minutes → Unraid picks it up on its next check.
- A bad merge reaches Unraid unless I stop it; the `sha-` tags make rolling back a one-line change in the
  container settings. A stable channel fixes this if it becomes a problem.
- Secrets (Calibre login) live in the Unraid container settings, never in the image.

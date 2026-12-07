# 0001: Keep this codebase instead of forking lightnovel-crawler

Status: Accepted
Date: 2026-12-06

## Context

lightnovel-crawler (LNC) already does most of what this project does, has a web UI and runs in Docker. I use it,
but switching site profiles there means mounting files into the container and swapping them back and forth, which
is a pain. The question was whether to fork it instead of building the UI/Docker parts here.

## Options

- Fork LNC: hundreds of community-maintained sources, existing UI and Docker image. But it's a large Python codebase
  I don't control, and the parts I care about would all have to be ported into it.
- Keep this project: only a handful of sites, but everything works the way I want and I'm free to change it.

## Decision

Keep this codebase.

The features that matter to me are already here and don't exist in LNC: 100-chapter volumes that replace the same
Calibre book, resuming from `state.json`, fenrirealm's hidden-text and watermark cleanup, stopping at paid chapters,
summary and series metadata in the EPUBs.

## Consequences

- New sites need their own profile here. LNC's source files are still a good reference for a site's selectors.
- The UI, Docker image and scheduling have to be built here (see ROADMAP.md).

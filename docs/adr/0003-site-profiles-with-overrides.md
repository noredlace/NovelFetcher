# 0003: Per-site profiles with a Default/Custom override

Status: Accepted (built: part 1 on 2026-12-06, part 2 on 2026-12-07)
Date: 2026-12-06

## Context

Novels on the same site share the same XPaths and cleanup rules, and repeating them per novel was getting messy.
Sites also change their layout without warning. When that happens I want to patch the broken selector myself right
away, then go back to the shipped default once it's fixed, without editing files back and forth like I do with
lightnovel-crawler.

## Options

- XPaths on every novel (the old way): lots of repetition, and a layout change means editing every novel on that site.
- Shared profile per site, no overrides: less repetition, but a broken site means waiting for a code change.
- Shared profile per site plus a stored override that can be switched on and off: what I want.
- Overrides per novel as well: more flexible, but more screens and rarely needed.

## Decision

1. Each novel points at a site (`"Site": "Fenrirealm"`) and gets that site's settings. Anything set on the novel
   itself still wins.
2. With the move to JSON configs (built 2026-12-07: stock profiles in `config/sites.json`, overrides in
   `novels/site-overrides.json`, code in `WebScrape.Core/SiteProfile.cs`; since [0010](0010-sqlite-for-local-data.md)
   the overrides, and sites you make yourself, are in the database, while stock profiles stay in the file):
   - Default profiles ship with the app and have a version.
   - An override stores only the fields that differ, so the rest keeps following the default, including later fixes.
   - Each site has a Default/Custom switch. Switching to Default keeps the override, so it can be switched back.
   - When a newer default ships, flag overrides made against an older one ("try Default?").
   - Overrides are per site only.
   - No automatic fallback from Custom to Default. If a profile finds nothing, stop with a clear message.

## Consequences

- Adding a novel on a known site is just name, author, URL and site.
- New sites still need their selectors worked out by hand. A "Test URL" button in the UI will help.

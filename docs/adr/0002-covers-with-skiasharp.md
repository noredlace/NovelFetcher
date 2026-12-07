# 0002: Draw covers with SkiaSharp and embedded fonts

Status: Accepted
Date: 2026-12-06

## Context

Each volume gets a generated cover (novel name, volume, chapter range, author). It was drawn with System.Drawing,
which only works on Windows. The app is meant to run on Linux in Docker later, so the cover code had to change.

## Options

- System.Drawing: Windows-only. Out.
- Drop covers: works anywhere, but Calibre and the Kobo show a blank cover. Tried briefly and didn't like it.
- ImageSharp: pure C#, easy in Docker. But versions 3.2+ and 4.x fail Release builds (CI, Docker) without a Six Labors
  license key, and 3.1.x, the last version without that check, has unpatched security advisories.
- SkiaSharp: MIT, no key, patched. Uses a native library, but `SkiaSharp.NativeAssets.Linux.NoDependencies` ships it
  so the Docker image doesn't need extra system packages.

## Decision

SkiaSharp, with DejaVu fonts embedded in the app (`WebScrape.Core/Fonts/`, license included).

## Consequences

- Covers look the same on Windows and Linux; Docker images often have no fonts installed, so embedding them matters.
- DejaVu has no Korean or other CJK glyphs. Characters the font can't draw are left out instead of drawn as boxes,
  e.g. "엄청난 (Tremendous)" shows as "Tremendous". Adding a CJK font would fix that but adds several MB.
- Don't switch to ImageSharp 3.2+/4.x unless we get a license key.
- Calibre only takes the cover from the EPUB when a book is first added. Replacing a book's file keeps the cover
  Calibre already has.

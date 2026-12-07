# 0006: How to upload to Calibre from the container

Status: Proposed (needs spike S2)
Date: 2026-12-06

## Context

Uploads go through `scripts/calibre-upload.ps1`, which runs Calibre's `calibredb` against the Content Server
(add, or replace the file of a book with the same title and author; refuses duplicates). In a Linux container
there's no `calibredb.exe` and PowerShell would have to be installed just for this script.

The upload is the only Calibre write the project allows. Deleting books, editing metadata and calling the Content
Server's `/cdb/` API directly are blocked for Claude, and should stay that way for the app too unless I decide
otherwise.

## Options

- Install Calibre's command-line tools in the image and port the script's logic to C# (calling `calibredb`).
  Same behaviour as today, but Calibre is big.
- C# talks to the Content Server directly. Smaller image, but it's the same `/cdb/` API that's blocked today, so it
  needs an explicit decision on what the app may do (add and replace only, keep the duplicate check).
- Leave uploads on the desktop and only scrape/build in the container. Simple, but half the point of Unraid is lost.

## Decision

Not decided. Leaning towards `calibredb` in the image, since it keeps the exact behaviour that works now.

## Spike S2: Calibre upload from the container

- Question: does `calibredb` work in the image against the server, and how much bigger does the image get?
- How: on the S1 spike image (or a plain .NET image), install Calibre's CLI, dry-run then upload one volume that
  already exists in Calibre (a replace, so no new book is created).
- Time box: half a session.
- Pass: dry run shows the right book, the upload replaces it, the image stays a reasonable size.

Result: not run yet.

# 0006: How to upload to Calibre from the container

Status: Accepted (calibredb in the image; upload logic moves from PowerShell to C#)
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

Install Calibre's command-line tools in the image and keep using `calibredb`, so uploads behave exactly as they do
now (add, or replace the file of the same title + author; refuse duplicates). Spike S2 showed it works from the
container against the server.

The direct C# upload to the Content Server's `/cdb/` API stays rejected unless I decide otherwise.

The upload logic moves from `scripts/calibre-upload.ps1` to C# (decided 2026-12-07), still calling `calibredb`:
password passed via a temp file (never on the command line), the duplicate-title refusal, add or replace, dry run.
Covered by tests, done as normal work (not in a spike) in or right after phase 1, and before phase 4, so the
image doesn't need PowerShell (-187 MB). Until then the desktop keeps using the PowerShell script.

Rejected: keeping PowerShell in the image just to run the script.

## Spike S2: Calibre upload from the container

- Question: does `calibredb` work in the image against the server, and how much bigger does the image get?
- How: on the S1 spike image (or a plain .NET image), install Calibre's CLI, dry-run then upload one volume that
  already exists in Calibre (a replace, so no new book is created).
- Time box: half a session.
- Pass: dry run shows the right book, the upload replaces it, the image stays a reasonable size.

Result (2026-12-07): passed.

- Inside the container, the unchanged `scripts/calibre-upload.ps1` ran a dry run ("book id 377 ... will be REPLACED",
  right title, author and series #6), then the one approved upload: "Merged book ids: 377". The file was the same
  one already in Calibre, so nothing visible changed. No password showed in any output.
- calibredb 9.20.0 (official Linux binary, unpacked to `/opt/calibre`, version pinned) talked to the server
  without any version problem. PowerShell 7.7.0 from Microsoft's Ubuntu repo.
- Image: 1.54 GB (S1, Chrome) -> 2.71 GB (S2): Calibre +979 MB, PowerShell +187 MB.
- Code: branch `spike/calibre-container` (not merged), `Dockerfile.s2`. Image `webscrape-spike:s2`.

Problems the spike hit (and the fix, for the real Dockerfile):
1. Calibre's installer script needs Python, which the image doesn't have: unpack the `.txz` release directly.
2. `code.calibre-ebook.com` (used to look up the latest version) sends a certificate chain the image doesn't trust:
   pin the version instead and download from `download.calibre-ebook.com`, which works. Don't turn certificate
   checks off.
3. Parts of `/opt/calibre` weren't readable by the `app` user, and a build-time check left a root-owned
   `/home/app/.config`: `chmod -R a+rX /opt/calibre` and remove that folder in the build.

For the real version:
- The script looks for `config/` next to `scripts/`. In Docker, either keep that layout (link the mounted
  `/data/config`), or use the environment variables the script already supports (`CALIBRE_SERVER_URL`,
  `CALIBRE_LIBRARY`, `CALIBRE_USERNAME`, `CALIBRE_PASSWORD`, `CALIBREDB_PATH`), which fit Unraid's container
  settings. The password comes from Unraid, never from the image.
- With Chrome and Calibre the image is about 2.7 GB. A base image with the tools (changes rarely) plus the app on
  top (changes every merge) keeps everyday updates small.

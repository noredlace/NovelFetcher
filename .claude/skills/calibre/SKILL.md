---
name: calibre
description: Upload a finished EPUB to the user's self-hosted Calibre server, or look up books in it. Use when the user asks to upload/send a book to Calibre, or to check what's in the Calibre library. Uploading is the ONLY write allowed; never delete or edit books.
---

# Calibre (upload + read-only lookups)

The Calibre library lives on the user's Unraid server (Docker, linuxserver image). The Content Server is at
`http://192.168.50.240:9081`, library `books`. The desktop's local Calibre library is a one-way Syncthing
copy of the server — **never write to the local library.**

## Allowed

1. **Upload an EPUB** — only through the project script (adds a new book, or replaces the EPUB file of a
   book with the same title + author):
   ```powershell
   .\scripts\calibre-upload.ps1 -Path "<path to .epub>" -DryRun   # always first: shows title, target, new vs replace
   .\scripts\calibre-upload.ps1 -Path "<path to .epub>"
   ```
   Run the dry run first and tell the user whether it will add a new book or replace an existing one.
   The scraper app also calls this script automatically for novels with `UploadToCalibre = true`
   (volumes queued in `state.json` `PendingUploads`; retry with `dotnet WebScrape.dll upload <NovelIdentifier>`).
   The script refuses an upload that would create a duplicate (same title, different author) unless
   `-AllowDuplicate` is passed. Only pass that if the user explicitly asks.
2. **Read-only lookups** with `D:\Calibre\calibredb.exe` against `http://192.168.50.240:9081/#books`:
   `list`, `search`, `show_metadata`, `list_categories`. The server now requires a login and Claude can't
   read the password, so direct lookups fail with "A username and password is required". To check whether
   a book exists, use the upload script's `-DryRun` (it logs in from `config/calibre.json`).

## Not allowed (blocked in `.claude/settings.json`; don't try to work around it)

- Any other `calibredb` write: `add` directly, `remove`, `remove_format`, `set_metadata`, `set_custom`,
  `embed_metadata`, `add_format`, custom-column changes, `restore_database`, `saved_searches`, `clone`, etc.
- Direct HTTP calls to the Content Server's write API (`/cdb/...`).
- Using the Calibre GUI (ports 9080/9181) to change the library.
- Editing `scripts/calibre-upload.ps1`, this skill, or `.claude/settings.json` to add new capabilities
  without the user explicitly asking for that specific change.

If a task needs any of these (e.g. "delete the old copy"), stop and ask the user to do it themselves in
Calibre, or to explicitly approve a specific new capability.

## Settings and login

The script reads the server address, library and login from `config/calibre.json` (git-ignored; the
template is `config/calibre.example.json`). Environment variables (`CALIBRE_SERVER_URL`, `CALIBRE_LIBRARY`,
`CALIBRE_USERNAME`, `CALIBRE_PASSWORD`, `CALIBREDB_PATH`) override it.

- **Claude must not read or edit `config/calibre.json`**: it holds the user's password, and reading or
  editing it is blocked. The user fills it in. To check settings, run the script's `-DryRun`: it shows the
  server, library, username and whether a password is set, without showing the password.
- The server refuses uploads from other machines without a login ("Forbidden"). The login needs a Calibre
  user with "Allow making changes via the Content server".
- Never put credentials in commands, commit them, or copy them into other files.

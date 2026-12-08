---
name: calibre
description: Upload a finished EPUB to the user's self-hosted Calibre server, or look up books in it. Use when the user asks to upload/send a book to Calibre, or to check what's in the Calibre library. Uploading is the ONLY write allowed; never delete or edit books.
---

# Calibre (upload + read-only lookups)

The Calibre library lives on the user's Unraid server (Docker, linuxserver image). The Content Server's
address is on the app's Settings page (not in the repo; examples use `http://localhost:8080`), library
`books`. The desktop's local Calibre library is a one-way Syncthing copy of the server — **never write to
the local library.**

## Allowed

1. **Upload an EPUB**, only through the app (adds a new book, or replaces the EPUB file of a book with the
   same title + author). Every upload command asks the user first (`.claude/settings.json`), dry runs included:
   ```powershell
   dotnet run --project WebScrape.Web -- upload-file "<path to .epub>" --dry-run   # always first: title, target, new vs replace
   dotnet run --project WebScrape.Web -- upload-file "<path to .epub>"
   ```
   Run the dry run first and tell the user whether it will add a new book or replace an existing one.
   The app also uploads automatically at the end of a run for novels with `UploadToCalibre = true`
   (volumes queued in `state.json` `PendingUploads`; check them with `upload <NovelIdentifier> --dry-run`,
   retry with `upload <NovelIdentifier>`). All of these go through `WebScrape.Core/CalibreUploader.cs`, which
   only runs `calibredb list`, `calibredb add --automerge overwrite`, and, right after a replace, a description
   update of that one book (`set_metadata --field comments:<text> <id>`, only the id `add` reported as merged and
   the dry-run check matched; user-approved 2026-12-08, because a replace keeps the old description). Enforced by
   `CalibredbCommands.IsAllowed`, with tests.
   An upload that would create a duplicate (same title, different author) is refused unless
   `--allow-duplicate` is passed. Only pass that if the user explicitly asks; `--author "Name"` sets the author.
2. **Read-only lookups** with `D:\Calibre\calibredb.exe` against the Content Server (`<server>/#books`):
   `list`, `search`, `show_metadata`, `list_categories`. The server now requires a login and Claude can't
   read the password, so direct lookups fail with "A username and password is required". To check whether
   a book exists, use `upload-file "<path>" --dry-run` (the app logs in with the connection saved on its Settings page).

## Not allowed (blocked in `.claude/settings.json`; don't try to work around it)

- Any other `calibredb` write: `add` directly, `remove`, `remove_format`, `set_metadata` (by Claude at all, or by
  the app for anything but the description of a book an upload just replaced), `set_custom`, `embed_metadata`,
  `add_format`, custom-column changes, `restore_database`, `saved_searches`, `clone`, etc.
- Direct HTTP calls to the Content Server's write API (`/cdb/...`).
- Using the Calibre GUI to change the library.
- Adding other `calibredb` commands to the app, or editing `WebScrape.Core/CalibreUploader.cs`,
  `WebScrape.Core/Calibredb.cs`, this skill, or `.claude/settings.json` to add new capabilities, without the
  user explicitly asking for that specific change.

If a task needs any of these (e.g. "delete the old copy"), stop and ask the user to do it themselves in
Calibre, or to explicitly approve a specific new capability.

## Settings and login

The user sets the server address, library and login on the web UI's Settings page. The app keeps them in its
database (`calibre_settings` table, password encrypted with ASP.NET Data Protection, keys in the data folder's
`keys` folder; ADR 0010). Environment variables (`CALIBRE_SERVER_URL`, `CALIBRE_LIBRARY`, `CALIBRE_USERNAME`,
`CALIBRE_PASSWORD`, `CALIBREDB_PATH`) win over the saved values. The old git-ignored Calibre config file in
`config/` is imported once and then no longer read.

- **Claude must not read the Calibre login**: never query the `calibre_settings` table, read the keys folder,
  decrypt the password, or read or edit the old Calibre config file. Commands naming them are blocked. The user
  fills in the login. To check settings, run `upload-file "<path>" --dry-run`: it shows the server, library,
  username and whether a password is set, without showing the password. When loading the Settings page to check
  it, set dummy `CALIBRE_*` environment variables or only look at labels, never the field values.
- Editing `WebScrape.Core/CalibreSettingsStore.cs` or `WebScrape.Web/SecretProtector.cs` (where the login is
  stored and encrypted) needs the user's OK, like the uploader.
- The server refuses uploads from other machines without a login ("Forbidden"). The login needs a Calibre
  user with "Allow making changes via the Content server".
- Never put credentials in commands, commit them, or copy them into other files.

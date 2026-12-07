# Config examples

Samples of the local config files. The files in `config/` (`novels.json`, `sites.json`) are the stock config and
live in the repo. Your own changes go in the data folder (`novels/` at the repo root, or wherever
`WEBSCRAPE_NOVELS_DIR` points), which is git-ignored, so they never need a commit.

| File | Copy to | What it does |
| --- | --- | --- |
| [`novels.json`](novels.json) | `novels/novels.json` | Adds novels, or replaces a stock novel that has the same `NovelIdentifier` |
| [`site-overrides.json`](site-overrides.json) | `novels/site-overrides.json` | Changes a stock site profile's fields, per site |
| [`../calibre.example.json`](../calibre.example.json) | `config/calibre.json` | Calibre server and login (git-ignored) |

All of them are optional. Without them the app uses the stock config and doesn't upload.

## Adding novels

1. Copy `config/examples/novels.json` to `novels/novels.json`.
2. Replace the example entries with your own. The file is a list, like `config/novels.json`.
   - On a site that has a profile in `config/sites.json` (`Fenrirealm`, `JadeScrolls`), set `"Site"` and the
     basics, like the first example.
   - On any other site, leave out `Site` and give `TitleXPath`, `BodyXPath` and `NextButtonXPath`, like the second.
   - To change a stock novel (say, turn on `UploadToCalibre`), copy its whole entry from `config/novels.json`, keep
     the same `NovelIdentifier` and edit it. The local entry replaces the stock one completely; fields aren't merged.
3. Check it loads: `dotnet run --project WebScrape.Web -- list`. A misspelled field or an unknown site is an error
   that names the file.
4. Test one chapter without touching Calibre: `run <NovelIdentifier> --max 1 --no-upload`.

`Notes` is free text for anything worth remembering; the app ignores it.

## Overriding a site profile

Use this when a site changes its layout and the stock profile in `config/sites.json` hasn't been fixed yet.

1. Copy `config/examples/site-overrides.json` to `novels/site-overrides.json`.
2. Keep only the sites you need. Each key is a site name from `config/sites.json`.
3. Put in only the fields that need changing: `TitleXPath`, `BodyXPath`, `NextButtonXPath`, `ExcludedSelectors`,
   `LockedSelector`, `NotReadySelector`, `CSS`.
4. Set `BasedOnVersion` to that site's current `Version` in `config/sites.json` (a date, yyyyMMdd).
5. `"Mode": "Custom"` uses the override. `"Mode": "Default"` switches it off but keeps it in the file, so you can
   flip back without retyping it.

`list` shows `Fenrirealm (Custom)` while an override is on, and `Fenrirealm (Custom, older)` once the stock profile
has a newer `Version` than your `BasedOnVersion`. That's the cue to try `Default` again.

## Calibre

Copy `config/calibre.example.json` to `config/calibre.json` and fill in the server URL, library, a Calibre user that
may make changes, its password, and where `calibredb` is. The `CALIBRE_SERVER_URL`, `CALIBRE_LIBRARY`,
`CALIBRE_USERNAME`, `CALIBRE_PASSWORD` and `CALIBREDB_PATH` environment variables override the file. Check it with
`upload-file <some.epub> --dry-run`: it shows the server and login (never the password) and uploads nothing.

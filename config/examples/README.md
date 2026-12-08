# Config examples (the old local files)

Since [ADR 0010](../../docs/adr/0010-sqlite-for-local-data.md) the app keeps your novels, your sites, overrides of
stock sites, settings and the Calibre connection in its database (`novels/webscrape.db`), and you edit them in the
web UI: Add novel / Edit, the Sites page (Add site, Default/Custom overrides, Test a chapter page) and the Settings
page (schedule, Calibre server and login). Nothing needs hand-editing anymore.

These samples show the format of the local JSON files used before that:

| File | Was copied to | What it did |
| --- | --- | --- |
| [`novels.json`](novels.json) | `novels/novels.json` | Added novels, or replaced a stock novel with the same `NovelIdentifier` |
| [`site-overrides.json`](site-overrides.json) | `novels/site-overrides.json` | Changed a stock site profile's fields, per site (`Mode` Default/Custom, `BasedOnVersion`) |
| [`../calibre.example.json`](../calibre.example.json) | the git-ignored Calibre config in `config/` | Calibre server and login |

If such files are in the data folder when a version with the database starts for the first time, they're imported
once (the log says what was imported) and then no longer read; the app leaves them as they were. The tests still
load these samples, so the format stays documented and importable.

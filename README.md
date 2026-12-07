# Web Scraper for my Novels

Scrapes web novels chapter by chapter, keeps the chapters on disk, and builds them into 100-chapter EPUB volumes
that can be uploaded to my self-hosted Calibre server.

- Walks a novel with Chrome (Selenium + undetected ChromeDriver), clicking Next page by page
- Saves each chapter as a cleaned xhtml file and remembers where it stopped, so the next run only fetches new chapters
- Builds volumes of 100 chapters (`Name (1 - 100)`, `Name (101 - 200)`, ...) with a generated cover, summary and
  Calibre series info
- Uploads changed volumes to Calibre (optional, per novel)

## Requirements

- .NET 10 SDK
- Google Chrome (the matching ChromeDriver is downloaded at startup)
- For Calibre uploads: PowerShell 7 (`pwsh`), Calibre's `calibredb`, and `config/calibre.json`
  (copy `config/calibre.example.json` and fill it in; the real file is git-ignored)

## Running it

```
dotnet run --project WebScrape.Web                       # scrape every enabled novel
dotnet run --project WebScrape.Web -- build <Novel>      # rebuild all EPUBs from saved chapters (no web requests)
dotnet run --project WebScrape.Web -- upload <Novel>     # retry Calibre uploads that failed
dotnet run --project WebScrape.Web -- import <Novel> <folder> <urlPattern>   # one-time import of an old output folder
```

`<Novel>` is the novel's `NovelIdentifier`.

A run stops by itself at the newest chapter, at a paid/locked chapter, or if something looks wrong (missing title,
chapter numbers going backwards). Everything saved up to that point is kept.

## Adding a novel

Novels are listed in `WebScrape.Core/NovelCollection.cs` (moving to JSON is planned, see the roadmap). For a site that
already has a profile in `WebScrape.Core/SiteProfile.cs` (fenrirealm, jadescrolls) an entry only needs the basics:

```csharp
this.Novels.Add(new Novel
{
    NovelIdentifier = "MagicAcademysGeniusBlinker",   // folder name under novels/
    NovelName = "Magic Academy's Genius Blinker",
    Author = "Eunmilhi",
    URL = "https://jadescrolls.com/novel/magic-academys-genius-blinker/prologue",   // first chapter
    Site = Site.JadeScrolls,
    IsEnabled = true,
    RunFirstChapterOnly = true,   // test with one chapter first
    Loop = 1000,                  // max new chapters per run
    UploadToCalibre = false,
    Summary = @"...",
});
```

A new site needs its own profile: XPaths for the chapter title, the chapter text and the Next button.

## Projects

- `WebScrape.Core`: the scraper, cleanup, storage, EPUB building, covers and Calibre upload
- `WebScrape.Web`: the program you run (later also the web UI)
- `WebScrape.Tests`: offline tests

## Output

Everything goes in `novels/` at the repo root (git-ignored):

```
novels/<NovelIdentifier>/state.json        progress: last chapter, saved chapters, pending uploads
novels/<NovelIdentifier>/chapters/         00001.xhtml, 00002.xhtml, ...
novels/<NovelIdentifier>/epub/             the volumes
```

## Tests

```
dotnet test WebScrape.sln
```

The tests are offline (no browser, no web, no Calibre). GitHub Actions runs them on every pull request and after each merge to `master`;
`master` only takes changes through a pull request with passing tests.

## Docs

- [ROADMAP.md](ROADMAP.md): what's planned next (spikes first, then a web UI and running it in Docker on Unraid)
- [docs/adr](docs/adr/README.md): decisions made along the way and why
- [TODO.md](TODO.md): smaller tasks and things to check

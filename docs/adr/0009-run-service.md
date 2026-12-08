# 0009: One run service for the CLI, the UI and the schedule

Status: Accepted (2026-12-07)
Date: 2026-12-07

## Context

Today `Program.cs` starts one thread per novel, waits for all of them, and exits. That's enough for a command that
runs once. The UI (phase 3) and the schedule (phase 5) live in a process that stays up, and they need things the
CLI never did:

- Start a run from a button while other novels are running, and refuse a second run of the same novel (a scheduled
  run and a button press at the same time would both write `state.json`).
- Stop a run cleanly.
- See the log of a run while it's going, and after it's finished.
- Know how a run ended. `ScrapeWebNovel` returns nothing; "up to date", "stopped: chapter 503 is locked" and a crash
  only show up as log lines.
- Keep one run's options to that run. `run --max 10 --no-upload` changes the loaded `Novel` object, which is fine
  for a process that exits, but in the UI it would carry over into the next run.

## Options

- Put the run logic in the Blazor project. Quick, but the CLI and later the schedule would need their own copy, and
  none of it could be tested without the web host.
- A run service in `WebScrape.Core` that the CLI, the UI and the schedule all call. Plain C#, no ASP.NET, testable
  with a fake scraper.
- A job queue library (Hangfire, Quartz). Persistence, retries and a dashboard I don't need, plus a new package.
  The schedule is one daily time.

## Decision

A `RunService` in `WebScrape.Core`. The UI registers it as a singleton; the CLI creates one, starts the runs it
was asked for and waits.

- **Jobs.** A job is a run, a rebuild (`build`) or an upload of pending volumes for one novel. All three write
  that novel's files, so one job per novel at a time: starting a second one is refused with "already running".
  Different novels run in parallel, as now.
- **Run options per job.** `--max`, `--no-upload` and anything the UI adds go into a `RunOptions` record passed to
  the job. The job works on its own copy of the novel's settings; the loaded list is never changed.
- **Stop.** Each job gets a `CancellationToken`. The scraper checks it before loading the next chapter and during
  the politeness pause, so Stop ends after the chapter in progress has been saved. Nothing is half-written, and
  the next run resumes from `state.json` as usual. A stopped run still builds the volumes it changed; it skips the
  upload.
- **Result.** `ScrapeWebNovel` returns a `RunResult`: chapters saved, volumes rebuilt, uploads done/failed, and how
  it ended: `UpToDate`, `LimitReached` (Loop/`--max`), `Stopped` with the reason (locked chapter, layout not
  found, numbering went backwards...), `Cancelled`, or `Failed` with the exception.
- **Logs.** Each job writes its lines to an `IScrapeLog` that keeps them in memory for the live view and also
  appends them to `novels/<id>/logs/<yyyyMMdd-HHmmss>-<kind>.log`. The last 20 logs per novel are kept.
- **Last result on disk.** The service writes the job's result to `novels/<id>/last-run.json` (separate from
  `state.json`, which stays progress only), so a failure still shows on the Novels page after the app restarts.
- **Run history behind an interface.** The service saves results and logs through a small `IRunHistory`
  (save result, last result, append log line, list/read logs, prune), with the JSON/log-file version above as the
  only implementation for now. SQLite is the expected later backend (see Storage below), and moving to it then
  means a new implementation, not changes to the service or the UI.
- **ChromeDriver.** `ChromeDriverInstaller().Auto()` runs once, the first time a job needs it, not at startup;
  each run keeps its own driver copy (`ChromeDriverCopies`).
- **CLI.** `Program.cs` becomes a thin caller: parse the command, start the job(s) through the service, wait,
  print. Ctrl+C asks the running jobs to stop instead of killing Chrome mid-chapter.

## Consequences

- `Novel.ScrapeWebNovel` gets a `CancellationToken` and returns a `RunResult`; the `Stop(...)` calls in it become
  the result's reason. `RunCommand.ApplyTo` goes away in favour of `RunOptions`.
- `list` and the Novels page can show the last result (`Stopped: chapter 503 is locked`) next to the progress.
- The service is tested offline with a fake scraper: one job per novel, Stop, results, log files and the cleanup of
  old logs. Chrome stays out of the tests.
- Two new kinds of files under `novels/<id>/` (`logs/`, `last-run.json`). Both are the app's own output, like
  `state.json`.
- No limit on how many novels run at once (same as today). If that ever matters on Unraid, it's one setting in the
  service.
- The schedule (phase 5) only has to call the service for each scheduled novel once a day; a novel that's already
  running is skipped and logged.

## Storage: JSON now, SQLite later (2026-12-07)

Superseded by [0010](0010-sqlite-for-local-data.md) (2026-12-07): the UI edits everything now, so local data moves to SQLite.

Staying on JSON files for now: they're easy to read and hand-edit while there's no UI. The move to SQLite comes
once the UI can edit novels and site overrides (Default/Custom), because then nothing needs hand-editing anymore.
At that point the local novel list, site overrides and run history (via `IRunHistory`) are the candidates. The stock
`config/novels.json` / `config/sites.json` stay JSON in the repo (readable diffs in PRs, shipped in the image), and
chapters and EPUBs stay files. SQLite needs a new package (ask first), and on Unraid the database has to sit on a
cache/appdata path, not a `/mnt/user` share (SQLite locking is unreliable there).

Built as phase 3a, before any page: service + CLI on top of it, in its own PR.

# 0004: Public repo, master only through PRs with passing tests

Status: Accepted
Date: 2026-12-06

## Context

The repo was private for no particular reason. Private repos get limited free Actions minutes, and GitHub only
enforces rulesets on private repos with a paid plan. I want every change to go through a PR that I merge, with the
tests passing first.

## Options

- Stay private on the free plan: capped minutes, ruleset not enforced.
- Stay private with GitHub Pro: works, costs money.
- Go public: free minutes on standard runners, rulesets enforced. Nothing secret is in the code;
  `config/calibre.json` (the Calibre login) is git-ignored.

## Decision

Public repo. `master` has a ruleset:

- pull request required, 0 approvals (I'm the only maintainer and GitHub doesn't allow approving your own PR;
  merging is the approval)
- the `test` check from `.github/workflows/tests.yml` must pass
- no force pushes, no deleting `master`
- branches are deleted after merge (repo setting)

Tests run on PRs into master, on pushes to master (after each merge), and on demand, on Linux. (Until 2026-12-07
they also ran on pushes to every branch, which showed every PR's check twice.)

## Consequences

- Nothing goes to `master` directly, including from Claude; work happens on branches.
- The workflow must not skip any PR (no path filters), or that PR would wait forever for the required check.
- Credentials must never be committed. Anything secret stays in git-ignored files or, later, Unraid/GitHub secrets.

# Build progress (college brief v1.0)

Working log for the build that started on 26 Sep 2026. Requirements are in [requirements/REQUIREMENTS.md](requirements/REQUIREMENTS.md) and the design is in [DESIGN.md](DESIGN.md).
If the session was interrupted, carry on from **Next step**. The work is on git branches `main` and `college-brief`, which are the same; the 0.3.0 baseline is commit 02db25d.

## Phases

| Phase | Scope | Status |
|---|---|---|
| 0 | Requirements checklist, design | done |
| 1 | Setup: SQL Server 2025 Express, sqlcmd, gh; git and a baseline commit | done (SSMS and VS 2026 installs were retried; not needed to build or run) |
| 2 | `AIWealthSimulatorDB` schema and seed; plain ADO.NET data layer; SQL integration tests | done |
| 3 | Separate Admin and Client login, roles, lockout, rate limit | done |
| 4 | 7-step onboarding, 4 client types, nominees, documents, review and submit, status machine | done |
| 5 | Admin dashboard, search, client record, section review, assisted onboarding with audit, verify, readiness, investment-ready | done |
| 6 | Client and admin reports, filters, CSV, print to PDF | done |
| 7 | Schemes, synthetic NAV history, buy and redeem, P&L, SIP plans, Chart.js | done |
| 8 | AI: assistant on the new data, scenario calculator, admin summaries, logs, mock mode that answers by intent | done (7B is the default) |
| 9 | Tests for every requirement, college documents, screenshots, GitHub | done: 354 tests; requirements 91 done, 6 deliberate differences, none open |

## State (28 Sep 2026)
Everything is committed and pushed to `origin/college-brief` (2b263b4), including `dist\` and the database backup. `main` was fast-forwarded to it on 29 Sep 2026, so GitHub's front page shows the finished project.

Still open, for the owner to decide or do:
- Run the six manual test cases in `docs/college/TEST-CASES.md` (TC-37, TC-59, TC-83, TC-90, TC-127 on a Mac, TC-142) and the screen-reader part of TC-172, and record the results.
- Optional: re-run the 3B model on the 84-question evaluation. 7B was re-run on 7 Oct 2026: 46 of 84, then 57 of 84 (67.9%) after `project_goal` learned to find goals by name (`docs/ai-eval/README.md`).
- `Database/AIWealthSimulatorDB.bak` was taken before the latest code changes; the schema is unchanged, so it still restores correctly.

## Log
- 2026-09-26 14:00 Owner away until Monday 28 Sep and asked for no questions. Hourly resume job scheduled (session-only).
- 2026-09-26 13:55 Launcher exe finished and checked by hand (see CHANGELOG 0.3.0).
- 2026-09-26 14:14 SQL Server 2025 Express installed (instance .\SQLEXPRESS, Windows authentication). The winget link for SQL 2022 Express returned 404.
- 2026-09-26 14:16 SSMS 22 failed three times (network reset 0x80072eff). The VS 2026 install failed on argument quoting.
- 2026-09-26 14:59 7B evaluation finished: 72.5% passed, median 55 s. 3B: 61.2%, median 19 s.
- 2026-09-26 Scripts 01–05 written and run on SQL Express: 21 tables, 11 users, 9 clients (all 4 types, all 8 statuses), 11,700 synthetic NAV rows, 54 transactions.
- 2026-09-28 Retrying SSMS (standalone 20.2) and VS 2026 (path without spaces). Git email for new commits set to claude20@greeksoft.co.in; the baseline commit keeps claude10@ (rewriting it needs the owner's go-ahead).
- 2026-09-28 College brief finished: docs, requirement audit, mock mode by intent, gap tests (305 to 354), screenshots, dist rebuilt; pushed at 2b263b4.

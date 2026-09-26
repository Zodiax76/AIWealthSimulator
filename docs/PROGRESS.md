# Build progress (college brief v1.0)

Working log for the unattended build, 26–28 Sep 2026. Requirements are in [requirements/REQUIREMENTS.md](requirements/REQUIREMENTS.md) and the design is in [DESIGN.md](DESIGN.md).
If the session was interrupted, carry on from **Next step**.

## Phases

| Phase | Scope | Status |
|---|---|---|
| 0 | Requirements checklist, design (folders, tables, workflows, status machine, type matrix) | in progress |
| 1 | Setup: install SQL Express, sqlcmd, SSMS, gh, VS 2026; `git init` and a baseline commit; app runs | in progress |
| 2 | New `AIWealthSimulatorDB` schema and seed; plain ADO.NET data layer (Dapper removed); SQL integration tests | not started |
| 3 | Separate Admin and Client login, Roles table, development-only seeding | not started |
| 4 | 7-step onboarding, 4 client types, nominees (add, edit, remove, opt out), documents, review and submit, status machine | not started |
| 5 | Admin dashboard cards, search (sort and paging), client detail tabs, section review, assisted onboarding with audit, corrections, verify, readiness, investment-ready | not started |
| 6 | Client and admin reports, filters, CSV export, print-to-PDF | not started |
| 7 | Schemes, synthetic NAV history, buy and redeem (SqlTransaction), realised and unrealised P&L, SIP plans, Chart.js | not started |
| 8 | AI: client assistant on new data, deterministic scenario calculator, admin summaries, AI logs, mock mode | not started |
| 9 | Tests for every requirement, docs (setup, SSMS, ER and workflow diagrams, report outline, test cases, viva Q&A), git commits, GitHub push guide | not started |

## Next step
Phase 0: write docs/DESIGN.md. Phase 1: SQL Server 2025 Express is installing (scratchpad install-sql.ps1, log install.log).

## Log
- 2026-09-26 14:00 Owner away until Monday 28 Sep and asked for no questions. Hourly resume job scheduled (session-only).
- 2026-09-26 13:55 Launcher exe finished and checked by hand (see CHANGELOG 0.3.0). 7B AI evaluation still running (LocalAI\logs\eval.log).
- 2026-09-26 14:05 sqlcmd and GitHub CLI installed. The winget link for SQL 2022 Express returns 404; trying SQL 2025 Express. SSMS 22 download failed (network reset); retry queued.

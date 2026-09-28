# Build progress (college brief v1.0)

Working log for the build that started on 26 Sep 2026. Requirements are in [requirements/REQUIREMENTS.md](requirements/REQUIREMENTS.md) and the design is in [DESIGN.md](DESIGN.md).
If the session was interrupted, carry on from **Next step**. The work is on git branch `college-brief`; `main` holds the 0.3.0 baseline.

## Phases

| Phase | Scope | Status |
|---|---|---|
| 0 | Requirements checklist, design (folders, tables, workflows, status machine, type matrix) | done |
| 1 | Setup: install SQL Express, sqlcmd, SSMS, gh, VS 2026; `git init` and a baseline commit; app runs | mostly done: SQL Server 2025 Express, sqlcmd and gh are installed. SSMS and VS are being retried (install-retry.ps1) |
| 2 | New `AIWealthSimulatorDB` schema and seed; plain ADO.NET data layer (Dapper removed); SQL integration tests | scripts 01–05 run on SQL Express; 7 repositories and DemoDataStore written; not compiled or tested yet |
| 3 | Separate Admin and Client login, Roles table, development-only seeding | AuthenticationService written (role per login page, lockout) |
| 4 | 7-step onboarding, 4 client types, nominees (add, edit, remove, opt out), documents, review and submit, status machine | OnboardingRequirements, OnboardingStatusMachine, ReadinessService, OnboardingService, DocumentValidator written |
| 5 | Admin dashboard cards, search (sort and paging), client detail tabs, section review, assisted onboarding with audit, corrections, verify, readiness, investment-ready | VerificationService written; AdminService, controllers and views not started |
| 6 | Client and admin reports, filters, CSV export, print-to-PDF | not started |
| 7 | Schemes, synthetic NAV history, buy and redeem (SqlTransaction), realised and unrealised P&L, SIP plans, Chart.js | NavGenerator, TradeMath, PortfolioService written |
| 8 | AI: client assistant on new data, deterministic scenario calculator, admin summaries, AI logs, mock mode | not started. Evaluation: 7B passed 72.5% against 3B's 61.2%, so 7B becomes the default |
| 9 | Tests for every requirement, docs (setup, SSMS, ER and workflow diagrams, report outline, test cases, viva Q&A), git commits, GitHub push guide | not started |

## Next step (paused by the owner, 28 Sep 2026)
Committed and green: data layer, services, AI service and 275 tests (commit ccd7c34 on `college-brief`).
Not committed yet, mid-way through the UI:
- Written: all controllers (Home, Account, Onboarding, Assist, Client, Investment, Reports, Admin, AI), OnboardingPageBuilder, page view models, site.css and site.js additions, Chart.js 4.5.0 in wwwroot/lib, the layout, landing, login, register and access-denied pages, the onboarding header and assist partials, and the Kyc, Personal (with _HolderForm) and Nominees pages.
- Still to write: Onboarding/Registration, Bank, Documents and Review; Client/Dashboard; Admin/Index, Clients and Client; Investment/Schemes, Scheme, Trade, Holdings, Transactions, Sip, RiskProfile and Calculator (check Goals, Planner and StressTest still fit); Reports/Client and Overview; web tests.
- Known fix: Nominees.cshtml gives assisted "Remove" a fixed reason (hidden input). Replace it with a required reason field, as _HolderForm does.
- Then: build, run the app on SQL and demo data, click through the full workflow, then docs (README, SSMS steps, diagrams, viva Q&A, test cases, report outline), update the Eval project for the new toolbox, and merge to main.

## Log
- 2026-09-26 14:00 Owner away until Monday 28 Sep and asked for no questions. Hourly resume job scheduled (session-only).
- 2026-09-26 13:55 Launcher exe finished and checked by hand (see CHANGELOG 0.3.0).
- 2026-09-26 14:14 SQL Server 2025 Express installed (instance .\SQLEXPRESS, Windows authentication). The winget link for SQL 2022 Express returned 404.
- 2026-09-26 14:16 SSMS 22 failed three times (network reset 0x80072eff). The VS 2026 install failed on argument quoting.
- 2026-09-26 14:59 7B evaluation finished: 72.5% passed, median 55 s. 3B: 61.2%, median 19 s.
- 2026-09-26 Scripts 01–05 written and run on SQL Express: 21 tables, 11 users, 9 clients (all 4 types, all 8 statuses), 11,700 synthetic NAV rows, 54 transactions.
- 2026-09-28 Retrying SSMS (standalone 20.2) and VS 2026 (path without spaces). Git email for new commits set to claude20@greeksoft.co.in; the baseline commit keeps claude10@ (rewriting it needs the owner's go-ahead).

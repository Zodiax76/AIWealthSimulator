# Changelog

## [1.2.0] - 2026-09-30

Two features beyond the college brief. Both are recorded in section 17 of
[docs/requirements/REQUIREMENTS.md](docs/requirements/REQUIREMENTS.md).

### Added
- **Synthetic stocks.** 15 fictional listed companies (every name ends in "(Demo)", codes `AIW-ST-*`), one per sector,
  each with a Very High riskometer.
  - They live in `dbo.MutualFundSchemes` with the funds, told apart by a new `InstrumentType` column
    (`'MutualFund'` or `'Stock'`, with a CHECK constraint and a default of `'MutualFund'`). So they share the synthetic
    price formula, the NAV top-up at start-up, holdings, the `Transactions` ledger, P&L, stress tests and the parity
    between the SQL seed and the built-in demo data.
  - They are traded in whole shares: the amount is shares × today's price. Selling more shares than you hold is
    refused. SIPs are for funds only, and the fund list shows funds only.
  - New page `/Investment/Stocks`. A stock's detail page is `/Investment/Scheme/{id}`, with the share price and
    volatility and no SIP button. `/Investment/Trade` asks for a number of shares for a stock, and holdings show shares.
- **Stop files:** `dist\Stop AIWealthSimulator.cmd` on Windows and `Stop AIWealthSimulator.command` in the macOS
  packages. They run `--stop`, which now also closes this folder's launcher window before stopping its server and
  local AI, so the window no longer reports the server as crashed.
- **AI suggestions** (`Services/SuggestionEngine.cs`), worked out by fixed, explainable rules. The language model only
  explains them.
  - A fund for each asset class of the risk profile's model mix: the best 3-year return (or 1-year) after the
    expense ratio, among funds the riskometer allows. A lock-in (ELSS) fund is never picked. If no fund in a class fits
    the profile, the least risky one is shown and flagged.
  - Rebalancing: a buy or sell in rupees, rounded to ₹100, for each asset class 5 or more points away from the model
    mix, with the net new money needed or cash freed.
  - The monthly SIP each goal needs for an 80% chance, from the Monte Carlo engine, against the current SIP, with a
    top-up fund.
  - Stocks only for Growth (up to 10% of the portfolio) and Aggressive (20%) profiles: up to three companies from
    sectors not already held, ranked by 1-year return per unit of volatility, with whole-share counts within the budget.
  - Every suggestion is labelled "educational, not investment advice".
  - New page `/Investment/Suggestions` (Invest → AI suggestions). Each line links to a pre-filled order
    (`/Investment/Trade?amount=` or `?quantity=`), which is still checked in full when it is placed.
  - New AI tool `get_suggestions`, so the assistant has 12 read-only tools. Mock mode answers "What should I invest
    in?", "Should I rebalance?", "Which stocks…?" and questions with "recommend" or "suggest" from the same tool, and
    the assistant's suggestion buttons include "What do you suggest I invest in?".
- 379 tests, including `SuggestionEngineTests` and stock tests that run on both SQL Server and the demo data.
- A stock that fell over the past year is never suggested, and fewer than three picks share the whole budget.
- A database made by an older version (no stocks) no longer breaks SQL mode: Auto mode falls back to the demo data and
  says why, and set-up offers to rebuild it (`AIWealthSimulator --setup-database --rebuild`), asking first because it
  resets the data.
- A narrated walkthrough video, `docs/demo/aiwealth-demo.mp4`, with captions. The voice is synthesised (Microsoft's
  neural voice en-IN-NeerjaExpressiveNeural at 1.5x speed); `tools/record_demo_video.py` re-records it.
- AI answers and tool calls wrap inside the assistant panel instead of running off its edge.

### Changed
- The Invest menu has AI suggestions, Mutual funds (was Schemes) and Stocks.
- The synthetic NAV history covers 27 instruments: 26,406 rows on 30 Sep 2026, growing by 27 each weekday.
- `PortfolioService.ReturnsAsync` works out each instrument's 1, 6, 12 and 36-month returns, for both the assistant
  and the suggestions.
- `sqlcmd` needs `-I` (quoted identifiers on, for the filtered unique indexes) as well as `-C`. The documented
  commands now include it. SSMS and the app turn it on for you.

## [1.1.1] - 2026-09-29

### Fixed
- An empty pink error box showed on forms that had no errors, most visibly the SIP calculator. ASP.NET always renders a
  form's error summary; the stylesheet now hides it until there is an error (`.validation-summary-valid`).
- `build-exe.ps1` also closes a running launcher window, which otherwise kept `dist\AIWealthSimulator.exe` locked.

## [1.1.0] - 2026-09-28

### Added
- **Set-up from the exe:** `AIWealthSimulator --setup`, or double-click `Setup AIWealthSimulator.cmd` on Windows and
  `Setup AIWealthSimulator.command` on macOS. It is safe to run again (ADR-010).
  - It creates `AIWealthSimulatorDB` from the SQL scripts if SQL Server is there and the database isn't. An existing
    database is never changed.
  - On macOS it downloads the Ollama engine.
  - It downloads and builds the local AI models. It asks before every download; `--yes` answers for you and
    `--skip-ai` skips the AI.
- The server has a `--setup-database` command (`Data/DatabaseSetup.cs`), which set-up runs.
- **macOS packages:** `dist-macos\AIWealthSimulator-macos-arm64.tar.gz` (Apple silicon) and
  `…-macos-x64.tar.gz` (Intel). Each has double-click Setup and Start `.command` files and runs on the built-in demo
  data. Built and checked on Windows; not yet run on a Mac.
- The launcher runs on macOS too: it cleans up its processes there, and finds or downloads the engine.
- 360 tests, including database set-up against SQL Server and the launcher's set-up options and macOS file layout.

## [1.0.0] - 2026-09-28

The college brief ("AI Wealth Simulator" master development prompt). Traceability for every requirement is in
[docs/requirements/REQUIREMENTS.md](docs/requirements/REQUIREMENTS.md).

### Changed
- **Plain ADO.NET replaces Dapper** (ADR-008), over a new database, **`AIWealthSimulatorDB`**:
  - 21 tables, a UCC sequence, a latest-NAV view and 7 stored procedures;
  - scripts `01`–`05`, plus a backup in `Database/`.
  - Seven repository interfaces, each implemented twice: in SQL Server and in the in-memory `DemoDataStore`.
- **Separate Client Login and Admin Login**, with a Roles table, lockout after 5 failed attempts and a configurable
  login rate limit (`Security:LoginAttemptsPerMinute`).
- **Onboarding is 7 steps and depends on the client type**:
  - The types are Individual, Joint, NRE/NRO and Minor.
  - One requirements matrix (`OnboardingRequirements`) drives the forms, the review page, the readiness check and the
    admin screens.
  - Nominees can be added, edited, removed or opted out of.
  - Demo documents are checked by file signature and size.
- **Eight onboarding statuses with an enforced status machine.** Every move is recorded. Status changes are optimistic
  (`WHERE Status = @From`), so two admins can't act over each other.
- The local AI's default model is now `aiwealth-advisor:7b` (72.5% on the evaluation against 61.2% for 3B), in
  `appsettings.json` and in the code. The launcher checks for 7B, and says what to do when only 3B is installed.
- Deleting a goal that isn't yours says "Goal not found." instead of "Goal deleted."
- Data charts use Chart.js 4.5, stored locally and configured through `data-chart` attributes, so there is still no
  inline script (ADR-009).

### Added
- **Admin portal:**
  - dashboard cards and charts;
  - paged server-side client search (`usp_SearchClients`: whitelisted sort, `OFFSET/FETCH`, total count as an `OUTPUT`
    parameter);
  - a client record with a review status and remarks per section, document review, history and notes;
  - each row in the client list offers the next decision for its status (Request corrections and Verify while in
    review, Mark ready once verified). It opens the record's Actions panel, where the server's checks still decide.
- **Admin-assisted onboarding:**
  - an admin completes or corrects any section with a required reason, through the same validation as the client;
  - old and new values are logged per field, in the same transaction as the edit;
  - an "editing on behalf of" banner is shown;
  - the admin can ask the client to confirm, and the client confirms or disputes the change from their dashboard.
- **Separate Verify Client and Mark Investment Ready actions.** A 10-point readiness check runs on the server and names
  every unmet item; there is no override.
- **Investment simulator** for investment-ready clients only:
  - 12 synthetic schemes with NAV history from 2 January 2023;
  - a hosted service tops up missing NAV days;
  - buy and redeem in one `SqlTransaction` with the holding row locked;
  - average-cost realised and unrealised P&L;
  - SIP plans with "Pay due instalments".
- **Reports:**
  - a client report (profile, onboarding, history, holdings, transactions with date and type filters, SIPs);
  - admin reports (AUM by asset class, onboarding funnel, clients by type and status, top schemes);
  - CSV export (UTF-8 with a BOM and a formula-injection guard), and print to PDF.
- **AI:**
  - 11 read-only tools, including transactions, scheme performance, onboarding status and a deterministic SIP calculator;
  - a scenario calculator page;
  - admin summaries of a client's onboarding and, once the client is investment-ready or has transactions, their
    investments: portfolio value, schemes, P&L, SIPs and the latest transaction;
  - every AI call is logged in `AIAnalysisLogs`;
  - a rules-based mock mode when the model isn't running. It recognises the common kinds of question (portfolio value
    and gains, transactions, onboarding, goals, past returns, risk, a market crash, SIP what-ifs and "What is ...?")
    and answers from the same read-only tools, so every figure is still one the server computed. Anything else gets
    the portfolio notes and a list of what it can answer;
  - the grounding check compares sizes, so "a fall of ₹1.93 L" matches a tool's impact of -193126;
  - a wrong-role call to `/AI/*` gets a plain 403, not the HTML access-denied page the panel's script couldn't read.
- College documents in `docs/college/`: viva questions and answers, test cases, report outline, SSMS setup and a GitHub
  guide. Also a rewritten README, design, architecture, database and routes documentation, and ADR-008 and ADR-009.

### Tests
- 354 tests, all passing with SQL Server available:
  - `WorkflowContractTests` runs every workflow scenario on both the in-memory store and a throwaway SQL Server database.
  - `SqlSeedTests` proves the SQL seed and the demo data are the same world, NAV for NAV.
  - `WebAppTests` drive the real app over HTTP, including the full journey: register, 7 steps, submit, request changes,
    correct, an assisted edit the client confirms, verify, mark ready, buy, and an AI question answered from the
    portfolio tool.
  - `MockModeTests` check that mock mode answers each kind of question from the right tool, and the admin summary.
  - Gaps closed with tests: nominee edit, remove, limits and opt-out; admin-assisted nominees and documents; goals and
    SIPs changed only by their owner (also over HTTP); registration errors, sign-out, search by mobile, the assist
    banner, the login rate limit (429), the data-mode switch and the NAV top-up.
- The AI evaluation and the fine-tuning dataset generator run on the seeded demo world. All 80 evaluation cases resolve.

## [0.3.0] - 2026-09-26

### Added
- **`AIWealthSimulator.exe`, a double-click launcher** like NetSentry's (ADR-007). It starts AIWealth Advisor and the server, checks both, prints the data mode and AI status, and opens the browser. A Windows job object stops everything it started when its window closes, even after a crash; anything already running is reused and left alone. It also has `--status`, `--stop`, `--port` and `--no-browser`. It's self-contained, so no .NET install is needed.
- `build-exe.ps1` runs the tests and builds `dist\AIWealthSimulator.exe` (11 MB) and `dist\server\` (125 MB).
- **Built-in demo data when SQL Server isn't available.** `Data:Mode` is `Auto` (default: tries SQL Server for 3 s), `Sql` or `Demo`. `DemoDataStore` holds the same seed as `03_SeedDemoData.sql` and applies the same rules. Every page shows a banner in demo mode.
- `GET /health/details` reports the data mode and whether the local AI is available.
- `Hosting:LocalOnly` for serving over plain http on `127.0.0.1` (set by the launcher).

### Checked by hand
- The published exe: `--status`; a start that reuses a running AI; demo sign-in over http; killing the launcher stops the server it started and leaves the AI running.

## [0.2.0] - 2026-09-26

### Changed
- **Claude is replaced by AIWealth Advisor, a private local AI** (ADR-006). It is an Ollama instance of its own in `LocalAI/`, with its own engine copy, port 11535, model folder and models (`aiwealth-advisor:3b` and `aiwealth-advisor:7b`, built on Qwen 2.5). It's separate from any other Ollama on the PC. The Anthropic SDK is removed, and no data leaves the PC.
- Demo goals are resized so the demo shows both an at-risk goal (retirement, about 58%) and an on-track goal (education, about 98%).

### Added
- Four new co-pilot tools covering more of the AI roadmap: `simulate_sip` (any SIP or lump-sum what-if), `risk_metrics` (volatility, value at risk, concentration, category and riskometer exposure), `compare_funds`, and `lookup_knowledge` (19 approved explanations).
- A grounding check: every ₹ amount and % in an AI answer is traced to a tool result, and the chat shows anything untraceable as "Check these figures".
- Recovery of tool calls that small models write as text, and readable `_text` and `_meaning` fields in tool outputs.
- An 80-question AI evaluation (`Tests/AIWealthSimulator.Eval`, `LocalAI/run-eval.ps1`), reporting to `docs/ai-eval/`.
- A fine-tuning kit: a dataset generator built from the simulator, a Colab notebook, and `install-finetuned.ps1`.
- The Arthya adviser dashboard is served at `/demo/arthya.html` and uses the local AI. The page has a narrower security policy that allows only the local AI's address.
- Setup, start, stop and evaluation scripts for the local AI.

## [0.1.1] - 2026-09-25

Fixes from the first code review. Each has a regression test in `ReviewFixTests` or `WebAppTests`.

### Security
- AI chat history is limited on the server (12 turns, 4,000 characters each, 16,000 in total) and `/AI/Ask` bodies to 64 KB, so a single request can no longer run up a large API bill.
- The AI rate limit is now per user. The limiter runs after authentication and keys on the user id; before, it effectively limited per IP address.
- Disabled accounts are signed out on their next request. The auth cookie is Secure-only outside development. Unknown-email sign-ins take as long as wrong passwords.

### Fixed
- Network failures reaching Claude now fall back to the rules engine instead of returning a 500.
- Out-of-range what-ifs from Claude (such as a 150% return haircut) return a tool error instead of crashing the answer.
- Replies cut off at `max_tokens` are returned with a note, and their tool calls are not run.
- "Redeem everything" no longer fails or leaves unsellable dust for funds with a low NAV. Redemptions below ₹100 are allowed.
- A crafted onboarding POST can no longer skip steps or send dropdown values that the database would reject.
- An admin review that loses a race with another admin no longer leaves onboarding and KYC in conflicting states.
- The 18+ check uses calendar dates in Indian time. It was off by a day around leap years and before 05:30 IST.
- The Transactions page shows up to 100 transactions instead of 10.
- The required-SIP search is memoised. Charts for goals whose target year has passed start at the current year.

### Docs
- Corrected claims about correlated draws, the fallback on network errors, the per-user limit, CHECK validation and search timing.

## [0.1.0] - 2026-09-25

### Added
- Project structure from the Phase 0 design: 8 controllers, models, view models, 5 Dapper repositories, services, Razor views, SQL scripts and tests.
- Six-step KYC onboarding with a readiness score and an operations review.
- Fund catalogue with SEBI-riskometer suitability checks, and simulated purchase, SIP and redemption.
- Goal planner: 2,000-path Monte Carlo, fan chart, required SIP for 80% confidence, and a what-if lab.
- Stress tests for four market scenarios.
- AI co-pilot on Claude with simulator tools and a visible tool-call trail, plus a rules-based offline mode.
- Back office: client search, application review, AUM, funnel and top-fund reports.
- Security: antiforgery on every POST, CSP and security headers, rate limits on login and AI, and API keys via user-secrets.
- 134 unit and in-process integration tests.
- Documentation: README, architecture, simulation engine, database, routes and API, testing, and five ADRs.

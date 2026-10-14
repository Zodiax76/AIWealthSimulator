# Changelog

## [2.0.0] - Unreleased

The AI engineering brief (the "FINAL MASTER PROMPT" in the roadmap document): retrieval with checked citations, an
explicit AI hook pipeline with stored traces, an AI Laboratory, and a fine-tuned tutor (QLoRA on a free cloud GPU, served
locally; built in a second session on the `finetune` branch). Design and measurements: `docs/ai-platform/02-STAGE2-DESIGN.md`; ADR-012 and ADR-013.

### Added
- **Knowledge base and RAG** (`KnowledgeBase/`, `Services/Rag`, script `06_AiPlatform.sql`): eleven documents written
  for the project (Markdown, HTML, text and a PDF) ingested at start-up and on demand with validation, extraction (page
  numbers for PDFs), sentence-aware chunking with overlap, a prompt-injection scan, versions by SHA-256 and re-indexing.
  Chunks are embedded with `nomic-embed-text` on the project's own Ollama and stored in SQL Server 2025's `VECTOR(768)`.
  Retrieval is hybrid (vector search in SQL plus BM25), fused by reciprocal rank, with an evidence floor of 0.65 chosen
  on a dev split, and MMR.
- **Cited answers**: the model replies in a fixed JSON shape (Ollama structured output); every citation must point at a
  retrieved passage that contains its quote, and most sentences must be supported, or the answer isn't shown. No
  evidence means no model call; no model means the passages are quoted word for word.
- **AI hook pipeline** (`Services/Pipeline`): every AI request (copilot, insights, admin summaries, the learning
  assistant) runs validation, authorisation, prompt-injection and identifier checks, routing, retrieval and a token
  budget before the model; a policy check before every tool call; schema, citation, figure, identifier and wording
  checks after it, with a safe fallback. Each request is stored as a trace (`AiTraces`, `AiTraceStages`).
- **Learning assistant** (`/Learn`, clients): Ask (cited answers), Quiz me (one multiple-choice question at a chosen
  Bloom's level, answered interactively, its passages shown afterwards) and Tutor me (one Socratic guiding question).
  Quizzes and tutoring use the fine-tuning dataset's own prompts (`Services/Tutor/TutorPrompts.cs`) and are checked:
  a quiz's answer must be backed by a passage, and a tutor reply must be a single question.
- **AI Laboratory** (admins): overview, knowledge base (documents, versions, chunks, upload, re-index), retrieval tester
  (every candidate with its scores and why it was kept or dropped), pipeline traces, evaluations, training runs with
  their real loss curves (LoRA, QLoRA and the classifier), the risk classifier, models (what Ollama serves, and each
  exported model's chain from base model to adapter, merged model, GGUF and Ollama model), and the tutor evaluated against
  its base model task by task.
- **MLP risk classifier** (`LocalAI/ml/train_risk_mlp.py`, `Services/AiLab/RiskMlp.cs`): a small PyTorch network
  trained on synthetic investors, exported as weights and run in C#; first run 95.1% test accuracy against the
  questionnaire rule's 87.2%. Experimental and separate from the language models.
- **Evaluations**: `Eval --rag` measures retrieval by method (hybrid hit@4 100% against 91% for either method alone),
  tunes the evidence floor on a dev split, and scores cited answers (7B: 33/33 citations valid, 25/33 answerable
  questions accepted, 7/7 unanswerable abstained).

### Changed
- The copilot is refused by the server, not only hidden, for a client who can't invest yet.
- `.gitattributes`: C# files check out with LF on every clone, so prompts (raw-string literals) are the same text
  everywhere; a CRLF checkout had put `\r\n` into the fine-tuning dataset's system prompts.
- The project Ollama keeps two models loaded (a chat model and the embedder).

## [1.3.1] - 2026-10-07

The parts of the 1.3 brief that were left for later, one theme on every page, and a browser check for what the
JavaScript does. No table, column or constraint changes.

### Added
- **Admin client list:** a "Registered from / to" date filter (India dates, both ends included; sort and page links
  keep it), quick filters (Awaiting review, Changes requested, Verified, Investment ready, registered in the last 30
  days), an empty state, and a "waiting N days" chip on each submitted application, amber from 3 days.
- **Admin sidebar:** "Awaiting review" shows how many applications are waiting, submitted or in review. The badge,
  the dashboard's "Awaiting verification" card and the quick filter all open the same list, through a new search
  filter, `status=AwaitingReview` (a filter, not a status), so the count and the list agree.
- **Admin dashboard:** each part of the "Verification status" chart opens the clients in that status, and so does each
  row of the list under it (the chart's `links`, read by `site.js`; the list is the keyboard way in).
- **Why an application stopped:** a rejected or returned client's page opens with a panel, above the tabs, that says
  why: the decision and its reason (who and when, from the verification history), each section that failed review
  with the reviewer's remark and a link to that section, and each document turned down with its reason
  (`ApplicationProblems`, `Views/Admin/_ApplicationProblems.cshtml`). Nothing new is stored; it reads what was saved.
- **Client detail:** the onboarding tab has a tab per section (All sections, then KYC, Personal, Bank and so on, each
  with its verified, changes or pending icon). A section shows on its own (`?section=Bank`), and a section review
  comes back to that section.
- **Existing databases get this version's stored procedures.** `usp_SearchClients` has two new optional parameters,
  `@CreatedFrom` and `@CreatedBefore`, and returns when each application was submitted. At start-up in SQL mode, and
  in `--setup-database` for a database that is already there, the app reruns script 04 when the procedure lacks
  this version's changes (`SqlProbe.ProceduresAreCurrent`, `DatabaseSetup.RefreshConfiguredDatabaseAsync`). It
  refreshes the database the app's own connection string names. Script 04 only does `CREATE OR ALTER`, so no data
  changes, and the log says so.
- **One theme everywhere.** `theme.js` follows a change made in another tab at once (the `storage` event), for the
  theme and for hide-amounts. The standalone presentation page, `/demo/arthya.html`, uses the same saved choice and
  has its own ◐ switch, so it follows the app and the app follows it.
- **Browser checks in Edge** (Playwright, outside `dotnet test`): `tools/check_ui.py` runs one check per JavaScript
  test case (TC-164 to TC-172 and TC-175) and `tools/check_contrast.py` reads every visible text on 65 pages, as each
  role, in light and dark, against WCAG AA. Both pass.
- Test cases TC-173 to TC-177, and four AI evaluation questions on suggestions (84 in all).
- **`project_goal` finds a goal by name.** It takes an optional `goal_name` and uses it when the model's `goal_id` isn't
  real; with one goal and no id it uses that goal; otherwise the error names each goal and asks for another call. Its
  rupee figures now have `_text` twins. The 7B evaluation went from 46 of 84 (54.8%) to 57 of 84 (67.9%); goal
  planning from 0% to 75% ([docs/ai-eval](docs/ai-eval/README.md)).
- 447 tests (18 new): the date filter, the submitted date and the awaiting-review filter on both stores, the procedure
  refresh keeping the data and finding the configured database, the client list page (including dates at the ends
  of the calendar), the section tabs with the sidebar count, showing a stored time as its day in India, and
  `project_goal` finding a goal by name and writing its figures out, the chart's links and the "why" panel.

### Fixed
- Text contrast in dark mode: Bootstrap's `text-danger`, `text-success`, `text-warning-emphasis`, `btn-success`,
  `btn-outline-success` and `btn-danger` now use the design tokens, and the Arthya page's muted text was darkened.
  Every checked text now meets 4.5:1 (3:1 when large).
- Lists of every client (the registrations chart, the activity log's client filter) asked the search for 10,000 rows,
  but the procedure allows at most 100 a page and falls back to 20, so only the newest 20 clients were counted. They
  now page through 100 at a time.
- At phone width (390px) Holdings and the admin dashboard scrolled sideways: a screen-reader-only label escaped the
  table's scroll box, and the dashboard's search box had a fixed minimum width. Both found by `tools/check_ui.py`.

- Found by a code review of 1.3.1 before release:
  - the start-up refresh looked at `AIWealthSimulatorDB` even when the connection string named another database;
  - the "Awaiting review" badge counted applications in review but opened a list of submitted ones only (the
    dashboard card had the same mismatch since 1.0);
  - `?from=0001-01-01` or `?to=9999-12-31` on the client list gave a 500; a date at either end now sets no limit;
  - a section that doesn't apply to the client (`?section=JointHolders` for an individual) gave a blank tab; it now
    shows every section;
  - the list showed the registration day in UTC while the filter works in India time; it shows the India day now
    (`Ui.IndiaDay`);
  - "waiting N days" counted 24-hour periods, and "Registered in the last 30 days" covered 31; both use India calendar
    days.

- The style guide (`/Home/Design`) looked broken to a reader: its sample red error read like a real one, and its
  sample buttons did nothing when clicked. It now says at the top that everything on it is a sample, labels each
  sample message, and its buttons say in a toast what each style is used for; the sample range switch moves.

### Removed
- CSS for the pre-1.3 landing page and navigation that no page uses any more (`.hero`, `.feature`, `.readiness`,
  `.check`, `.app-nav`).

## [1.3.0] - 2026-10-06

A UI/UX redesign from the owner's brief, `Road map to built for the AiWealthSimulator.docx`. The stack, the business
rules, the database schema and the calculations are unchanged, and the language model still only explains figures
the server worked out. The design is in
[docs/superpowers/specs/2026-10-06-ui-redesign-design.md](docs/superpowers/specs/2026-10-06-ui-redesign-design.md),
and the reasons are in [ADR-011](docs/decisions/ADR-011-design-system-and-sidebar-layout.md).

### Added
- **Design system.** Colour, type, radius, shadow and motion tokens as CSS variables in `wwwroot/css/site.css`, with a
  sapphire brand accent (`#3346d3`) so that green and red stay free for gains and losses.
  - **Dark mode:** every token has a dark value under `[data-bs-theme="dark"]`, so Bootstrap's own components follow.
    It follows the computer's setting until you choose Light or Dark from the theme menu. `wwwroot/js/theme.js` sets
    the theme in `<head>`, before the page draws; it is a file, not inline script, because the CSP is
    `script-src 'self'`.
  - **Self-hosted fonts and icons:** Inter (variable woff2, plus the latin-ext file that carries the ₹ sign) in
    `wwwroot/lib/inter` and Bootstrap Icons in `wwwroot/lib/bootstrap-icons`, each with its licence. No CDN, so the
    app still works offline.
  - **New components:** success toasts, a confirm dialog in place of `window.confirm` (`data-confirm`), tooltips,
    skeleton loaders, the `_EmptyState` partial, a shared onboarding `_Stepper` and the `_ValueChart` partial.
  - **Style guide** at `/Home/Design`, open to everyone and linked from the footer: every colour, type style and
    component on one page.
- **Signed-in layout.** A grouped left sidebar per role (an offcanvas menu below 992px) and a top bar with search, a
  "Simulation" badge, Ask AI (clients), the hide-amounts eye, the theme menu and the user menu.
  - **Ctrl+K (or /) search:** a modal backed by `GET /Search`. Clients find pages, funds and stocks; admins find pages
    and clients (name, UCC, email). Each role only sees what its own pages would show.
  - **Hide amounts:** the eye in the top bar masks every rupee figure as `₹ ••••`, chart tooltips included. The choice
    is kept in the browser.
  - **Ask AI drawer:** the assistant moves into a drawer on every client page (`AiDrawerViewComponent`), for
    investment-ready clients only. AI answers are framed as What I found / Data behind this / Important limitation.
- **Landing page:** a hero with a product preview drawn in HTML (sample figures, labelled), Explore / Client login /
  Admin login, six feature cards, how it works, and the disclaimer.
- **Split-screen sign-in and registration** (`_AuthLayout`): the product story on the left, the form on the right.
- **Forgot password** (`/Account/ForgotPassword`) explains that the simulator sends no email. An admin can reset a
  client's password from the client page (`POST /Admin/ResetPassword`): a one-time temporary password is shown once,
  and the reset is logged on the client's activity.
- **Profile and settings** (`/Account/Profile`): account details, change password (the current one is required),
  theme and hide-amounts-by-default.
- **Client dashboard:** a greeting; current value, invested, total returns and XIRR; a portfolio value chart (value
  against cost) with range buttons only for the periods the history covers; allocation; an AI insight card with the
  two most important health findings; recent transactions; upcoming SIP instalments; top holdings. Onboarding shrinks
  to a status strip once the client can invest.
- **Portfolio analytics** (`Services/PortfolioAnalytics.cs`, pure and unit-tested): the value-over-time series replayed
  from the ledger at each day's NAV, XIRR by bisection, today's change, and contributors and detractors.
- **AI insights page** (`/Investment/Insights`): a portfolio health score from five fixed checks
  (`Services/PortfolioHealth.cs`): diversification, concentration, risk fit, cost and goals. Each check is Good,
  Moderate or Needs attention, shown as What we found / Why it matters / Data behind this. Also your mix against the
  model mix, what moved your returns, and performance.
- **Explore funds and Stocks:** search, asset class, riskometer, fund house and sector filters, sort, result cards with
  1-year and 3-year returns, and a compare tray. The filters are in the query string, so a search can be bookmarked.
- **Compare** (`/Investment/Compare`): two or three funds or stocks rebased to 100 over 1M, 6M, 1Y, 3Y or Max, with
  their facts side by side.
- **Fund AI perspective** (`Services/FundPerspective.cs`): a rule-based reading of a fund or stock against its peers
  in the catalogue (performance, risk, what it is, cost, fit for you, limitations), with an "Ask the AI to explain"
  button.
- **Holdings redesign:** XIRR, today's change, the value chart, average cost and an actions menu per row.
- **Live SIP calculator:** sliders and number boxes update the figures, chart and table as you type, from
  `GET /Investment/CalculatorData` (the same `ScenarioCalculator` on the server). A target amount works out the SIP
  needed (`ScenarioCalculator.RequiredSip`). A stacked principal and growth chart. Still a plain form without
  JavaScript.
- **Goal cards:** type and icon read from the goal's name (`GoalKinds`), the target today and in the target year,
  progress from the earmarked share of the portfolio, the Monte Carlo chance, the SIP for an 80% chance, and presets.
- **Transactions:** a filter bar, 25 per page with pagination (`?page=`), and empty states.
- **Client reports:** summary cards and an allocation chart.
- **Onboarding stepper** with done, current, pending and changes-required states, read from the section reviews.
- **Assisted edits:** every field remembers the client's value; a changed field is highlighted with "Was: …" under it,
  and the reason box lists the changes (account numbers masked).
- **Admin dashboard:** icons on the counts, a verification-status doughnut, registrations by month, portfolio
  statistics and a recent-activity feed.
- **Activity log** (`/Admin/Activity`): workflow events and admin actions across all clients, newest first, filtered
  by client, kind and date, record views only on request, 25 per page. One new repository method,
  `IAdminRepository.GetActivityFeedAsync`, in SQL (`UNION ALL` with paging) and in the demo store.
- **Client detail:** a readiness pill in the header and a section jump bar with verified, changes and pending icons.
- **Friendly error pages:** 404, 403 and 429 get a page through `UseStatusCodePagesWithReExecute`
  (`/Home/Status/{code}`), and the error page no longer shows the template's technical text.
- 429 tests, including `PortfolioAnalyticsTests`, `PortfolioHealthTests`, `FundPerspectiveTests`, `GoalCardTests`,
  `ScenarioTargetTests`, 13 new web tests, and a contract test for the activity feed on both stores.

### Changed
- Success messages are toasts. Errors stay as an inline `alert alert-danger`, because an error shouldn't disappear.
- Charts read their colours from the theme tokens and redraw when the theme changes. A series can ask for colour
  `"accent"`.
- No database change: the admin password reset is logged as an `AdminActivityLog` "Note", so the CHECK constraint on
  `Action` is unchanged and existing databases need no rebuild.
- Left out of the brief on purpose: a date-range filter on the admin client list (it needs a change to
  `usp_SearchClients`, which existing databases would only get from a rebuild; the activity log has date filters
  instead; added in 1.3.1 after all), and AUM, fund launch date, ratings and benchmark indices (the data doesn't
  exist).

### Fixed
- Gains and losses showed black inside tables, because Bootstrap's table cell colour beat `.gain` and `.loss`.
  `.table-app td.gain` and `td.loss` now win.
- Removed the unused template `Views/Shared/_Layout.cshtml.css`, which stamped scoping attributes on the layout.
- "→" in history labels had been garbled by a wrong-encoding rewrite of `ViewModels/Ui.cs`; a test now checks it.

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

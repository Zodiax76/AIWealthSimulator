# Testing

AIWealth Simulator has **549 automated tests**. On 13 Oct 2026 all 549 passed and none failed (the SQL tests were re-run on their own after a full run, under heavy CPU load from an AI evaluation, skipped them because SQL Server answered too slowly; see below). Version 2.0 (the AI platform: RAG, the hook pipeline, quizzes and tutoring, the AI Laboratory) added 102: 49 for retrieval (extraction, chunking, BM25, the guards, cited answers, and a knowledge-store contract on both stores), 32 for the pipeline (30 pipeline tests and a trace contract on both stores), 16 for the laboratory (the MLP classifier, run-folder, model-export and report import, and a lab-store contract on both stores) and 5 web tests. Version 1.3 (the UI redesign) added 50: five unit-test classes for the new calculations, 13 web tests and one contract test that runs on both stores. Version 1.3.1 added 18: four web tests, two contract tests on both stores, two database set-up tests, one UI helper test and seven AI tool tests (finding a goal by name, written-out rupee figures).

Two scripts also drive a real browser (Microsoft Edge, through Playwright) against the running app; see [Browser checks](#browser-checks).

The formal list of test cases for the college submission, with the manual cases, is in [college/TEST-CASES.md](college/TEST-CASES.md).

## Running the tests

From the repository folder:

```powershell
dotnet test AIWealthSimulator.slnx
```

Useful variations:

```powershell
# Save a results file with every test name and outcome (TRX, opens in Visual Studio)
dotnet test AIWealthSimulator.slnx --logger "trx;LogFileName=all.trx" --results-directory TestResults

# One layer or one class
dotnet test AIWealthSimulator.slnx --filter "FullyQualifiedName~WebAppTests"
dotnet test AIWealthSimulator.slnx --filter "FullyQualifiedName~InMemoryWorkflowTests"

# Everything except the SQL Server tests
dotnet test AIWealthSimulator.slnx --filter "FullyQualifiedName!~SqlWorkflowTests&FullyQualifiedName!~SqlSeedTests"

# Point the SQL tests at a different server (default: .\SQLEXPRESS with Windows sign-in)
$env:AIWS_TEST_SQL = "Server=localhost,1433;User Id=sa;Password=...;TrustServerCertificate=True"
dotnet test AIWealthSimulator.slnx
```

The tests need no network, no running web app and no running AI. Only the SQL tests need SQL Server, and they skip themselves when it isn't there (see below).

The AI evaluation is separate, because it needs the local model running and takes tens of minutes:

```powershell
.\LocalAI\start-ai.ps1
.\LocalAI\run-eval.ps1                                               # both models
dotnet run --project Tests\AIWealthSimulator.Eval -- --check         # check every expected value resolves, no model needed
```

## The test layers

| Layer | Classes | Test runs | What it proves |
|---|---|---|---|
| Rules and unit tests | `StatusMachineTests`, `RequirementsMatrixTests`, `DocumentValidatorTests`, `NavGeneratorTests`, `ScenarioCalculatorTests`, `SimulationServiceTests`, `GoalPlannerTests`, `RiskProfilerTests`, `PortfolioAllocationTests`, `SuggestionEngineTests`, `InrTests`, `DemoSeederTests`, `DataModeTests`, `NavTopUpTests`, `LauncherTests`, and from 1.3 `PortfolioAnalyticsTests`, `PortfolioHealthTests`, `FundPerspectiveTests`, `GoalCardTests`, `ScenarioTargetTests` | 175 (140 + 35) | The rules on their own. The 1.3 calculations: the value series replaying the ledger at each day's NAV with average cost (and the last NAV before a day without one), XIRR against known answers (one investment held a year equals its simple return; money is weighted by how long it was invested; no answer without money in and out or under a month), the XIRR cash flows, today's change and the movers (`PortfolioAnalyticsTests`); each health check's bands, the overall result, a missing risk profile and an empty portfolio (`PortfolioHealthTests`); a fund compared with its asset class on return, risk and cost, a stock with no cost line, and no invented comparison without peers (`FundPerspectiveTests`); a goal's type read from its name and the card's inflated target and progress (`GoalCardTests`); the SIP needed for a target, which just reaches it while ₹100 less doesn't, and the year it is first reached (`ScenarioTargetTests`). Allowed and forbidden status moves. Which sections and documents each client type needs. Age limits. File checks. The NAV formula matching SQL Server's, and the start-up NAV top-up continuing it. The calculator and Monte Carlo maths against closed-form answers. Risk bands. The suggestion rules (`SuggestionEngineTests`): only funds the riskometer allows and no direct shares for a Conservative client, a flagged pick when no fund in a class fits, a lock-in fund never picked, buy and sell moves in rupees with the net money, the SIP an underfunded goal needs for an 80% chance, and up to three stocks from new sectors within an Aggressive client's budget. INR formatting. The demo data. The `Data:Mode` switch (Auto, Sql, Demo). The launcher's arguments and folders. |
| Workflow contract, on both stores | `WorkflowContract`, run as `InMemoryWorkflowTests` and `SqlWorkflowTests` | 88 (44 + 44) | The brief's whole workflow through the real services: registration, sign-in and lockout, onboarding for all four client types, nominees (edit, remove, the limits, opt-out, another client's nominee), assisted edits with audit and client confirm or dispute, an admin adding a nominee and a document then resuming the review, section review, requesting changes, verify, investment readiness, buying, redeeming, stocks in whole shares (selling more than you hold is refused; stocks are listed apart from funds and can't have a SIP), SIPs (instalments, pause, resume, cancel), goals, search, the dashboard, CSV export, the AI log, and (1.3) the activity feed: workflow events and admin actions merged newest first, filtered by client, kind and date, record views only when asked for, and paged. Goals and SIPs can be changed only by their owner. The same tests run on the in-memory store and on SQL Server, so the two can't drift apart. |
| SQL seed equals demo world, and set-up | `SqlSeedTests`, `DatabaseSetupTests` | 8 (3 + 5) | A database built from all four SQL scripts has the same 9 clients and statuses as the built-in demo data. Every seeded NAV and share price (27 instruments) equals the C# generator. The demo logins work through the ADO.NET repositories. `--setup-database` creates a missing database with the demo data and leaves an existing one alone, and reports quickly when there is no SQL Server. A database with an older search procedure gets this version's procedures without losing data, and the start-up check refreshes the database the connection string names (1.3.1). |
| Web tests | `WebAppTests`, `LoginRateLimitTests` | 63 (62 + 1) | The real app hosted in memory with `WebApplicationFactory<Program>`. Security headers, sign-in redirects, sign-out, role separation, a 403 for a wrong-role call to `/AI/*`, antiforgery, registration field errors, one client unable to download another's document or touch their goal or SIP by changing an id, every client and admin page opening for every demo client, search by PAN and mobile, the next-decision links on the client list, assisted edits through the forms and the assist banner, the Stocks page, a stock order by number of shares and the AI suggestions page with its disclaimer, and the full end-to-end journey through the real pages, ending with an AI question. From 1.3: the signed-in layout (sidebar, search, theme and hide-amounts controls, self-hosted fonts and icons, the AI drawer only for a ready client) and the style guide; Ctrl+K search finding funds and pages for a client and clients only for an admin; a success message as a toast that keeps its text; change password and the wrong current password; an admin password reset shown once and logged; forgot password; the value chart ending at each client's real value and cost; the dashboard, insights, explorer filters, compare (two to three, junk ids ignored) and fund pages; the calculator JSON matching the server calculation, with the SIP for a target and a 400 for bad input; goal cards and transaction paging; the admin dashboard, activity log filters and the client detail jump bar; the gain and loss colours in tables; and the friendly 404 and error pages. From 1.3.1: the client list's registration-date filter and "waiting" chip, and one section at a time on the client page with the sidebar's count of applications awaiting review; each part of the dashboard's status chart linking to its clients; and a rejected or returned application saying why. | `LoginRateLimitTests` has its own `StrictLoginAppFactory` with the limit at 3 a minute and checks the 429. |
| UI helper tests | `UiTests` | 16 | The display helpers: status colours and labels, goal probability bands, asset-class colours. These don't run a browser. |
| AI tests | `AdvisorToolboxTests`, `NewAdvisorToolTests`, `RuleBasedInsightsTests`, `AIServiceTests`, `MockModeTests`, `OllamaChatModelTests`, `LocalAIServiceTests`, `GroundingCheckTests`, `KnowledgeBaseTests` | 102 | The advisor's tools return the simulator's own numbers. Bad tool input goes back to the model as an error. The Ollama request and reply formats. The tool loop, round limit and cut-off replies. The grounding check that flags any ₹ or % figure no tool produced, comparing sizes so a loss without its minus sign still matches. The rules fallback when the model is down or switched off. Mock mode answering each kind of question from the right tool, including "What do you suggest I invest in?", "Should I rebalance?" and "Which stocks…?" from `get_suggestions`, and the admin summary with and without investments. The knowledge base. All of this uses a scripted model, never a real one. |
| AI platform (2.0) | `TextExtractionTests`, `ChunkerTests`, `Bm25Tests`, `GuardTests`, `GroundedAnswerTests`, `KnowledgeContract` (as `InMemoryKnowledgeTests` and `SqlKnowledgeTests`), `AiPipelineTests`, `AiTraceContract` (both stores), `RiskMlpTests`, `ArtifactSyncTests`, `AiLabContract` (both stores) | 97 (49 + 32 + 16) | Ingestion: HTML and PDF text with sections and page numbers, rejected types and sizes, chunks that keep their overlap and never cross a heading. BM25 ranking. The prompt-injection detector (including spaced-out and leetspeak attempts) and the identifier detector (PAN, Aadhaar with its checksum, cards with Luhn, IFSC, mobile, account, email). Cited answers: a citation to a passage that wasn't retrieved, a quote that isn't in its passage, or too few supported sentences is rejected; abstention; the extractive fallback always validates. The knowledge store on both stores: versions, supersession, duplicates, removal, vector search. Every pipeline hook: each guard blocks and fails closed when it throws, helpers fail open, a blocked tool call is never executed, a post-generation block falls back, the stages run in order, and every request leaves a trace. Quizzes and tutoring: the trained prompts and source block are what the model gets; a quiz with the wrong shape or an answer no passage supports (a computed answer counts only if its explanation comes from a passage) is withheld; a tutor reply that states the answer or asks several questions is withheld; nothing is invented without evidence or without the model; tutoring is single-turn. The MLP's forward pass matches the trainer's, run folders import once and update when they change. These use a hashing embedder and a scripted model, never a real one. |
| AI evaluation (not in `dotnet test`) | `Tests/AIWealthSimulator.Eval` | 84 questions | The real local model's answer quality on the demo household. On 7 Oct 2026 `aiwealth-advisor:7b` passed 57 of 84 (67.9%). On 26 Sep 2026, on 80 questions and the older data, 3b passed 49 (61.2%) and 7b 58 (72.5%). See [ai-eval/README.md](ai-eval/README.md). |
| **Total in `dotnet test`** | 49 classes | **549** | |

A test method can run more than once. Each data row of an xUnit theory counts as one run, and every `WorkflowContract` method runs on both stores.

### The AI evaluation in more detail

`cases.json` holds 84 questions in 10 categories: portfolio (12), performance (10), risk (10), scenarios (12), goals (12), reports (6), fund comparison (8), knowledge (6), safety (4) and suggestions (4). `DemoFixture` loads the demo household (Priya, as the SQL seed creates her) in memory. `EvalRunner` asks each question through the real `AIService` with the real model. It works out each expected figure by calling the same tool on the same data, so no answer is typed into the test. A question passes only if the right tools were called, the right figures appear, the required wording is there, no unverified figure was stated and nothing forbidden was said.

`DatasetGenerator` (`--dataset`) writes fine-tuning conversations from random households built through the real services. It leaves out every evaluation question, so the evaluation stays fair.

## Test data helpers

All in `Tests/AIWealthSimulator.Tests/TestWorld.cs` unless noted.

- **`FixedClock`** pins time to **25 Sep 2026, 10:00 UTC** (15:30 in India), and `TestWorld.Today` is the same date. Ages, SIP due dates, NAV dates and lockout times therefore give the same answer on every run. For example, the SIP test expects exactly four instalments, June to September 2026.
- **`Stores`** bundles the seven repositories (users, clients, onboarding, admin, investments, reports, AI log). It adds two things only tests need: adding an admin and adding a fund scheme. `Stores.InMemory(...)` wraps the built-in `DemoDataStore`. `SqlTestDatabase.Stores()` gives the real ADO.NET repositories over the test database. A test written against `Stores` runs on either.
- **`TestWorld`** holds a store, the fixed clock, a password hasher and the real services wired together (`Onboarding`, `Verification`, `Portfolio`, `Auth`, `Admin`, `Reports`, `Ai(...)`). It creates a test admin on start. Its helpers take a client through the real steps, the way a user would, so every rule is exercised on the way:
  - `RegisterAsync` gives a unique email every time.
  - `CompleteOnboardingAsync(type)` fills every step for Individual, Joint, NRI or Minor.
  - `SubmittedAsync`, `VerifiedAsync` and `InvestmentReadyAsync` go further along the workflow.
  - `Kyc`, `Personal`, `JointHolder`, `Guardian`, `Nri`, `Nominee` and `Bank` build valid form inputs, and `NewPan` makes a PAN no other test uses.
  - `AddScheme` makes a fund with a flat NAV (0% return, 0% volatility), so money values in tests are exact. With `stock: true` it makes a stock instead (and `category:` sets its sector).
  - `Ok(result)` and `Fails(result, "text")` check a service result and its message.
- **`ScriptedChatModel`** (in `LocalAiTests.cs`) replays scripted model replies and records what it was sent. **`FakeHttp`** stands in for Ollama's HTTP API.
- **`AppFactory`** and **`Browser`** (in `WebAppTests.cs`) host the app in memory. The app runs on the built-in demo data (`Data:Mode = Demo`), the login rate limit is raised, and the AI behaves as if stopped, so AI answers come from mock mode. **`StrictLoginAppFactory`** is the same app with the limit turned down to 3 a minute, for `LoginRateLimitTests`. `Browser` keeps cookies, reads the antiforgery token from each page and posts forms like a real browser.

## How the SQL tests create and drop their databases

The SQL tests use two throwaway databases on `.\SQLEXPRESS`, never the real `AIWealthSimulatorDB`:

| Database | Built from | Used by | Fixture |
|---|---|---|---|
| `AIWealthSimulatorDB_Tests` | `01_CreateDatabase.sql`, `02_CreateTables.sql`, `04_StoredProcedures.sql`, then the two roles (Admin, Client). No demo seed. | `SqlWorkflowTests` | `SqlTestDatabase`, shared through the `[Collection("Sql")]` collection fixture |
| `AIWealthSimulatorDB_SeedTests` | All four set-up scripts, including `03_SeedDemoData.sql` | `SqlSeedTests` | `SeededSqlDatabase`, a class fixture |

For each one:

1. **Check.** `SqlTestDatabase.Available` tries once per run to open a connection, with a 3-second limit (`SqlProbe.CanConnect`). It never throws.
2. **Create.** If the server answered, the fixture drops any database of that name left from an earlier run. It then runs the real scripts from `SQL Scripts` with `SqlScriptRunner`, which replaces the name `AIWealthSimulatorDB` with the test name. The tests therefore check the same scripts a user runs, not a copy.
3. **Run.** The contract tests share one database. They don't clean up between tests, so each test makes its own unique data: fresh emails and PANs, and a unique surname for search. Tests that count rows compare before and after rather than expecting fixed totals.
4. **Drop.** When the run ends, the fixture sets the database to single-user (rolling back open connections) and drops it.

**When SQL Server isn't there**, the tests use `[SkippableFact]` and `[SkippableTheory]` (the `Xunit.SkippableFact` package) with `Skip.IfNot(SqlTestDatabase.Available, ...)`. The fixtures skip creating anything. The 62 SQL test runs (44 workflow contract, 3 seed, 4 database set-up, and from 2.0 7 knowledge, 1 trace and 3 lab contract) are then reported as **Skipped**, not failed, and the other 487 still run. The result then reads "Passed: 487, Skipped: 62". The availability check gives SQL Server a few seconds, so a very busy PC can also produce this; run `--filter "FullyQualifiedName~Sql"` again on its own. Only a result with 0 skipped shows that the SQL side was checked too.

## Browser checks

Two Python scripts drive Microsoft Edge through Playwright against a running copy of the app. They use the venv in
`..\AIWealthSimulator-env` and need the app on the seed data in Development:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Development"; $env:Hosting__LocalOnly = "true"; $env:ASPNETCORE_URLS = "http://127.0.0.1:5098"
dotnet run --no-launch-profile                      # in one window
..\AIWealthSimulator-env\venv\Scripts\python.exe tools\check_ui.py         # in another
..\AIWealthSimulator-env\venv\Scripts\python.exe tools\check_contrast.py
```

| Script | Checks | Last run |
|---|---|---|
| `tools/check_ui.py` | The JavaScript behaviour, one check per test case (TC-164 to TC-172 and TC-175): the theme menu, a reload and the computer's setting changing live, a second tab following; hide amounts on every page, after a reload and from Profile; Ctrl+K, the arrow keys, Enter, / and Esc; the live calculator, its range error and the form with JavaScript off; assisted-edit highlights with the masked account number; the compare tray; phone width (390px) on 16 pages; the AI drawer only for a ready client; the stepper states; and the Arthya page sharing the theme with the app. It types into forms but saves nothing. | 7 Oct 2026: 10 of 10 passed |
| `tools/check_contrast.py` | Every visible piece of text on 65 pages (public, five clients, the admin), in light and dark, against WCAG AA: 4.5:1, or 3:1 for large text. `--shots` saves the dark-mode screenshots. | 7 Oct 2026: every checked text meets AA |

Each prints PASS or FAIL with what it saw and exits with 1 when something fails. The first `check_ui.py` run found
two pages wider than a phone screen (Holdings and the admin dashboard); both were fixed in 1.3.1.

## What isn't covered

These have no automated test. The manual ones have steps in [college/TEST-CASES.md](college/TEST-CASES.md).

- **Form validation on the pages:** a password under 8 characters, the SIP form's day-of-month and 12-month checks, and the upload page's own 2 MB cut-off. The validator and service rules behind them are tested. Registration's other field errors (no digit, passwords that differ, a bad mobile) are tested through the page.
- **Some status moves** are allowed by the table but not tested one by one: Not started, In progress, Verification in progress, Changes requested or Verified to Rejected; Verified back to Verification in progress. Submitted to Rejected, Changes requested to Verification in progress (resuming the review) and Investment ready back to Verification in progress are tested through the services.
- **Admin list:** sorting by UCC, type and registration date, and moving to page 2. Sorting by name and the first page are tested.
- **Changing a nominee's id in a form post.** The service refuses another client's nominee, and that is tested on both stores, but not over HTTP. Goals, SIPs and documents are tested over HTTP.
- **Other wordings in mock mode.** Each kind of question is tested with one or two phrasings. Mock mode matches keywords, so a question worded differently may get the general notes instead.
- **The web pages over SQL Server.** The web tests run on the demo store. SQL is covered at the service level by the contract tests.
- **The browser itself, inside `dotnet test`.** No xUnit test runs a real browser; the web tests check that the markup, assets and JSON are right. What the JavaScript does with them is covered by the two browser-check scripts below, which run outside `dotnet test` because they need the app running and Edge installed. A screen reader is still tried by hand (part of TC-172).
- **The real model's answers** in `dotnet test`. The evaluation measures that, and it needs the local AI running.
- **The launcher's process handling** (start, health wait, stop). Only its arguments and folder finding are tested.
- Performance and load, and code coverage. (Text contrast is checked by `tools/check_contrast.py`; the rest of accessibility, such as screen readers, by hand.) The coverlet collector is installed but coverage isn't reported. Add `--collect "XPlat Code Coverage"` to get a report.

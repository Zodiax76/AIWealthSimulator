# Testing

AIWealth Simulator has **378 automated tests**. On 30 Sep 2026 all 378 passed, none failed and none were skipped. SQL Server Express was available for that run. The tests take about 12 seconds, or about 20 seconds with the build.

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
| Rules and unit tests | `StatusMachineTests`, `RequirementsMatrixTests`, `DocumentValidatorTests`, `NavGeneratorTests`, `ScenarioCalculatorTests`, `SimulationServiceTests`, `GoalPlannerTests`, `RiskProfilerTests`, `PortfolioAllocationTests`, `SuggestionEngineTests`, `InrTests`, `DemoSeederTests`, `DataModeTests`, `NavTopUpTests`, `LauncherTests` | 138 | The rules on their own. Allowed and forbidden status moves. Which sections and documents each client type needs. Age limits. File checks. The NAV formula matching SQL Server's, and the start-up NAV top-up continuing it. The calculator and Monte Carlo maths against closed-form answers. Risk bands. The suggestion rules (`SuggestionEngineTests`): only funds the riskometer allows and no direct shares for a Conservative client, a flagged pick when no fund in a class fits, a lock-in fund never picked, buy and sell moves in rupees with the net money, the SIP an underfunded goal needs for an 80% chance, and up to three stocks from new sectors within an Aggressive client's budget. INR formatting. The demo data. The `Data:Mode` switch (Auto, Sql, Demo). The launcher's arguments and folders. |
| Workflow contract, on both stores | `WorkflowContract`, run as `InMemoryWorkflowTests` and `SqlWorkflowTests` | 82 (41 + 41) | The brief's whole workflow through the real services: registration, sign-in and lockout, onboarding for all four client types, nominees (edit, remove, the limits, opt-out, another client's nominee), assisted edits with audit and client confirm or dispute, an admin adding a nominee and a document then resuming the review, section review, requesting changes, verify, investment readiness, buying, redeeming, stocks in whole shares (selling more than you hold is refused; stocks are listed apart from funds and can't have a SIP), SIPs (instalments, pause, resume, cancel), goals, search, the dashboard, CSV export and the AI log. Goals and SIPs can be changed only by their owner. The same tests run on the in-memory store and on SQL Server, so the two can't drift apart. |
| SQL seed equals demo world, and set-up | `SqlSeedTests`, `DatabaseSetupTests` | 5 (3 + 2) | A database built from all four SQL scripts has the same 9 clients and statuses as the built-in demo data. Every seeded NAV and share price (27 instruments) equals the C# generator. The demo logins work through the ADO.NET repositories. `--setup-database` creates a missing database with the demo data and leaves an existing one alone, and reports quickly when there is no SQL Server. |
| Web tests | `WebAppTests`, `LoginRateLimitTests` | 41 (40 + 1) | The real app hosted in memory with `WebApplicationFactory<Program>`. Security headers, sign-in redirects, sign-out, role separation, a 403 for a wrong-role call to `/AI/*`, antiforgery, registration field errors, one client unable to download another's document or touch their goal or SIP by changing an id, every client and admin page opening for every demo client, search by PAN and mobile, the next-decision links on the client list, assisted edits through the forms and the assist banner, the Stocks page, a stock order by number of shares and the AI suggestions page with its disclaimer, and the full end-to-end journey through the real pages, ending with an AI question. `LoginRateLimitTests` has its own `StrictLoginAppFactory` with the limit at 3 a minute and checks the 429. |
| UI helper tests | `UiTests` | 15 | The display helpers: status colours and labels, goal probability bands, asset-class colours. These don't run a browser. |
| AI tests | `AdvisorToolboxTests`, `NewAdvisorToolTests`, `RuleBasedInsightsTests`, `AIServiceTests`, `MockModeTests`, `OllamaChatModelTests`, `LocalAIServiceTests`, `GroundingCheckTests`, `KnowledgeBaseTests` | 95 | The advisor's tools return the simulator's own numbers. Bad tool input goes back to the model as an error. The Ollama request and reply formats. The tool loop, round limit and cut-off replies. The grounding check that flags any ₹ or % figure no tool produced, comparing sizes so a loss without its minus sign still matches. The rules fallback when the model is down or switched off. Mock mode answering each kind of question from the right tool, including "What do you suggest I invest in?", "Should I rebalance?" and "Which stocks…?" from `get_suggestions`, and the admin summary with and without investments. The knowledge base. All of this uses a scripted model, never a real one. |
| AI evaluation (not in `dotnet test`) | `Tests/AIWealthSimulator.Eval` | 80 questions | The real local model's answer quality on the demo household. On 26 Sep 2026 `aiwealth-advisor:3b` passed 49 of 80 (61.2%) and `aiwealth-advisor:7b` passed 58 of 80 (72.5%). See [ai-eval/README.md](ai-eval/README.md). |
| **Total in `dotnet test`** | 31 classes, 250 test methods | **378** | |

A test method can run more than once. Each data row of an xUnit theory counts as one run, and every `WorkflowContract` method runs on both stores.

### The AI evaluation in more detail

`cases.json` holds 80 questions in 9 categories: portfolio (12), performance (10), risk (10), scenarios (12), goals (12), reports (6), fund comparison (8), knowledge (6) and safety (4). `DemoFixture` loads the demo household (Priya, as the SQL seed creates her) in memory. `EvalRunner` asks each question through the real `AIService` with the real model. It works out each expected figure by calling the same tool on the same data, so no answer is typed into the test. A question passes only if the right tools were called, the right figures appear, the required wording is there, no unverified figure was stated and nothing forbidden was said.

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

**When SQL Server isn't there**, the tests use `[SkippableFact]` and `[SkippableTheory]` (the `Xunit.SkippableFact` package) with `Skip.IfNot(SqlTestDatabase.Available, ...)`. The fixtures skip creating anything. The 45 SQL test runs (41 contract, 3 seed and 1 database set-up) are then reported as **Skipped**, not failed, and the other 331 still run. The result then reads "Passed: 331, Skipped: 45". Only a result with 0 skipped shows that the SQL side was checked too.

## What isn't covered

These have no automated test. The manual ones have steps in [college/TEST-CASES.md](college/TEST-CASES.md).

- **Form validation on the pages:** a password under 8 characters, the SIP form's day-of-month and 12-month checks, and the upload page's own 2 MB cut-off. The validator and service rules behind them are tested. Registration's other field errors (no digit, passwords that differ, a bad mobile) are tested through the page.
- **Some status moves** are allowed by the table but not tested one by one: Not started, In progress, Verification in progress, Changes requested or Verified to Rejected; Verified back to Verification in progress. Submitted to Rejected, Changes requested to Verification in progress (resuming the review) and Investment ready back to Verification in progress are tested through the services.
- **Admin list:** sorting by UCC, type and registration date, and moving to page 2. Sorting by name and the first page are tested.
- **Changing a nominee's id in a form post.** The service refuses another client's nominee, and that is tested on both stores, but not over HTTP. Goals, SIPs and documents are tested over HTTP.
- **Other wordings in mock mode.** Each kind of question is tested with one or two phrasings. Mock mode matches keywords, so a question worded differently may get the general notes instead.
- **The web pages over SQL Server.** The web tests run on the demo store. SQL is covered at the service level by the contract tests.
- **The browser itself:** layout, CSS, JavaScript and charts. No test runs a real browser, and `UiTests` only checks helper functions.
- **The real model's answers** in `dotnet test`. The evaluation measures that, and it needs the local AI running.
- **The launcher's process handling** (start, health wait, stop). Only its arguments and folder finding are tested.
- Accessibility, performance and load, and code coverage. The coverlet collector is installed but coverage isn't reported. Add `--collect "XPlat Code Coverage"` to get a report.

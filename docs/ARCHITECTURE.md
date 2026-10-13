# Architecture

One ASP.NET Core MVC web application on .NET 10. There are no separate UI, business or data projects, and no Entity
Framework. The design behind it is in [DESIGN.md](DESIGN.md). This page explains how the code is put together.

## Layers

```mermaid
flowchart LR
    Browser -->|HTML forms and GET| Controllers
    Browser -->|fetch JSON + RequestVerificationToken header| AIController
    Controllers --> Services
    AIController --> AIService
    Services -->|static rules| Rules["ReadinessService · OnboardingRequirements<br/>OnboardingStatusMachine · ScenarioCalculator<br/>PortfolioAnalytics · PortfolioHealth · FundPerspective"]
    Services --> Interfaces["Repository interfaces<br/>(Data/Repositories.cs)"]
    AIService -->|tool calls| AdvisorToolbox --> SimulationService
    AIService -->|/api/chat on 127.0.0.1:11535| Local[(AIWealth Advisor<br/>private Ollama)]
    Interfaces -->|Data:Mode resolves to Sql| Sql["ADO.NET repositories<br/>SqlConnection · SqlCommand · SqlTransaction"] --> SqlServer[(SQL Server<br/>AIWealthSimulatorDB)]
    Interfaces -->|Data:Mode resolves to Demo| Demo[(DemoDataStore<br/>in memory)]
```

| Layer | Where | Responsibility | Rule |
|---|---|---|---|
| **Controllers** | `Controllers/` | HTTP: bind, check `ModelState`, call a service, pick a view or redirect, set `TempData["Success"]` or `TempData["Error"]` | No business rules. A client's id comes from the sign-in cookie, never from the request. |
| **ViewModels** | `ViewModels/` | Form inputs with DataAnnotations (`KycInput`, `BankInput`, `TradeInput`, `AssistInput` …), page models (`OnboardingPage` and its subclasses), `Ui` display helpers | Formats that a form can check (PAN, IFSC, PIN code, mobile) are validated here, and again in the service. |
| **Services** | `Services/` | Business rules and orchestration. Most return a `ServiceResult` whose message is written for the user. | No SQL and no `HttpContext`. Services depend on repository interfaces and `TimeProvider`. |
| **Rules and engine** | `ReadinessService`, `OnboardingRequirements`, `OnboardingStatusMachine`, `ScenarioCalculator`, `RiskProfiler`, `GoalPlanner`, `SimulationService`, `SuggestionEngine`, and from 1.3 `PortfolioAnalytics`, `PortfolioHealth`, `FundPerspective`, `GoalKinds` / `GoalCards` | Readiness checks, requirements by client type, allowed status moves, SIP and Monte Carlo maths (including the SIP needed for a target, `ScenarioCalculator.RequiredSip`), the rule-based suggestions (fund picks, rebalancing, SIP per goal, stock picks), and the 1.3 page figures: the portfolio value series, XIRR, today's change and movers, the five-check health score, a fund's reading against its peers, and goal cards | Pure and deterministic, with no I/O. The same input always gives the same output. |
| **Repository interfaces** | `Data/Repositories.cs` | Seven interfaces: `IUserRepository`, `IClientRepository`, `IOnboardingRepository`, `IAdminRepository`, `IInvestmentRepository`, `IReportRepository`, `IAiLogRepository` | Services see only these, so they can't tell which store is behind them. Version 1.3 adds one method, `IAdminRepository.GetActivityFeedAsync(ActivityFilter)` (see below). |
| **SQL repositories** | `UserRepository`, `ClientRepository`, `OnboardingRepository`, `AdminRepository`, `InvestmentRepository`, `ReportRepository`, `AiLogRepository`, plus `WorkflowSql` | Plain ADO.NET ([ADR-008](decisions/ADR-008-plain-ado-net.md)) with typed parameters (`AddParam`, `AddDecimal`) and `SqlTransaction` for multi-step writes. Stored procedures for the client search, dashboard counts, the portfolio and the four admin reports. `SqlDataAdapter` fills a `DataTable` for the transaction export. | SQL errors become `DuplicateValueException`, `BusinessRuleException` or `ConcurrencyException`, so nothing above this layer sees a `SqlException`. |
| **Demo store** | `DemoDataStore`, `DemoSeeder` | All seven interfaces in memory, seeded with the same data as `03_SeedDemoData.sql` | One lock (`_gate`) around every operation. Every read returns copies. It applies the same rules as the SQL constraints. |

A few read-only pages use repositories straight from the controller, because there is no rule to apply:
`ClientController.Dashboard` (profile, history and pending confirmations), `OnboardingController.Document` (the client's
own file) and `ReportsController.AdminExport` (it writes the admin activity row). `OnboardingPageBuilder` builds the
onboarding pages for both the client wizard and the admin's Assist Client screens. Everything that changes onboarding
or portfolio data goes through a service.

Version 1.3 adds three pieces that sit beside the layers rather than in them:

- **`SearchService`** (`ISearchService`, scoped) answers the Ctrl+K search behind `GET /Search`. It holds a fixed list
  of pages per role and scores each against the query (title starts with it, title contains it, or a keyword does).
  A client also gets funds and stocks from `IInvestmentRepository.GetSchemesAsync`; an admin gets clients from the
  same paged `IAdminRepository.SearchClientsAsync` that the client list uses (`usp_SearchClients` in SQL mode). The
  role decides what can be found, so a client can never find another client.
- **`AiDrawerViewComponent`** (`ViewComponents/`) renders the Ask AI drawer from `_Layout`. It returns nothing unless
  the user is a client whose onboarding is `InvestmentReady` (or was marked ready). It asks the local AI whether it is
  running at most every 30 seconds (an `IMemoryCache` entry, `ai-available`), because the check can take up to
  3 seconds, and passes the goal names to the `_Copilot` partial for its suggestion buttons.
- **The activity feed.** `IAdminRepository.GetActivityFeedAsync(ActivityFilter)` returns one page of a
  `SearchPage<ActivityRecord>`: workflow events and admin actions across all clients (or one), newest first. In SQL
  (`Data/AdminRepository.cs`) one query reads `ClientVerificationHistory` and `AdminActivityLog` as a `UNION ALL` in a
  CTE, joins the client's name and UCC, filters by client, date and event type with typed parameters, and pages with
  `COUNT(*) OVER ()` and `OFFSET/FETCH`. The demo store (`Data/DemoDataStore.cs`) does the same in LINQ.
  `ActivityFilter.Kinds` maps the page's kinds (status, review, assist, note, report, view) to event types; record
  views are left out unless asked for. `AdminService` uses it for `/Admin/Activity` and for the last 8 events on the
  admin dashboard. A `WorkflowContract` test checks both stores give the same answers. No table changed.

The onboarding workflow itself lives in three places:

- `OnboardingStatusMachine` holds the table of allowed status moves. Any move not in it is refused, whoever asks.
- `OnboardingRequirements` says which sections and documents apply to each client type, and what is still missing.
- `ReadinessService.Evaluate` turns a saved profile into the ten readiness checks. `CanVerify`, `CanMarkInvestmentReady`
  and `IsReadyToInvest` come from it. It is always worked out from saved data, never from the browser.

## Request flow (a): an admin-assisted edit

An admin corrects a client's bank details from Assist Client. The admin uses the same page and the same service method
as the client.

```mermaid
sequenceDiagram
    actor A as Admin
    participant AC as AssistController
    participant OS as OnboardingService
    participant CR as ClientRepository
    participant DB as SQL Server
    actor C as Client
    A->>AC: POST /Admin/Assist/42/Bank (Input.*, Assist.Reason, Assist.RequireClientConfirmation)
    AC->>OS: SaveBankAsync(42, input, Editor.Admin(userId, reason, requireConfirmation))
    OS->>OS: EditAsync: status checks, reason of 5+ characters, bank rules, Changes(...) gives FieldChange list
    OS->>CR: SaveBankAsync(42, bank, SectionEdit with AssistanceBatch)
    CR->>DB: one SqlTransaction: update ClientBankDetails, then WorkflowSql.ApplyEditAsync
    DB-->>CR: commit
    AC-->>A: redirect to /Admin/Client/42?tab=onboarding#Bank
    C->>C: dashboard lists the change under "please confirm"
    C->>OS: POST /Onboarding/Respond (batchId, confirmed, comment)
```

1. `AssistController` is `[Authorize(Roles = Roles.Admin)]` and attribute-routed at `Admin/Assist/{clientId:int}`. The
   client id is in the URL here because the admin chooses the client.
2. It builds an `Editor` with `Editor.Admin(User.GetUserId(), assist.Reason, assist.RequireClientConfirmation)`. The
   client's own wizard uses `Editor.Client(User.GetUserId())` and calls the same method.
3. `OnboardingService.EditAsync` is the one path every edit goes through. For an admin it:
   - refuses a `Rejected` application, and a reason shorter than 5 characters;
   - moves `NotStarted` to `InProgress`, or `Verified` / `InvestmentReady` back to `VerificationInProgress`. Changing
     verified details sends the account back for review and pauses investing.
4. The step's own checks run next. For the bank: an account type allowed for the client type, NRE/NRO matching the NRI
   details, and 9 to 18 digits. They are the same checks a client gets.
5. `Changes(...)` compares old and new values field by field and keeps only real changes, as
   `FieldChange(Field, OldValue, NewValue)` records. The account number is compared in masked form, so only the last 4
   digits are logged. An assisted save that changes nothing is refused with "Nothing was changed."
6. The service wraps them in an `AssistanceBatch(BatchId, Reason, RequiresClientConfirmation, Changes)` inside a
   `SectionEdit`. `ClientRepository.InTransactionAsync` writes the data, then calls `WorkflowSql.ApplyEditAsync`, in one
   `SqlTransaction`:
   - `OnboardingSectionStatus`: back to `PendingReview`, who last edited it, and `AwaitingClientConfirmation` if asked;
   - one `AdminAssistanceLog` row per changed field, with the old value, new value and reason;
   - a `ClientVerificationHistory` row (`AssistedEdit`), and the status move if there is one. The status update has
     `WHERE Status = @From`, so if another admin changed it first, the save fails with a `ConcurrencyException`.
7. The client sees pending batches on the dashboard (`OnboardingPageBuilder.PendingConfirmations`).
   `POST /Onboarding/Respond` calls `OnboardingService.RespondToAssistanceAsync`:
   - **Confirmed** clears the flag, so the section can be verified.
   - **Disputed** needs a comment. The section becomes `ChangesRequired`, with the client's comment as the remark.
8. `VerificationService.ReviewSectionAsync` refuses to verify a section that is still waiting for the client. Nothing
   in Assist Client can mark a section verified, show a password or sign in as the client.

## Request flow (b): a buy

1. `POST /Investment/Trade` passes the global `AutoValidateAntiforgeryToken` filter. `InvestmentController` is
   `[Authorize(Roles = Roles.Client)]`.
2. `TradeInput` is validated: `TransactionType` must be `Purchase` or `Redemption`, and `Amount` is 0 to ₹1 crore.
3. `PortfolioService.TradeAsync(ClientId, input)` checks, in order:
   1. `BlockedReason`: the status is `InvestmentReady` and a risk profile exists;
   2. the scheme exists and is active;
   3. for a stock, a whole number of shares (`Quantity`, at least 1) is given, and for a sale it is no more than the
      shares held. The amount is then set to shares × today's price, so the units bought are exactly the shares;
   4. for a purchase, the scheme minimum is met, and a scheme riskier than the profile needs `AcknowledgeRisk`.
4. `InvestmentRepository.ExecuteTradeAsync(TradeRequest)` opens one `SqlTransaction` (`ReadCommitted`):
   1. reads the latest NAV on or before today for an active scheme;
   2. reads the holding `WITH (UPDLOCK, HOLDLOCK)`, so two trades for the same client and scheme wait for each other
      instead of both reading the old units;
   3. `TradeMath.Buy` (or `TradeMath.Redeem`) works out the units at that NAV and the new average cost;
   4. updates or inserts `PortfolioHoldings`, inserts into `Transactions` (`OUTPUT INSERTED.TransactionId`) and, for a SIP
      instalment, moves `SIPPlans.NextInstalmentDate` on only if that instalment is still due;
   5. commits. Any failure rolls the whole trade back.
5. In demo mode, `DemoDataStore.ExecuteTradeAsync` does the same steps inside its lock.
6. The controller redirects to `/Investment/Holdings` with a success message, or shows the form again with the error.

## Dependency lifetimes

As registered in `Program.cs`:

| Lifetime | Registrations | Why |
|---|---|---|
| Singleton | `TimeProvider.System`, `IPasswordHasher<User>` → `PasswordHasher<User>`, `DataModeInfo`, `ISimulationService` → `SimulationService` | Stateless, or fixed at start-up |
| Singleton (SQL mode) | `IDb` → `SqlDb` | Holds only the connection string. ADO.NET pools the connections. |
| Scoped (SQL mode) | The seven repositories: `UserRepository`, `ClientRepository`, `OnboardingRepository`, `AdminRepository`, `InvestmentRepository`, `ReportRepository`, `AiLogRepository` | One per request |
| Singleton (demo mode) | `DemoDataStore` (built by `DemoSeeder.CreateSeeded`), registered behind all seven repository interfaces | One shared in-memory store for the whole run |
| Scoped | `IAuthService` → `AuthenticationService`, `IOnboardingService`, `IVerificationService`, `IAdminService`, `IPortfolioService`, `IReportService`, `IAIService`, `ISearchService` → `SearchService`, `OnboardingPageBuilder` | One per request, because they use the repositories |
| Singleton (framework) | `IMemoryCache` (`AddMemoryCache`) | Holds `AiDrawerViewComponent`'s "is the local AI running" answer for 30 seconds |
| Typed HTTP client | `IChatModel` → `OllamaChatModel` via `AddHttpClient`, with the base address and timeout from `LocalAiOptions` | The HTTP client factory pools connections to the local model |
| Hosted service | `NavTopUpService` | At start-up, adds synthetic NAVs for any business days since the seed. It opens its own scope. |
| Options | `LocalAiOptions` from the `LocalAi` section | Model, address, timeout, tool rounds |

The rule classes (`ReadinessService`, `OnboardingRequirements`, `OnboardingStatusMachine`, `ScenarioCalculator`,
`GoalPlanner`, `RiskProfiler`, `SuggestionEngine`, `PortfolioAnalytics`, `PortfolioHealth`, `FundPerspective`, `GoalKinds`,
`GoalCards`, `GroundingCheck`, `KnowledgeBase`, `DocumentValidator`, `Csv`, `RuleBasedInsights`) are static, so they
aren't registered. `PortfolioService` calls the 1.3 ones in `GetPerformanceAsync` (value series, XIRR, today's
change), `GetInsightsAsync` (health check and movers) and `GetSchemeAsync` (the fund's AI perspective);
`InvestmentController.Goals` builds the goal cards with `GoalCards.Build` from the planner's figures.

`TimeProvider` is injected wherever a date matters. `IndiaTime.Today(clock)` gives today's date in India (UTC+5:30),
so an 18th birthday counts from midnight in India. Tests pin the clock.

## Data mode and the launcher

At start-up `DataModes.Resolve` reads `Data:Mode`:

| `Data:Mode` | Store |
|---|---|
| `Sql` | SQL Server, from the `WealthDb` connection string |
| `Demo` | `DemoDataStore` |
| `Auto` (the default, also when empty) | SQL Server if `SqlProbe.CanConnect` opens a connection within 3 seconds, otherwise demo data |

Any other value stops start-up with an error. The chosen mode is logged and shown in `/health/details`.

In SQL mode the app also checks, at start-up, that the database has this version's stored procedures
(`SqlProbe.ProceduresAreCurrent` looks in the definition of `usp_SearchClients` for the newest change: the
`@CreatedFrom` parameter and the `'AwaitingReview'` filter). If not, it reruns `SQL Scripts/04_StoredProcedures.sql`
in the database the `WealthDb` connection string names (`DatabaseSetup.RefreshConfiguredDatabaseAsync`) and logs "Updated the
database's stored procedures to this version (script 04; no data changed)". Script 04 is all `CREATE OR ALTER`, so
this never touches a table or a row; `--setup-database` does the same for a database that is already there. A failure
is logged as a warning and the app carries on. In demo mode
the layout shows a banner, because demo changes are lost when the server stops. See
[ADR-007](decisions/ADR-007-one-exe-launcher-and-demo-data.md).

```mermaid
flowchart LR
    Exe[AIWealthSimulator.exe<br/>launcher] -->|starts if not running| AI[LocalAI\runtime\ollama.exe<br/>127.0.0.1:11535]
    Exe -->|starts, Hosting__LocalOnly=true| Server[server\AIWealthSimulator.exe<br/>127.0.0.1:5080]
    Exe -->|waits for /health, reads /health/details| Server
    Exe -->|opens| Browser
    Server --> AI
    Job[[Windows job object<br/>kill on close]] -.holds.-> AI
    Job -.holds.-> Server
```

- The launcher (`Launcher/`) puts only the processes it starts into its job object (`ChildProcessJob`). When the
  launcher ends in any way (window closed, Ctrl+C or a crash), Windows closes the job and ends them.
- `--stop` closes this folder's launcher windows first (so they don't report a crash), then stops the server and the local AI started from this folder; `Stop AIWealthSimulator.cmd` / `.command` run it. `--port` changes the port (default 5080).
  `--no-browser` skips opening the browser.
- `Hosting:LocalOnly` turns off HTTPS redirection and HSTS, and lets the cookie follow the request scheme, because the
  site is served over plain http on `127.0.0.1` only.

## Security

| Concern | Measure |
|---|---|
| Passwords | ASP.NET Core `PasswordHasher<User>` (PBKDF2, salted). A hash in an old format is upgraded at sign-in. No ASP.NET Identity ([ADR-005](decisions/ADR-005-cookie-auth-without-identity.md)). |
| Changing and resetting passwords (1.3) | `POST /Account/ChangePassword` needs the current password and is rate limited (`login`). The simulator sends no email, so a forgotten password is reset by an admin (`POST /Admin/ResetPassword`): `AuthenticationService.ResetClientPasswordAsync` makes a temporary password (a word, four digits and "!"), stores only its hash, shows it to that admin once through `TempData`, and logs the reset as an `AdminActivityLog` "Note". Only client logins can be reset. |
| Two sign-in pages | `/Account/ClientLogin` and `/Account/AdminLogin`. The page decides the role, never a form field. The right password on the wrong page gets the same "Email or password is incorrect." and doesn't count as a failure. `/Account/Login` redirects to the client page. |
| Account enumeration | One message for an unknown email, a wrong password and the wrong page. An unknown email is still checked against a dummy hash, so it takes as long as a wrong password. (Registration does say when an email is taken.) |
| Lockout | `AuthenticationService.MaxFailedAttempts` (5) wrong passwords lock the account for `LockoutPeriod` (15 minutes). |
| Login rate limit | The `login` policy allows `Security:LoginAttemptsPerMinute` attempts a minute per IP address (default 10, fixed window). It covers both sign-in POSTs and registration. Over the limit gives `429`. |
| Cookie | `aiw.auth`, HTTP-only, SameSite=Lax, 8 hours with sliding expiry. Secure-only, except in Development or under `Hosting:LocalOnly`. |
| Where the login redirect goes | `OnRedirectToLogin` looks at the path. `/Admin…` and `/Reports/Admin…` go to `/Account/AdminLogin`. `/AI…` gets a plain `401`, because it is called by `fetch`. Everything else goes to `/Account/ClientLogin`. Each redirect carries a `ReturnUrl`, which is used after sign-in only if `Url.IsLocalUrl` accepts it. |
| Wrong role | `OnRedirectToAccessDenied` also looks at the path. `/AI…` gets a plain `403`, because a script reads the reply and can't use an HTML page. Everything else goes to `/Account/AccessDenied`. |
| Revoked access | `OnValidatePrincipal` looks the user up on every request. A disabled account, or a changed role, is signed out at once. |
| Role authorisation | `AdminController` and `AssistController`: `[Authorize(Roles = Roles.Admin)]`. `ClientController`, `OnboardingController` and `InvestmentController`: `[Authorize(Roles = Roles.Client)]`. `ReportsController` and `AIController`: `[Authorize]` on the class and a role on each action. `SearchController`: `[Authorize]`, and `SearchService` decides what each role can find. `HomeController` and `AccountController` are public, except `POST /Account/Logout`, `/Account/Profile` and `POST /Account/ChangePassword` (`[Authorize]`). There are no named policies. |
| Client id | Never read from the browser for a client. See the code below. Admin actions take a client id in the URL, but only admins can reach them, and opening a client, viewing a document or exporting a report is written to the admin activity log. |
| CSRF | A global `AutoValidateAntiforgeryTokenAttribute` filter checks every POST. JavaScript sends the token in the `RequestVerificationToken` header. |
| Headers | `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`, and HSTS outside Development (not under `Hosting:LocalOnly`). |
| CSP | `default-src 'self'; img-src 'self' data: blob:; style-src 'self' 'unsafe-inline'; script-src 'self'; frame-ancestors 'none'; form-action 'self'`. There is no inline script: chart data travels in `data-chart` attributes, and the theme is set by `wwwroot/js/theme.js`, a file loaded in `<head>`. The Inter font and Bootstrap Icons are served from `wwwroot/lib`, so the policy needs no font or style CDN. Only `/demo/*` (the one-file Arthya dashboard) allows inline script and Google Fonts, and its `connect-src` adds only the local AI's address. |
| Error pages | Outside Development, an exception goes to `/Home/Error`, which shows no technical detail. `UseStatusCodePagesWithReExecute("/Home/Status/{0}")` gives a 404, a 403 or a 429 a friendly page instead of a blank one, keeping the status code. |
| Document uploads | `FormOptions.MultipartBodyLengthLimit` is 3 MB, and the upload actions have `RequestSizeLimit(3 MB)`. `OnboardingController.ReadAsync` refuses more than 2 MB. `DocumentValidator.Check` decides the type from the first bytes (`%PDF`, JPEG `FF D8 FF`, the PNG signature), never from the name or the browser, and the extension must match what it found. `SafeFileName` drops folders, control and reserved characters and keeps at most 200 characters. Only document types needed for the client type are accepted. |
| Downloads | A client's `Document(id)` query includes their own client id. An admin's `Document(clientId, id)` is logged. |
| CSV exports | `Csv.Field` puts a `'` in front of any cell that starts with `=`, `+`, `-` or `@` and isn't a number, so a spreadsheet never runs it as a formula. |
| SQL injection | All SQL uses typed parameters. The search's sort column is picked from a fixed list. |
| Two admins at once | Every status update has `WHERE Status = @From`. The second admin gets "This application changed while you were looking at it." |
| Sensitive data | Only the last 4 digits of a bank account number are stored, and the audit log shows it masked. PAN, UCC and bank data are synthetic. The AI runs on this PC, so no data goes to an outside service. |
| AI cost | The `ai` policy: 12 calls a minute per signed-in user (keyed on the user id, because `UseRateLimiter` runs after `UseAuthentication`). `Ask` has a 64 KB body limit (`413` above it). The question is 2 to 1,000 characters. `ChatHistory.Sanitize` keeps the last 12 turns, 4,000 characters each and 16,000 in total. At most `LocalAi:MaxToolRounds` (5) tool rounds per answer. |

How controllers get the client id: `AuthenticationService.CreatePrincipal` adds an `aiw:client_id` claim
(`AppClaims.ClientId`) at sign-in, and controllers read it back with an extension method.

```csharp
// Services/AuthenticationService.cs
public static int? GetClientId(this ClaimsPrincipal principal) =>
    int.TryParse(principal.FindFirstValue(AppClaims.ClientId), out var id) ? id : null;

// Controllers/InvestmentController.cs
private int ClientId => User.GetClientId()!.Value;

// Controllers/OnboardingController.cs
private int ClientId => User.GetClientId() ?? throw new InvalidOperationException("Signed-in client has no client id.");
private Editor Me => Editor.Client(User.GetUserId());
```

`AIController.Ask` and `Insights`, `ClientController.Dashboard` and `ReportsController.Index` and `Export` also use
`User.GetClientId()!.Value`. No client action takes a client id parameter.

## The AI co-pilot

The design goal is **answers you can check**. The AI explains; it never calculates, buys, sells or approves.

The model is AIWealth Advisor, a private Ollama instance on `http://127.0.0.1:11535`:

- It has its own engine in `LocalAI\runtime\`, its own models (`aiwealth-advisor:3b` and `:7b`; `appsettings.json`
  uses `:7b`) and its own port.
- It is separate from any other Ollama on the PC, which usually uses port 11434.
- It accepts browser calls only from `http://localhost` and `http://127.0.0.1` pages.

See [ADR-006](decisions/ADR-006-private-local-model.md), [ADR-002](decisions/ADR-002-ground-ai-in-simulator-tools.md)
and [LocalAI/README.md](../LocalAI/README.md).

```mermaid
sequenceDiagram
    participant U as Browser
    participant C as AIController
    participant S as AIService
    participant T as AdvisorToolbox
    participant M as AIWealth Advisor (local)
    U->>C: POST /AI/Ask {question, history}
    C->>S: AskAsync(clientId from cookie, userId, question, sanitised history)
    S->>M: system prompt + history + question + 12 tool schemas
    M-->>S: tool_calls: project_goal {goal_id: 1}
    S->>T: Execute("project_goal", json)
    T-->>S: {probability_percent, required_monthly_sip_for80_percent, ...}
    S->>M: role "tool" result
    M-->>S: final text
    S->>S: GroundingCheck.FindUnsupportedFigures
    S->>S: write an AIAnalysisLogs row
    S-->>C: AdvisorReply {text, source "local", toolCalls[], model, unverifiedFigures[]}
    C-->>U: JSON, each tool call shown as an expandable line
```

**Tools.** `AdvisorToolbox.Definitions` offers twelve tools. All of them only read data.

| Tool | What it gives the model |
|---|---|
| `get_portfolio` | Value, invested amount, unrealised and realised gain, holdings (each with its return and share of the total gain), allocation, SIP plans, goals with `goal_id`, and the model mix for the risk profile |
| `get_transactions` | The simulated ledger, newest first, optionally one type (`Purchase`, `SIP`, `Redemption`), 1 to 50 rows, with totals |
| `scheme_performance` | 1-month, 6-month, 1-year and 3-year returns from the synthetic NAV history, for one fund or every fund held |
| `get_onboarding_status` | Status, percent complete, next action, and each section's missing items, review status and admin remarks |
| `sip_calculator` | The deterministic SIP calculator (`ScenarioCalculator`) with a return the client assumes: invested, final value, gain, year by year |
| `project_goal` | Monte Carlo (2,000 paths) for one saved goal, with what-ifs: extra SIP, return haircut, model mix. Includes the SIP needed for an 80% chance. |
| `simulate_sip` | The likely range (p10, median, p90) for any SIP or lump sum without a saved goal |
| `stress_test` | One shock (`EquityCrash`, `RateShock`, `RupeeFall`, `Stagflation`) applied to the holdings, by asset class |
| `risk_metrics` | Expected return, volatility, 1-year 95% value at risk, equity against the profile's ceiling, largest holding, exposure by category and riskometer, data limitations |
| `compare_funds` | Two or three schemes side by side: category, riskometer, expense ratio, NAV, minimum, suitability, amount held, 1-year return |
| `lookup_knowledge` | Approved explanations from `KnowledgeBase` (riskometer, SIP, NAV, ELSS, capital gains …) |
| `get_suggestions` | The output of `SuggestionEngine.Build`: a fund for each asset class of the profile's model mix with the reason, rebalancing buys and sells in rupees with a note, the SIP each goal needs for an 80% chance, stock picks with share counts (Growth and Aggressive only) and the "not investment advice" disclaimer. It takes no input. |

**Suggestions.** `SuggestionEngine` is a static rule class, like `ReadinessService`. `PortfolioService.GetSuggestionsAsync`
gives it the portfolio, the whole catalogue (funds and stocks), each instrument's returns from
`PortfolioService.ReturnsAsync` (1, 6, 12 and 36 months from the synthetic price history) and `ISimulationService`
for the goal SIPs. `/Investment/Suggestions` renders the result; the `get_suggestions` tool serialises the same
result for the model. The rules are in [DESIGN.md §10.1](DESIGN.md#101-ai-suggestions-version-12-beyond-the-brief-r172).
The model is told to use the tool for "what should I buy or invest in", "which fund or stock suits me", "should I
rebalance" and "how much SIP should I do", and only explains what it returns.

- **Small-model friendly.** The system prompt has numbered rules and a tool guide. Tool output is snake_case JSON with
  `_text` fields (for example `"₹5.08 L"`) and `_meaning` fields. Small models misread these far less than raw numbers.
- **Grounding check.** `GroundingCheck.FindUnsupportedFigures` finds every ₹ amount and percentage in the answer and
  matches it to a number in a tool output or the question, allowing for the rounding shown. It compares sizes, because
  text never carries the sign: "a fall of ₹1.93 L" matches an impact of -193126. Anything unmatched is returned in
  `unverifiedFigures`, and the chat shows "Check these figures".
- **Robust calls.** `OllamaChatModel` also accepts a tool call written as text inside `<tool_call>` tags or a JSON code
  block, but only for tools it was offered. A reply cut off at the length limit (`done_reason: "length"`) never runs its
  tools. A tool error (unknown goal, bad JSON, out-of-range what-if) goes back to the model as a tool result instead
  of throwing.
- **Rules fallback (mock mode).** Used at once if `LocalAi:Enabled` is false or no model is set. If the model is on but
  can't be reached (`LocalModelUnavailableException`), the reply also says how to start it (`LocalAI\start-ai.ps1`).
  Either way `source` is `"rules"`.
  - A question goes to `RulesAssistant.Answer`. Keyword rules work out what was asked and call the same read-only
    tools the model would: `sip_calculator` for a SIP what-if with a return, `simulate_sip` for one without,
    `lookup_knowledge` for "What is ...?", `get_suggestions` for "suggest", "recommend", "should I rebalance", "what
    should I invest in" or "which stocks", `stress_test` for a crash or shock, `project_goal` for goals (only the goal
    named, if one is), `get_transactions`, `get_onboarding_status`, `scheme_performance` for past returns,
    `risk_metrics` for risk, and `get_portfolio` for value and gains. The answer is written from the tool outputs, so
    every figure is still one the server computed, and the tool calls and the grounding check come back as usual.
  - A question it can't place, and the portfolio review (`/AI/Insights`), get the `RuleBasedInsights` notes: readiness,
    an empty portfolio, equity above the profile's ceiling, cash drag, one scheme above 35%, realised gains and goal
    probability bands. For a question, a list of what mock mode can answer follows.
- **AI logs.** Every request writes an `AIAnalysisLogs` row through `IAiLogRepository`: the feature (`ClientAssistant`,
  `Insights` or `AdminSummary`), the mode (`LocalModel` or `Mock`), model, question, answer, tools used, the number of
  unverified figures and the time taken. A failed log write never fails the answer. Admins see the last 10 on the
  client's "AI log" tab.
- **Admin summaries.** `POST /AI/ClientSummary/{id}`, for admins only. `RuleBasedInsights.SummariseOnboarding` builds
  the facts from the saved record: status and percent complete, incomplete sections and what they miss, requested
  changes with their remarks, changes waiting for the client, sections verified, unmet readiness checks and the last
  activity. Once the client is investment-ready, or has any transactions, `SummariseInvestments` adds the portfolio
  value, number of schemes, amount invested, unrealised and realised P&L, the largest holding, active SIPs and the
  latest transaction. In mock mode those facts are the answer. The model gets **no tools** and only rewrites them into
  a short briefing; they appear in `toolCalls` as `get_onboarding_record`. The page labels it "check before acting", and it can't
  approve anything.
- **Evaluation.** `Tests/AIWealthSimulator.Eval` scores a model on a fixed question set. See
  [ai-eval/README.md](ai-eval/README.md).

## The AI platform (version 2.0)

Three subsystems added for the professor's brief, each inside the existing app (design:
[02-STAGE2-DESIGN.md](ai-platform/02-STAGE2-DESIGN.md)).

```mermaid
flowchart LR
    Q[Question] --> PRE[Pre hooks<br/>validate · authorise · injection · redact · route]
    PRE --> RET[Retrieval<br/>vector + BM25, RRF, floor, MMR] --> BUD[Token budget]
    BUD --> GEN[Generation<br/>tool loop with ToolPolicy per call,<br/>or cited JSON answer]
    GEN --> POST[Post hooks<br/>schema · citations · figures · identifiers · policy]
    POST -->|pass| A[Answer + trace]
    POST -->|block| F[Fallback: rules answer or abstention] --> A
    KB[(KnowledgeChunks VECTOR 768)] --- RET
    ING[Ingestion: validate, extract, chunk, scan, embed, version] --> KB
```

- **RAG** (`Services/Rag`, [ADR-012](decisions/ADR-012-rag-in-sql-server-with-citation-validation.md)):
  `DocumentIngestion` reads `KnowledgeBase/` at start-up (`KnowledgeStartupIngestion`) and on demand; `Retriever`
  searches SQL Server's `VECTOR_DISTANCE` and BM25; `GroundedAnswers` holds the prompt, the JSON schema, the validator
  and the extractive fallback. The demo store does the same in memory.
- **Middleware** (`Services/Pipeline`, [ADR-013](decisions/ADR-013-ai-middleware-hook-pipeline.md)): every
  `AIService` entry point builds an `AiRequestContext` and runs `IAiPipeline`; the tool loop asks
  `CheckToolAsync` before each call. Hooks are scoped services, registered in order in `Program.cs`.
- **AI Laboratory** (`Controllers/AiLabController.cs`, `Services/AiLab`): reads the knowledge base and traces, and
  `ArtifactSync` imports training run folders and evaluation reports into script 06's tables before each page.
- **Models**: all served by the project's own Ollama (port 11535): the copilot (`LocalAi:Model`), the embedder
  (`Rag:EmbeddingModel`) and, once trained, the tutor (`LocalAi:TutorModel`). The MLP classifier runs in C# from its
  exported weights.

## Front end

- **Bootstrap 5.3** grid and forms, with the design system in `wwwroot/css/site.css`: colour, type, radius, shadow and
  motion tokens on `:root`, a dark value for each under `[data-bs-theme="dark"]`, and every component built from them
  ([DESIGN.md §15](DESIGN.md#15-design-system-13), [ADR-011](decisions/ADR-011-design-system-and-sidebar-layout.md)).
  Version 1.3 removed the template's scoped `_Layout.cshtml.css`. Asset classes have fixed colours (`Ui.AssetColor`,
  `Ui.AssetHex`), and status pills always pair a colour with a word.
- **Fonts and icons.** Inter (`wwwroot/lib/inter`) and Bootstrap Icons (`wwwroot/lib/bootstrap-icons`), self-hosted
  with their licences.
- **Layout.** `_Layout.cshtml` has the signed-in sidebar (`_Sidebar.cshtml`, one grouped list per role) and top bar,
  the signed-out top bar, the toast region, the confirm dialog, the search modal, and
  `@await Component.InvokeAsync("AiDrawer")`. Sign-in pages use `_AuthLayout.cshtml`. Shared partials: `_Stepper`,
  `_EmptyState`, `_ValueChart`, `_BrandMark`, `_Copilot`.
- **jQuery Validation** (unobtrusive) shows form errors at once, from the same DataAnnotations the server checks.
- **`wwwroot/js/theme.js`** is the only script in `<head>`. Before the page draws, it sets `data-bs-theme` from the
  saved choice (`localStorage` `aiw-theme`) or the computer's setting, and adds `hide-amounts` to `<html>` if that was
  chosen. It exposes `window.AIW` (`theme`, `setTheme`, `amountsHidden`, `setAmountsHidden`) and fires `aiw:theme` and
  `aiw:amounts` events. It is a file because the CSP allows no inline script.
- **`wwwroot/js/site.js`** (at the end of `<body>`) does everything else. Every page works without it; it only makes
  pages friendlier:
  - the AI assistant (`#copilot`, in the drawer or on a page). It calls `/AI/Insights` and `/AI/Ask`, keeps the last
    12 turns, escapes all model output before applying minimal Markdown (paragraphs, bullets, bold), and frames each
    answer as What I found / Data behind this (each tool call, and any unverified figures) / Important limitation.
    `data-ask-ai="a question"` buttons open the drawer and ask; where there is no drawer they are hidden;
  - hide amounts: wraps each ₹ figure in `<span class="amt">` once and swaps it for `₹ ••••` and back;
  - the theme menu and the Profile page's theme and privacy choices;
  - Ctrl+K (or /) search: a debounced `fetch` to `/Search?q=`, results grouped by kind, arrow keys and Enter;
  - small page behaviours: the `data-confirm` dialog, success toasts that close after 6 seconds, tooltips, a busy
    spinner on the submit button, `data-print`, `data-auto-submit` filter forms, goal presets, the explorer's compare
    tray, the assisted-edit "Was: …" highlighting and change list, and the admin's `data-ai-summary` button;
  - the charts, and the live SIP calculator, which asks `/Investment/CalculatorData` again (debounced) as the inputs
    change and redraws its figures, chart and table.
- **Charts** ([ADR-009](decisions/ADR-009-chartjs-for-data-charts.md)). Chart.js 4.5.0 is vendored at
  `wwwroot/lib/chartjs/chart.umd.min.js`, with no CDN. The layout loads it only when a view sets
  `ViewData["Charts"] = true`. Each chart is a `<canvas data-chart='…'>`. The view writes its JSON with
  `JsonSerializer.Serialize`:
  - `type`: `line`, `bar` or `doughnut`;
  - `labels`, and `series` (each with `label`, `data`, and optional `colour` (a hex value, or `"accent"` to follow the
    theme), `colours`, `fill`, `dashed`);
  - `money`, `percent`, `fromZero`, `stacked` and `legendOff` flags, and optional `ranges` (the first index for each
    range button, chosen by `data-range` on the canvas).

  `site.js` turns each one into a chart, with colours read from the CSS tokens, rupee tooltips (masked when amounts
  are hidden) and no animation when the user prefers reduced motion. It redraws every chart when the theme changes.
  Charts appear on the admin dashboard (funnel, client types, verification status, registrations by month), the client
  dashboard and holdings (value over time, allocation), the scheme page (NAV), compare (growth of 100), the SIP
  calculator (principal and growth), the client report (allocation) and the admin reports (AUM, funnel).
- **Server-rendered.** The planner's fan chart (`_FanChart`) is still SVG drawn in Razor. The planner's allocation bar
  (`_AllocationBar`) and the stress-test bars are HTML with inline widths. None of these need JavaScript. This is what
  remains of [ADR-004](decisions/ADR-004-server-rendered-svg-charts.md).
- **Culture.** Fixed to `en-IN`. Money uses the `Inr` helper: `₹1,00,000` grouping, and `₹4.50 L` / `₹2.50 Cr` for
  headlines.

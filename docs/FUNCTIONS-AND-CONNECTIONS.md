# Functions and connections

This page explains which functions AIWealthSimulator uses, what each one does, and how they call each other. It is
written for the viva, for examiners and for anyone who works on the code later. The code is the source of truth: if
this page and the code ever disagree, the code is right.

Related pages: [ARCHITECTURE.md](ARCHITECTURE.md) (the layers and security), [ROUTES-AND-API.md](ROUTES-AND-API.md)
(every URL), [DATABASE.md](DATABASE.md) (every table), [SIMULATION-ENGINE.md](SIMULATION-ENGINE.md) (the maths) and
[LocalAI/README.md](../LocalAI/README.md) (the local AI).

## Contents

1. [What AIWealthSimulator is](#1-what-aiwealthsimulator-is)
2. [The big picture](#2-the-big-picture)
3. [Key journeys, end to end](#3-key-journeys-end-to-end)
4. [Module by module](#4-module-by-module)
5. [Cross-cutting pieces](#5-cross-cutting-pieces)
6. [Tests](#6-tests)

---

## 1. What AIWealthSimulator is

AIWealthSimulator is an educational web application that imitates an Indian mutual-fund platform. A client registers,
completes a seven-step onboarding (KYC, personal details, nominees, bank, documents, review), and an admin (called
"operations" in the app) reviews and verifies the application. Once the admin marks the client "investment ready",
the client can place simulated buy, sell and SIP orders on synthetic funds and stocks, plan goals with a Monte Carlo
simulation, run stress tests and download reports. A private AI assistant, AIWealth Advisor, runs on the same PC and
explains the client's numbers, but it never calculates, buys, sells or approves anything itself. Every person, price
and document in it is made up.

**How to read this page.** Section 2 shows the layers on one diagram. Section 3 follows real user actions through the
code, one call per line, so you can see how the parts connect. Section 4 is the reference: every folder and class,
with a table of its methods, who calls them and what they call. Section 5 covers the things every layer shares
(settings, security, dates, money, errors, audit). Section 6 summarises the tests.

File links go from this `docs` folder to the code, for example [OnboardingService.cs](../Services/OnboardingService.cs).
In the tables, "Called by" names the caller. "HTTP: GET /Client/Dashboard" means the browser calls it through that URL,
"DI" means the ASP.NET Core dependency-injection container creates or calls it, and "views" means Razor pages use it.

### Words used on this page

| Word | Meaning here |
|---|---|
| **ASP.NET Core MVC** | Microsoft's web framework. **M**odels hold data, **V**iews are the HTML pages (Razor `.cshtml` files), **C**ontrollers receive each web request and decide what to do. |
| **Controller / action** | A controller is a class in `Controllers/`. Each public method on it is an *action*, reached by a URL such as `/Investment/Trade`. |
| **Service** | A class in `Services/` that holds the business rules (who may do what, and when). Controllers call services; services never touch HTML. |
| **Repository** | A class that loads and saves data, and nothing else. Services talk to repository *interfaces* (`IClientRepository` and others), so they don't know which store is behind them. |
| **ADO.NET** | .NET's low-level database library: open a `SqlConnection`, create a `SqlCommand` with SQL text and typed parameters, read rows with a `SqlDataReader`. This project uses it directly, with no ORM (no Entity Framework, no Dapper). |
| **SqlTransaction** | Groups several SQL statements so that they all succeed or none do (commit or roll back). |
| **Stored procedure** | A named block of SQL saved inside SQL Server (`dbo.usp_...`). The app calls it by name instead of sending the SQL each time. |
| **Demo data store** | `DemoDataStore`, an in-memory copy of the whole database used when SQL Server isn't available, and by the tests. |
| **Dependency injection (DI)** | ASP.NET Core creates the objects a class needs (listed in its constructor) from the registrations in `Program.cs`. "Scoped" means one per web request; "singleton" means one for the whole run. |
| **View model** | A class in `ViewModels/` shaped for one page or one form, for example `KycInput` or `PortfolioViewModel`. |
| **Partial view** | A piece of a page reused by several views, named with a leading underscore (`_Stepper.cshtml`). |
| **View component** | A small class with its own view, which a layout can drop into any page. This app has one: `AiDrawerViewComponent`. |
| **TimeProvider** | .NET's replaceable clock. Services ask it for "now" instead of calling `DateTime.Now`, so tests can pin the date. |
| **Antiforgery token** | A hidden value in every form (or a `RequestVerificationToken` header for scripts) that proves a POST came from this site's own page. |
| **CSP** | Content Security Policy: a response header that tells the browser which scripts and styles it may run. Here it forbids inline scripts. |
| **NAV** | Net Asset Value: the price of one unit of a fund on a day. Here every NAV is synthetic, made by a formula. |
| **SIP** | Systematic Investment Plan: a fixed amount invested every month. |
| **Monte Carlo** | Running the future thousands of times with random returns and counting how often a goal is reached. |
| **Mock mode** | How the AI features answer when the local model is switched off or not running: from fixed rules and the same tools, marked `source: "rules"`. |

---

## 2. The big picture

The whole app is one ASP.NET Core MVC project. A request passes down the layers and the answer comes back up.

```mermaid
flowchart TD
    Browser["Browser<br/>Razor pages + wwwroot/js/site.js"] -->|"GET pages, POST forms"| Controllers
    Browser -->|"fetch JSON: /AI/*, /Search, /Investment/CalculatorData"| Controllers
    Controllers["Controllers/<br/>bind, validate, redirect"] --> Services
    Controllers -->|"build page data"| ViewModels["ViewModels/ + Views/<br/>OnboardingPageBuilder, partials"]
    ViewComponent["ViewComponents/AiDrawerViewComponent"] --> Services
    Services["Services/<br/>business rules, ServiceResult"] --> Rules["Static rule classes<br/>ReadinessService, OnboardingRequirements,<br/>OnboardingStatusMachine, ScenarioCalculator,<br/>SuggestionEngine, PortfolioAnalytics ..."]
    Services --> Interfaces["Repository interfaces<br/>Data/Repositories.cs"]
    Services -->|"AIService"| Toolbox["AdvisorToolbox<br/>12 read-only tools"]
    Toolbox --> Sim["SimulationService<br/>Monte Carlo, stress tests"]
    Services -->|"IChatModel / OllamaChatModel<br/>POST /api/chat"| AI[("AIWealth Advisor<br/>LocalAI, 127.0.0.1:11535")]
    Interfaces -->|"Data:Mode = Sql"| SqlRepos["SQL repositories<br/>UserRepository, ClientRepository ...<br/>WorkflowSql, Db.cs helpers"]
    Interfaces -->|"Data:Mode = Demo"| Demo[("DemoDataStore<br/>in memory, seeded by DemoSeeder")]
    SqlRepos -->|"ADO.NET: SqlCommand, SqlTransaction,<br/>stored procedures usp_*"| Db[("SQL Server<br/>AIWealthSimulatorDB")]
    Launcher["Launcher/ (AIWealthSimulator.exe)"] -->|"starts"| AI
    Launcher -->|"starts, reads /health/details"| Program["Program.cs<br/>start-up, DI, pipeline"]
    Program --> Controllers
```

| Layer | Folder | What it does | What it may call |
|---|---|---|---|
| Start-up | [Program.cs](../Program.cs) | Reads settings, picks SQL or demo data, registers every class for DI, sets up security and the request pipeline. | `DataModes`, `SqlProbe`, `DatabaseSetup`, `DemoSeeder` |
| Controllers | [Controllers/](../Controllers) | Receive a request, check the form (`ModelState`), call one service method, then show a view or redirect. No business rules. | Services, `OnboardingPageBuilder`, and a few repositories for plain reads |
| Views and view models | [Views/](../Views), [ViewModels/](../ViewModels), [ViewComponents/](../ViewComponents) | Turn data into HTML. View models carry form inputs and page data. | `Ui` display helpers |
| Services | [Services/](../Services) | Business rules and orchestration. Most commands return a `ServiceResult` with a message written for the user. | Repository interfaces, static rule classes, `TimeProvider`, `IChatModel` |
| Static rule classes | [Services/](../Services) | Pure functions with no database: readiness, requirements, status moves, maths. The same input always gives the same output. | Each other only |
| Data | [Data/](../Data) | Seven repository interfaces, each with two implementations: the ADO.NET SQL classes and `DemoDataStore`. | SQL Server, or memory |
| Database | [SQL Scripts/](../SQL%20Scripts) | 21 tables, one view, one sequence and seven stored procedures in `AIWealthSimulatorDB`. | — |
| Local AI | [LocalAI/](../LocalAI) | A private copy of the Ollama engine and the AIWealth Advisor models, on port 11535. | — |
| Launcher | [Launcher/](../Launcher) | `AIWealthSimulator.exe`: starts the AI and the server, checks them, opens the browser, stops them on close. | The web server and the AI as separate processes |
| Browser script | [wwwroot/js/site.js](../wwwroot/js/site.js) | Makes pages friendlier (AI chat, charts, search, live calculator) through `data-*` attributes. Every page also works without it. | The JSON endpoints |

---

## 3. Key journeys, end to end

Each journey lists the calls in order, one per line, with the file. "→" inside a step means "which then calls".

### 3.1 App start-up: SQL or demo data

What happens when the web server starts ([Program.cs](../Program.cs)).

1. `Program.cs` top-level code checks the command line. With `--setup-database` it runs `SqlScriptRunner.FindScriptsFolder` and `DatabaseSetup.EnsureAsync` ([DatabaseSetup.cs](../Data/DatabaseSetup.cs)), prints the result and exits without starting the site. The launcher's `--setup` uses this.
2. Otherwise `WebApplication.CreateBuilder` reads `appsettings.json`. `Hosting:LocalOnly` is read into `localOnly`.
3. MVC is added with a global `AutoValidateAntiforgeryTokenAttribute`, cookie sign-in is configured (`OnRedirectToLogin`, `OnRedirectToAccessDenied`, `OnValidatePrincipal`), and the two rate-limit policies `login` and `ai` are added.
4. `DataModes.Resolve` ([DataMode.cs](../Data/DataMode.cs)) reads `Data:Mode`. For `Auto` it calls the lambda in `Program.cs`, which calls `SqlProbe.CanConnect` (3-second limit) and then `SqlProbe.SchemaIsCurrent` ([Db.cs](../Data/Db.cs)). If both pass, the mode is SQL; otherwise demo.
5. Demo mode: `DemoSeeder.CreateSeeded` ([DemoSeeder.cs](../Data/DemoSeeder.cs)) builds one `DemoDataStore` and registers it behind all seven repository interfaces as a singleton.
6. SQL mode: `SqlDb` is registered as `IDb`, and the seven SQL repositories (`UserRepository` … `AiLogRepository`) as scoped services.
7. `NavTopUpService` is added as a hosted service, and the business services (`SimulationService`, `AuthenticationService`, `OnboardingService`, `VerificationService`, `AdminService`, `PortfolioService`, `ReportService`, `AIService`, `SearchService`, `OnboardingPageBuilder`) are registered. `OllamaChatModel` is registered as a typed HTTP client for `IChatModel`, with the base address from `LocalAiOptions`.
8. `builder.Build()` creates the app. In SQL mode `DatabaseSetup.RefreshConfiguredDatabaseAsync` → `RefreshProceduresAsync` → `SqlProbe.ProceduresAreCurrent` checks the stored procedures and, if they are old, reruns `04_StoredProcedures.sql` through `SqlScriptRunner.RunAsync`.
9. The pipeline is built: exception handler and HSTS (outside Development), `UseStatusCodePagesWithReExecute("/Home/Status/{0}")`, the security-headers middleware (CSP and others), HTTPS redirection (unless `localOnly`), the `en-IN` culture, routing, authentication, rate limiting, authorisation, static files, `/health`, `/health/details` and the default route `{controller=Home}/{action=Index}/{id?}`.
10. When the host starts, `NavTopUpService.StartAsync` ([NavTopUpService.cs](../Services/NavTopUpService.cs)) → `TopUpAsync` → `IInvestmentRepository.GetLatestNavDatesAsync`, `GetSchemesAsync`, `NavGenerator.Series` ([NavGenerator.cs](../Models/NavGenerator.cs)) and `AddNavPointsAsync`, so prices reach today.

### 3.2 The launcher (`AIWealthSimulator.exe`)

The separate console program in [Launcher/Program.cs](../Launcher/Program.cs).

1. `Program.Main` → `LauncherOptions.Parse` ([LauncherOptions.cs](../Launcher/LauncherOptions.cs)) turns the arguments into a `LauncherCommand` (Start, Setup, Stop, Status, Help).
2. Start: `StartAsync` → `AppLayout.FindServer` ([AppLayout.cs](../Launcher/AppLayout.cs)) finds `server\AIWealthSimulator.exe`, and `new ChildProcessJob()` ([ChildProcessJob.cs](../Launcher/ChildProcessJob.cs)) creates a Windows job object that ends its processes when the launcher ends.
3. Step 1, the AI: `AnswersAsync` asks `http://127.0.0.1:11535/api/version`. If nothing answers, `AppLayout.FindLocalAi` finds the engine, `StartLogged` starts `ollama serve` with `AppLayout.LocalAiEnvironment` (its own port and model folder), `ChildProcessJob.Add` adopts it, and `WaitForAsync` waits up to 30 seconds. `ModelsAsync` then checks which AIWealth Advisor models are installed.
4. Step 2, the web server: `AnswersAsync` asks `/health`. If nothing answers, `PortInUse` checks the port, `StartLogged` starts the server with `AppLayout.ServerEnvironment` (`ASPNETCORE_URLS=http://127.0.0.1:5080`, `Hosting__LocalOnly=true`), and `WaitForAsync` waits up to 90 seconds.
5. Step 3, checks: `DetailsAsync` reads `/health/details` (data mode, whether the AI is available) and prints it. `OpenBrowser` opens the site.
6. The launcher waits for Ctrl+C, the window closing or a child crashing, then `ChildProcessJob.Dispose` ends everything it started.
7. Other commands: `SetupAsync` runs the server with `--setup-database` through `RunCapturedAsync`, then `SetupAiAsync` (which uses `RunVisibleAsync` for `ollama pull` and `ollama create`). `StatusAsync` reports what runs. `Stop` → `StopProcesses` ends this folder's launcher windows, server and AI engine only.

### 3.3 Sign-in (client and admin) and registration

**Client or admin sign-in** ([AccountController.cs](../Controllers/AccountController.cs), [AuthenticationService.cs](../Services/AuthenticationService.cs)).

1. `GET /Account/ClientLogin` or `GET /Account/AdminLogin` → `AccountController.ClientLogin` / `AdminLogin` shows `Login.cshtml` with a `LoginViewModel` whose `Role` is fixed by the page.
2. `POST` to the same URL (rate limited by the `login` policy) → `AccountController.SignInAsync` (private) sets `model.Role` from the page, never from the form.
3. → `AuthenticationService.SignInAsync(email, password, role)` → `IUserRepository.GetByEmailAsync`.
4. Unknown email: the password is still checked against a dummy hash (`DummyHash`), so it takes as long as a wrong one.
5. Locked out (`LockoutEndsAt` in the future): refused with the unlock time in India time.
6. `IPasswordHasher<User>.VerifyHashedPassword` checks the password. Wrong → `IUserRepository.RecordFailedLoginAsync` (the fifth failure sets a 15-minute lockout).
7. Right password on the wrong page, or a disabled account: refused with the same message.
8. Success → `UpdatePasswordHashAsync` if the hash format is old → `RecordSuccessfulLoginAsync` → for a client, `IClientRepository.GetClientIdForUserAsync`.
9. Back in the controller, `SignInCookieAsync` → `AuthenticationService.CreatePrincipal` (claims: user id, name, email, role and `aiw:client_id`) → `HttpContext.SignInAsync` writes the `aiw.auth` cookie.
10. Redirect to the `ReturnUrl` if `Url.IsLocalUrl` accepts it, otherwise `/Admin` or `/Client/Dashboard`.
11. On every later request, the cookie handler's `OnValidatePrincipal` (in `Program.cs`) → `IUserRepository.GetByIdAsync` signs the user out at once if the account was disabled or its role changed.

**Registration (onboarding step 1)**

1. `POST /Account/Register` → `AccountController.Register` checks `RegistrationViewModel`.
2. → `AuthenticationService.RegisterAsync` → `IUserRepository.GetByEmailAsync` (taken?) → `IPasswordHasher<User>.HashPassword` → `IUserRepository.RegisterClientAsync`.
3. In SQL, `UserRepository.RegisterClientAsync` runs one `SqlTransaction`: insert `dbo.Users`, insert `dbo.Clients`, insert `dbo.ClientOnboarding` (status `NotStarted`, step 2) and the nine `dbo.OnboardingSectionStatus` rows. A duplicate email becomes `DuplicateValueException`.
4. The controller signs the new client in (`SignInCookieAsync`) and redirects to `/Onboarding/Kyc`.

### 3.4 Client onboarding: the seven steps and the status machine

Steps: 1 Registration, 2 KYC, 3 Personal details (plus joint holders, NRI details or guardian), 4 Nominees, 5 Bank,
6 Documents, 7 Review and submit (`OnboardingPage.StepPages`). Every step's save takes the same path. Here is step 2:

1. `GET /Onboarding/Kyc` → `OnboardingController.Kyc()` → `OnboardingPageBuilder.KycAsync` → `BuildAsync<KycPage>` ([OnboardingPageBuilder.cs](../Controllers/OnboardingPageBuilder.cs)) → `IClientRepository.GetProfileAsync`, `OnboardingRequirements.Steps`, `ReadinessService.Evaluate`, and `OnboardingForms.Kyc` fills the form from the saved profile.
2. `POST /Onboarding/Kyc` (fields prefixed `Input.`) → `OnboardingController.Kyc(KycInput)` checks `ModelState` (the DataAnnotations on [OnboardingInputs.cs](../ViewModels/OnboardingInputs.cs)).
3. → `OnboardingService.SaveKycAsync(clientId, input, Editor.Client(userId))` ([OnboardingService.cs](../Services/OnboardingService.cs)).
4. → `OnboardingService.EditAsync` (private), the one path for every edit: `IClientRepository.GetProfileAsync`; for a client, `OnboardingStatuses.ClientCanEdit` must be true (`NotStarted`, `InProgress` or `ChangesRequested`); a `NotStarted` application gets a `StatusChange` to `InProgress`.
5. The step's own checks run: client type, `OnboardingRequirements.Age` against `AdultAge`, `OnboardingRequirements.PanRequired` and `IsValidPan`, PAN not used by another holder, holding mode for Joint.
6. `Changes(...)` lists the fields whose value really changed (`FieldChange` records).
7. The `Build` function inside `EditAsync` wraps them in a `SectionEdit` (who, when, the status move, the furthest step reached).
8. → `IClientRepository.SaveKycAsync(clientId, KycUpdate, SectionEdit)`. `KycUpdate` carries `OnboardingRequirements.SectionApplies`, which says which sections now apply to this client type.
9. SQL: `ClientRepository.SaveKycAsync` → `InTransactionAsync` opens a `SqlTransaction`, updates `dbo.Clients`, `UpsertHolderAsync` saves the primary holder, marks sections that no longer apply as `NotApplicable` and deletes their data.
10. → `WorkflowSql.ApplyEditAsync` ([WorkflowSql.cs](../Data/WorkflowSql.cs)): the section goes back to `PendingReview`, the editor is stamped, `CurrentStep` moves on. → `WorkflowSql.ApplyStatusChangeAsync` moves `NotStarted` → `InProgress` with `WHERE Status = @From` → `WorkflowSql.InsertHistoryAsync` writes `dbo.ClientVerificationHistory`. Commit.
11. `OnboardingController.Done` puts "KYC details saved." in `TempData["Success"]` and redirects to the next step, `/Onboarding/Personal`.

Steps 3 to 6 work the same way through `SavePersonalAsync`, `SaveHolderAsync`, `SaveNriAsync`, `SaveNomineeAsync`,
`OptOutOfNominationAsync`, `SaveBankAsync` and `UploadDocumentAsync`. An upload also goes through
`OnboardingController.ReadAsync` (2 MB limit) and `DocumentValidator.Check` / `SafeFileName`.

**Step 7, submit**

1. `GET /Onboarding/Review` → `OnboardingPageBuilder.ReviewAsync` → `IOnboardingRepository.GetHistoryAsync`, `GetAssistanceAsync` and `OnboardingPageBuilder.PendingConfirmations`.
2. `POST /Onboarding/Submit` → `OnboardingController.Submit` → `OnboardingService.SubmitAsync`.
3. → `IClientRepository.GetProfileAsync`; the status must be `InProgress` or `ChangesRequested`.
4. → `OnboardingService.Readiness` → `ReadinessService.Evaluate` ([ReadinessService.cs](../Services/ReadinessService.cs)) → `OnboardingRequirements.Evaluate` → `Missing` for each section. Every applicable section must be complete, none may still be `ChangesRequired`, and none may be waiting for the client's confirmation.
5. → `IOnboardingRepository.ChangeStatusAsync(StatusChange to SubmittedForVerification)` → in SQL, `OnboardingRepository.ChangeStatusAsync` → `WorkflowSql.ApplyStatusChangeAsync` (fails with `ConcurrencyException` if the status changed meanwhile) → `InsertHistoryAsync`.
6. → `IOnboardingRepository.SetCurrentStepAsync(clientId, 7)`, then a redirect to `/Client/Dashboard`.

**The status machine.** [OnboardingStatusMachine.cs](../Services/OnboardingStatusMachine.cs) holds the table of allowed
moves. `VerificationService.Move` calls `OnboardingStatusMachine.EnsureCanMove` before every admin status change, and
`AdminService`/`AdminClientDetailViewModel` use `NextStatuses` and `CanMove` to decide which buttons to show.
`OnboardingService` makes only moves that the table allows (`NotStarted` → `InProgress`, `InProgress`/`ChangesRequested`
→ `SubmittedForVerification`, and for an admin edit `Verified`/`InvestmentReady` → `VerificationInProgress`); it checks
the current status itself rather than calling the machine. In every case the SQL `WHERE Status = @From` makes the move
fail if someone else changed the status first.

```mermaid
stateDiagram-v2
    [*] --> NotStarted: RegisterClientAsync
    NotStarted --> InProgress: first save (EditAsync)
    InProgress --> SubmittedForVerification: SubmitAsync
    SubmittedForVerification --> VerificationInProgress: StartReviewAsync / first review
    SubmittedForVerification --> ChangesRequested: RequestChangesAsync
    VerificationInProgress --> ChangesRequested: RequestChangesAsync
    ChangesRequested --> SubmittedForVerification: SubmitAsync (resubmit)
    ChangesRequested --> VerificationInProgress: ResumeReviewAsync
    VerificationInProgress --> Verified: VerifyClientAsync
    Verified --> InvestmentReady: MarkInvestmentReadyAsync
    Verified --> VerificationInProgress: admin correction (EditAsync)
    InvestmentReady --> VerificationInProgress: admin correction (EditAsync)
    NotStarted --> Rejected: RejectAsync
    InProgress --> Rejected: RejectAsync
    SubmittedForVerification --> Rejected: RejectAsync
    VerificationInProgress --> Rejected: RejectAsync
    ChangesRequested --> Rejected: RejectAsync
    Verified --> Rejected: RejectAsync
```

**Sequence diagram: a client saves the KYC step**

```mermaid
sequenceDiagram
    actor C as Client
    participant OC as OnboardingController
    participant OS as OnboardingService
    participant RQ as OnboardingRequirements
    participant CR as ClientRepository
    participant WS as WorkflowSql
    participant DB as SQL Server
    C->>OC: POST /Onboarding/Kyc (Input.*)
    OC->>OC: ModelState.IsValid (DataAnnotations)
    OC->>OS: SaveKycAsync(clientId, input, Editor.Client(userId))
    OS->>CR: GetProfileAsync(clientId)
    CR-->>OS: ClientProfile
    OS->>OS: EditAsync: ClientCanEdit? NotStarted -> InProgress move
    OS->>RQ: Age, PanRequired, IsValidPan, SectionApplies
    OS->>OS: Changes(...) and Build -> SectionEdit
    OS->>CR: SaveKycAsync(clientId, KycUpdate, SectionEdit)
    CR->>DB: BEGIN TRANSACTION, UPDATE Clients, upsert ClientHolders, section rows
    CR->>WS: ApplyEditAsync(connection, tx, ...)
    WS->>DB: OnboardingSectionStatus -> PendingReview, ClientOnboarding step
    WS->>DB: ApplyStatusChangeAsync (WHERE Status = @From), InsertHistoryAsync
    CR->>DB: COMMIT
    OS-->>OC: ServiceResult.Ok
    OC-->>C: redirect /Onboarding/Personal + TempData["Success"]
```

### 3.5 Admin-assisted onboarding, with audit

An admin fills in or corrects a client's details using the client's own pages and the same service methods
([AssistController.cs](../Controllers/AssistController.cs)).

1. `GET /Admin/Assist/{clientId}/Bank` → `AssistController.Bank(clientId)` → `OnboardingPageBuilder.BankAsync(clientId, isAssist: true)` → `BuildAsync` sets `FormBase` to `/Admin/Assist/{clientId}`. `AssistController.Page` renders `~/Views/Onboarding/Bank.cshtml`, the client's own view, with the `_AssistFields` reason box.
2. `POST /Admin/Assist/{clientId}/Bank` (fields `Input.*` and `Assist.Reason`, `Assist.RequireClientConfirmation`) → `AssistController.Bank(clientId, input, assist)`.
3. → `AssistController.Admin(assist)` → `Editor.Admin(userId, reason, requireConfirmation)`.
4. → `OnboardingService.SaveBankAsync(clientId, input, editor)` → `EditAsync`, admin branch: a `Rejected` application is refused; the reason must be at least 5 characters; `NotStarted` moves to `InProgress`; `Verified` or `InvestmentReady` moves back to `VerificationInProgress` (investing pauses until re-verified).
5. The bank checks run (`OnboardingRequirements.AllowedBankAccountTypes`, NRE/NRO match, 9 to 18 digits). They are the same as for the client.
6. `Changes(...)` compares old and new values; the account number is compared masked (`MaskedAccountNumber`). If nothing changed, the private `NothingChangedException` turns into "Nothing was changed."
7. `Build` adds an `AssistanceBatch(BatchId, Reason, RequiresClientConfirmation, Changes)` to the `SectionEdit`.
8. → `ClientRepository.SaveBankAsync` → `InTransactionAsync` → `WorkflowSql.ApplyEditAsync`: one `dbo.AdminAssistanceLog` row per changed field (old value, new value, reason), `AwaitingClientConfirmation` set if asked, a history row of type `AssistedEdit`, and the status move. All in one transaction.
9. `AssistController.Saved` redirects to `/Admin/Client/{id}?tab=onboarding#Bank` with a success message.
10. The client's dashboard (`ClientController.Dashboard` → `OnboardingPageBuilder.PendingConfirmations`) lists changes waiting for confirmation.
11. `POST /Onboarding/Respond` → `OnboardingController.Respond` → `OnboardingService.RespondToAssistanceAsync` (a dispute needs a comment) → `IOnboardingRepository.RespondToAssistanceAsync`: "Confirmed" clears the flag; "Disputed" sets the section to `ChangesRequired` with the client's comment. A `ClientConfirmed` or `ClientDisputed` history row is written.
12. `VerificationService.ReviewSectionAsync` refuses to verify a section that is still waiting for the client.

### 3.6 Verification and Mark Investment Ready

All admin decisions go through [VerificationService.cs](../Services/VerificationService.cs). Each method calls the
private `Run` helper, which loads the profile with `IClientRepository.GetProfileAsync` and turns a
`BusinessRuleException` into a `ServiceResult.Fail`.

1. `GET /Admin/Clients` → `AdminController.Clients` → `ClientSearchViewModel.ToCriteria` → `AdminService.SearchAsync` → `IAdminRepository.SearchClientsAsync` → `dbo.usp_SearchClients`.
2. `GET /Admin/Client/{id}` → `AdminController.Client` → `AdminService.GetClientAsync` → writes a `ViewedClient` row (`IAdminRepository.AddActivityAsync`) and gathers `ReadinessService.Evaluate`, `OnboardingRequirements.Steps`, history, assistance log, activity, portfolio, AI log and `OnboardingStatusMachine.NextStatuses`.
3. `POST /Admin/StartReview` → `AdminController.StartReview` → `VerificationService.StartReviewAsync` → `Move` → `OnboardingStatusMachine.EnsureCanMove` → `IOnboardingRepository.ChangeStatusAsync` (`SubmittedForVerification` → `VerificationInProgress`).
4. `POST /Admin/ReviewSection` → `VerificationService.ReviewSectionAsync`: to verify, `OnboardingRequirements.Missing` must be empty, the section must not await the client, and for Documents every mandatory document must be accepted; to ask for changes a remark is needed → `IOnboardingRepository.ReviewSectionAsync` (also moves a submitted application into review in the same transaction).
5. `POST /Admin/ReviewDocument` → `VerificationService.ReviewDocumentAsync` → `IOnboardingRepository.ReviewDocumentAsync`; a rejection also marks the Documents section `ChangesRequired` through `ReviewSectionAsync`.
6. `POST /Admin/RequestChanges` → `VerificationService.RequestChangesAsync` (at least one section must be `ChangesRequired`) → `ChangeStatusAsync` to `ChangesRequested`. Or `POST /Admin/ResumeReview` → `ResumeReviewAsync` once operations has fixed everything itself.
7. `POST /Admin/Verify` → `VerificationService.VerifyClientAsync` → `ReadinessService.Evaluate` → `CanVerify` (checks 1 to 9 pass and the status is `VerificationInProgress`) → `ChangeStatusAsync` to `Verified`.
8. `POST /Admin/MarkReady` → `VerificationService.MarkInvestmentReadyAsync`: notes of at least 5 characters → `ReadinessService.Evaluate` again, at that moment → `CanMarkInvestmentReady` (all ten checks pass and the status is `Verified`) → `ChangeStatusAsync` to `InvestmentReady`. `ApplyStatusChangeAsync` stamps `InvestmentReadyAt`, the admin and the notes.
9. `POST /Admin/Reject` → `VerificationService.RejectAsync` (reason of 10+ characters, `OnboardingStatusMachine.CanMove` to `Rejected`).
10. Every action returns through `AdminController.Back`, which sets `TempData["Success"]` or `TempData["Error"]` and redirects to the right tab of `/Admin/Client/{id}`.

### 3.7 Placing a buy, sell or redemption order

[InvestmentController.cs](../Controllers/InvestmentController.cs), [PortfolioService.cs](../Services/PortfolioService.cs),
[InvestmentRepository.cs](../Data/InvestmentRepository.cs).

1. `GET /Investment/Trade?schemeId=&type=` → `InvestmentController.Trade(schemeId, type, amount, quantity)` → `PortfolioService.GetTradeFormAsync` → `IInvestmentRepository.GetSchemeAsync`, `IClientRepository.GetProfileAsync`, `GetHoldingsAsync`, `RiskProfiler.IsSuitable`. Shows `Trade.cshtml`.
2. `POST /Investment/Trade` → `InvestmentController.Trade(TradeInput)` checks `ModelState`.
3. → `PortfolioService.TradeAsync(clientId, input)` → `IClientRepository.GetProfileAsync` → `BlockedReason` (status must be `InvestmentReady` and a risk profile must exist).
4. → `IInvestmentRepository.GetSchemeAsync`; the scheme must be active.
5. For a stock (`IsStock`): a whole number of shares is required, a sale can't exceed the shares held (`GetHoldingsAsync`), and the amount becomes shares × today's price.
6. For a purchase: the scheme minimum, and `RiskProfiler.IsSuitable` (a riskier scheme needs `AcknowledgeRisk`).
7. → `IInvestmentRepository.ExecuteTradeAsync(TradeRequest)`. In SQL, one `SqlTransaction`:
   1. read the latest NAV on or before the order date for an active scheme;
   2. read the holding `WITH (UPDLOCK, HOLDLOCK)` so two orders for the same holding queue up;
   3. `TradeMath.Buy` or `TradeMath.Redeem` ([Investments.cs](../Models/Investments.cs)) works out the units, the average cost of units sold and the realised gain;
   4. update or insert `dbo.PortfolioHoldings`, insert into `dbo.Transactions` (`OUTPUT INSERTED.TransactionId`);
   5. commit, or roll everything back on any error.
8. In demo mode `DemoDataStore.ExecuteTradeAsync` does the same steps inside its lock, with the same `TradeMath`.
9. The controller writes a success message and redirects to `/Investment/Holdings` → `PortfolioService.GetPortfolioAsync` → `IInvestmentRepository.GetHoldingsAsync` (`dbo.usp_GetClientPortfolio`) and `PortfolioService.ComputeAllocation`; and `PortfolioService.GetPerformanceAsync`.

**SIPs** use the same ledger:

1. `POST /Investment/CreateSip` → `PortfolioService.CreateSipAsync` (funds only, minimum SIP, day 1 to 28, start within 12 months, risk acknowledgement) → `IInvestmentRepository.CreateSipPlanAsync`.
2. `POST /Investment/RunSip` → `PortfolioService.RunDueInstalmentsAsync` → loops `IInvestmentRepository.GetDueSipPlansAsync` → `ExecuteTradeAsync` with a `SipPlanId`, at each instalment's own date. In the same transaction the plan's `NextInstalmentDate` moves on one month only if that instalment is still due; otherwise a `ConcurrencyException` stops a double payment.
3. `POST /Investment/SipStatus` → `PortfolioService.SetSipStatusAsync` → `IInvestmentRepository.UpdateSipStatusAsync` (pause, restart, cancel).

**Sequence diagram: a buy order**

```mermaid
sequenceDiagram
    actor C as Client
    participant IC as InvestmentController
    participant PS as PortfolioService
    participant CR as IClientRepository
    participant IR as InvestmentRepository
    participant TM as TradeMath
    participant DB as SQL Server
    C->>IC: POST /Investment/Trade (TradeInput)
    IC->>PS: TradeAsync(clientId from cookie, input)
    PS->>CR: GetProfileAsync(clientId)
    PS->>PS: BlockedReason: InvestmentReady + risk profile?
    PS->>IR: GetSchemeAsync(schemeId)
    PS->>PS: minimum, RiskProfiler.IsSuitable / AcknowledgeRisk
    PS->>IR: ExecuteTradeAsync(TradeRequest)
    IR->>DB: BEGIN TRANSACTION (ReadCommitted)
    IR->>DB: SELECT TOP 1 NAV on or before today
    IR->>DB: SELECT holding WITH (UPDLOCK, HOLDLOCK)
    IR->>TM: Buy(heldUnits, invested, amount, nav)
    TM-->>IR: TradeOutcome (units, new units, new cost)
    IR->>DB: UPDATE/INSERT PortfolioHoldings, INSERT Transactions
    IR->>DB: COMMIT
    IR-->>PS: TradeResult
    PS-->>IC: ServiceResult.Ok
    IC-->>C: redirect /Investment/Holdings + TempData["Success"]
```

### 3.8 NAV history and profit and loss

1. **Making prices.** `NavGenerator.Series` ([NavGenerator.cs](../Models/NavGenerator.cs)) makes one NAV per business day from 2 January 2023 with a fixed formula. The random part comes from `NavGenerator.Uniform`, a SHA-256 hash of the scheme code and date, so the same scheme and day always give the same NAV in SQL (`03_SeedDemoData.sql`), in `DemoSeeder.AddSchemes` and in `NavTopUpService.TopUpAsync`.
2. **Storing prices.** SQL keeps them in `dbo.NAVHistory`. `dbo.vw_LatestNav` gives each scheme's latest NAV. `InvestmentRepository.AddNavPointsAsync` adds new days with `SqlBulkCopy`.
3. **Reading prices.** `IInvestmentRepository.GetNavHistoryAsync(schemeId, from, to)` feeds the scheme page (`PortfolioService.GetSchemeAsync`), compare (`CompareAsync`), the returns table (`PortfolioService.ReturnsAsync` → `PointToPoint`) and the value chart.
4. **Unrealised P&L.** `dbo.usp_GetClientPortfolio` (or `DemoDataStore.GetHoldingsAsync`) returns each holding with its units, its cost (`InvestedAmount`, average-cost method) and the latest NAV. `PortfolioHolding.CurrentValue` = units × NAV, and `PortfolioHolding.Gain` = value − cost.
5. **Realised P&L.** `TradeMath.Redeem` gives each redemption `CostOfUnitsSold` and `RealizedGain`, stored on the `dbo.Transactions` row. `PortfolioService.GetPortfolioAsync` adds them up into `PortfolioViewModel.RealizedGain`, and the procedure adds them per holding.
6. **Performance.** `PortfolioService.GetPerformanceAsync` → `PortfolioAnalytics.ValueSeries` (replays the ledger day by day at each day's NAV, using `NavOn`), `PortfolioAnalytics.CashFlows` + `PortfolioAnalytics.Xirr` (the annualised return), and `PortfolioAnalytics.TodayChange`. The dashboard and holdings pages draw the series with Chart.js through `site.js`.

### 3.9 Running a simulation

**Goal planner (Monte Carlo)** ([SimulationService.cs](../Services/SimulationService.cs)).

1. `GET /Investment/Planner/{id}?extraSip=&haircut=&model=` → `InvestmentController.Planner` clamps the what-ifs to `AdvisorToolbox.MaxExtraSip` and `MaxHaircut` and builds a `WhatIf`.
2. → `PortfolioService.PlanGoalAsync` → `IInvestmentRepository.GetGoalAsync` → `PortfolioService.GetPortfolioAsync`.
3. The allocation is the client's own (`ComputeAllocation`), or `GoalPlanner.ModelAllocation(riskProfile)` when asked or when the portfolio is empty.
4. → `SimulationService.AssumptionsFor(allocation)`: expected return and volatility from `CapitalMarketAssumptions` and the correlation table.
5. → `GoalPlanner.BuildInput(goal, portfolioValue, assumptions, whatIf, year)` gives a `GoalSimulationInput` (corpus = value × earmark %, SIP + extra, years, return − haircut).
6. → `SimulationService.RequiredMonthlySip` (cached) → `SearchRequiredSip`, which doubles and then bisects the SIP in ₹500 steps, calling `ProjectGoal` each time.
7. → `SimulationService.ProjectGoal`: 2,000 paths with a fixed seed, monthly steps using `NextGaussian`, SIP step-up every 12 months; it returns the probability, the inflated target and yearly percentile bands (`Percentile`).
8. The view `Planner.cshtml` draws the fan chart with the server-rendered `_FanChart` partial.

**Stress test.** `GET /Investment/StressTest` → `InvestmentController.StressTest` loops over `SimulationService.Scenarios` → `PortfolioService.StressTestAsync` → `IInvestmentRepository.GetHoldingsAsync` → `SimulationService.StressTest(holdings, scenario)` applies the shock per asset class.

**SIP calculator.** `GET /Investment/Calculator` → `InvestmentController.Calculator` → `ScenarioCalculator.Calculate` ([ScenarioCalculator.cs](../Services/ScenarioCalculator.cs)) → `ScenarioCalculator.RequiredSip` when a target is given. `site.js` then calls `GET /Investment/CalculatorData` (`InvestmentController.CalculatorData`, the same calculation as JSON) as the inputs change.

**Suggestions and goal cards.** `GET /Investment/Suggestions` → `PortfolioService.GetSuggestionsAsync` → `IInvestmentRepository.GetSchemesAsync` → `PortfolioService.ReturnsAsync` → `SuggestionEngine.Build`, which calls `GoalPlanner.ModelAllocation`, `SimulationService.AssumptionsFor`, `ProjectGoal` and `RequiredMonthlySip` for each goal. `GET /Investment/Goals` reuses those figures in `GoalCards.Build`.

### 3.10 Reports and CSV export

[ReportsController.cs](../Controllers/ReportsController.cs), [ReportService.cs](../Services/ReportService.cs).

1. `GET /Reports?report=holdings` → `ReportsController.Index` takes the client id from the cookie → `ReportService.GetClientReportAsync(clientId, report, from, to, type, isAdminView: false)`.
2. → `IClientRepository.GetProfileAsync`, `ReadinessService.Evaluate`, `OnboardingRequirements.Steps`, `IOnboardingRepository.GetHistoryAsync`, `IPortfolioService.GetPortfolioAsync` and `GetTransactionsAsync`. The view `Reports/Client.cshtml` shows the chosen report from `ClientReportViewModel.Reports`.
3. `GET /Reports/Export?report=transactions` → `ReportsController.Export` → `ReportService.ExportCsvAsync`.
4. For `transactions`: `IReportRepository.GetTransactionsTableAsync` → in SQL, `ReportRepository.GetTransactionsTableAsync` fills a `DataTable` with `SqlDataAdapter.Fill` → `Csv.FromDataTable` → `Csv.Build`.
5. For `holdings`, `verification`, `onboarding` and `sip`: the rows come from `GetPortfolioAsync`, `GetHistoryAsync`, `OnboardingRequirements.Evaluate` and `GetSipPageAsync`, and go through `Csv.Build`. `Csv.Field` quotes fields and puts `'` before a cell starting with `=`, `+`, `-` or `@`, so a spreadsheet never runs it as a formula. A UTF-8 byte-order mark makes Excel show ₹ correctly.
6. The controller returns `File(bytes, "text/csv", fileName)`.
7. Admin copies: `GET /Reports/Admin/{clientId}` → `ReportsController.ClientReport`, and `GET /Reports/Admin/{clientId}/Export` → `ReportsController.AdminExport`, which also writes an `ExportedReport` row with `IAdminRepository.AddActivityAsync`. `GET /Reports/Admin` → `ReportsController.Overview` → `AdminService.GetReportsAsync` → the four `dbo.usp_Report_*` procedures and `dbo.usp_GetAdminDashboardCounts`.

### 3.11 The AI advisor answers a question

[AIController.cs](../Controllers/AIController.cs), [AIService.cs](../Services/AIService.cs),
[LocalChatModel.cs](../Services/LocalChatModel.cs).

1. The drawer exists only for an investment-ready client: `_Layout.cshtml` calls `AiDrawerViewComponent.InvokeAsync`, which checks the profile and caches `IAIService.IsAvailableAsync` for 30 seconds.
2. In the browser, `site.js` (the `#copilot` block) sends `fetch` `POST /AI/Ask` with `{question, history}` and the `RequestVerificationToken` header.
3. → `AIController.Ask` (client role, `ai` rate limit, 64 KB body limit) validates `AskRequest` → `ChatHistory.Sanitize(history)`.
4. → `AIService.AskAsync(clientId from cookie, userId, question, history)` → `LoadAsync` → `IPortfolioService.GetPortfolioAsync`.
5. If the AI is switched off (`IsConfigured` false) → `RulesAnswerAsync` (mock mode, step 12). Otherwise → `RunAsync`.
6. `RunAsync` → `ToolboxAsync` → `IInvestmentRepository.GetSchemesAsync` → `AIService.BuildContextAsync` (`GetTransactionsAsync` + `PortfolioService.ReturnsAsync`) → `new AdvisorToolbox(portfolio, funds, simulation, year, context)`.
7. The messages are `SystemPrompt(portfolio)` (numbered rules and a tool guide), the sanitised history and the question.
8. Loop up to `LocalAiOptions.MaxToolRounds` (5): `IChatModel.ChatAsync(messages, toolbox.Definitions)` → `OllamaChatModel.ChatAsync` → HTTP `POST api/chat` on `127.0.0.1:11535`. A tool call written as text is recovered by `TryParseTextToolCall`.
9. For each tool call the model asks for: `AdvisorToolbox.Execute(name, json)` → for example `GetSuggestions` → `SuggestionEngine.Build`, or `ProjectGoal` → `SimulationService.ProjectGoal`. The result is snake_case JSON with `_text` twins for money. A bad input comes back as `{"error": ...}` instead of an exception. The result is added as a `tool` message.
10. When the model answers with text and no tool calls → `AIService.Local` → `GroundingCheck.FindUnsupportedFigures(text, tool outputs, question)` lists any ₹ amount or % that no tool produced.
11. → `AIService.LogAsync` → `IAiLogRepository.AddAsync` writes a `dbo.AIAnalysisLogs` row (a failed log write never fails the answer). `AIController` returns the `AdvisorReply` as JSON, and `site.js` shows the answer, each tool call and any "Check these figures".
12. Mock mode: if the model is off, or `OllamaChatModel` throws `LocalModelUnavailableException`, `RulesAnswerAsync` → `RulesAssistant.Answer` reads the question's words and calls the same tools through `AdvisorToolbox.Execute`; if it can't place the question, `RulesReply` → `RuleBasedInsights.Generate` gives general notes plus `RulesAssistant.WhatICanAnswer`.

**Sequence diagram: the AI answers "Should I rebalance?"**

```mermaid
sequenceDiagram
    participant B as Browser (site.js)
    participant AC as AIController
    participant S as AIService
    participant PS as PortfolioService
    participant T as AdvisorToolbox
    participant SE as SuggestionEngine
    participant M as OllamaChatModel
    participant L as AIWealth Advisor (local, port 11535)
    participant G as GroundingCheck
    participant LOG as IAiLogRepository
    B->>AC: POST /AI/Ask {question, history} + RequestVerificationToken
    AC->>AC: ChatHistory.Sanitize(history)
    AC->>S: AskAsync(clientId, userId, question, history)
    S->>PS: GetPortfolioAsync(clientId)
    S->>S: ToolboxAsync -> BuildContextAsync -> new AdvisorToolbox
    S->>M: ChatAsync(system prompt + history + question, Definitions)
    M->>L: POST api/chat (tools, stream false)
    L-->>M: tool_calls: get_suggestions
    M-->>S: ChatModelReply(ToolCalls)
    S->>T: Execute("get_suggestions", "{}")
    T->>SE: Build(portfolio, funds, returns, simulation, year)
    SE-->>T: Suggestions
    T-->>S: ToolCallRecord (JSON with _text fields)
    S->>M: ChatAsync(... + tool result)
    M->>L: POST api/chat
    L-->>M: final text
    M-->>S: ChatModelReply(Content)
    S->>G: FindUnsupportedFigures(text, tool outputs, question)
    S->>LOG: AddAsync(AiLogEntry)
    S-->>AC: AdvisorReply {text, source "local", toolCalls, unverifiedFigures}
    AC-->>B: JSON
```

**Admin summary.** `POST /AI/ClientSummary/{id}` → `AIController.ClientSummary` → `AIService.SummariseClientAsync` →
`RuleBasedInsights.SummariseOnboarding` (and `SummariseInvestments` once the client can invest) builds the facts; the
model only rewrites them, with no tools. `site.js` calls it from the admin's `data-ai-summary` button.

### 3.12 Search (Ctrl+K)

1. `site.js` opens the search modal on Ctrl+K or `/` and calls `GET /Search?q=` after a short pause.
2. → `SearchController.Index` (signed in, `q` cut to 100 characters) → `SearchService.SearchAsync(User, q)`.
3. The fixed page list for the role is scored with `Score`. A client also gets funds and stocks from `IInvestmentRepository.GetSchemesAsync`; an admin gets clients from `IAdminRepository.SearchClientsAsync`. A client can never find another client.
4. The JSON list of `SearchHit` goes back to `site.js`, which groups and shows it.

---

## 4. Module by module

Every folder of the app, in the order a request meets them. Trivial members (labels, simple properties) share a row.
Private helpers are listed when they matter for understanding.

### 4.1 `Program.cs`

[Program.cs](../Program.cs) is the web server's entry point. It has no methods of its own (it is "top-level" code);
the table lists what it sets up, in order.

| Part | What it does | Called by | Calls |
|---|---|---|---|
| `--setup-database` branch | Creates the database from the SQL scripts if SQL Server is there and the database isn't, prints the result and exits with a code (0, 3 no server, 4 outdated). `--rebuild` rebuilds an outdated database. | The launcher's `SetupAsync` (`RunCapturedAsync`) | `SqlScriptRunner.FindScriptsFolder`, `DatabaseSetup.EnsureAsync` |
| MVC and antiforgery | `AddControllersWithViews` with a global `AutoValidateAntiforgeryTokenAttribute`; the header name `RequestVerificationToken`; 3 MB upload limit (`FormOptions`). | Start-up | — |
| Cookie sign-in | Cookie `aiw.auth`, 8 hours sliding. `OnRedirectToLogin` sends `/Admin…` to the admin sign-in page, gives `/AI…` a 401, everything else the client sign-in page. `OnRedirectToAccessDenied` gives `/AI…` a 403. `OnValidatePrincipal` re-reads the user on every request. | Every request | `IUserRepository.GetByIdAsync` |
| Rate limits | `login` (per IP, `Security:LoginAttemptsPerMinute`) and `ai` (12 a minute per user). | `[EnableRateLimiting]` on actions | — |
| Data mode | Picks SQL Server or the demo store and registers the seven repositories. | Start-up | `DataModes.Resolve`, `SqlProbe.CanConnect`, `SqlProbe.SchemaIsCurrent`, `DemoSeeder.CreateSeeded` |
| Service registrations | Registers `TimeProvider.System`, `PasswordHasher<User>`, `NavTopUpService`, every service, `OnboardingPageBuilder`, `IMemoryCache`, `LocalAiOptions` and the typed HTTP client `IChatModel` → `OllamaChatModel`. | Start-up | — |
| Stored-procedure refresh | In SQL mode, reruns script 04 if the procedures are older than this version. Logs a warning if it fails. | Start-up | `DatabaseSetup.RefreshConfiguredDatabaseAsync` |
| Pipeline | Error page, status-code pages, security headers and CSP, HTTPS redirection (not with `Hosting:LocalOnly`), `en-IN` culture, routing, authentication, rate limiter, authorisation, static files. | Every request | — |
| `/health`, `/health/details` | Liveness, and a JSON with the data mode and whether the local AI is available. | The launcher (`AnswersAsync`, `DetailsAsync`) | `IChatModel.IsAvailableAsync` |
| `MapControllerRoute` | The default route `{controller=Home}/{action=Index}/{id?}`. | Every page request | — |
| `public partial class Program` | Lets the tests host the app with `WebApplicationFactory`. | `WebAppTests` | — |

### 4.2 Controllers

Controllers only bind input, check `ModelState`, call one service and choose a view or redirect. A client's id always
comes from the sign-in cookie (`User.GetClientId()`), never from the URL.

#### `AccountController` ([AccountController.cs](../Controllers/AccountController.cs))

Sign-in pages (one for clients, one for admins), registration, sign-out and the profile page. Public except
`Logout`, `Profile` and `ChangePassword`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Login` | Old address; redirects to the client sign-in page. | HTTP: GET /Account/Login | — |
| `ClientLogin()` / `AdminLogin()` | Show `Login.cshtml` with the role set by the page. | HTTP: GET /Account/ClientLogin, GET /Account/AdminLogin | — |
| `ClientLogin(LoginViewModel)` / `AdminLogin(LoginViewModel)` | Sign in with the page's role (rate limited). | HTTP: POST /Account/ClientLogin, POST /Account/AdminLogin | `SignInAsync` (private) |
| `SignInAsync` (private) | Checks the form, asks the service, sets the cookie, follows a local `ReturnUrl`. | The two POST actions | `IAuthService.SignInAsync`, `SignInCookieAsync` |
| `Register()` / `Register(RegistrationViewModel)` | Show and handle onboarding step 1; signs the new client in and goes to `/Onboarding/Kyc`. | HTTP: GET, POST /Account/Register | `IAuthService.RegisterAsync`, `SignInCookieAsync` |
| `Logout` | Clears the cookie. | HTTP: POST /Account/Logout | `HttpContext.SignOutAsync` |
| `AccessDenied`, `ForgotPassword` | Static pages. | HTTP: GET /Account/AccessDenied, GET /Account/ForgotPassword | — |
| `Profile` | Profile and settings page. | HTTP: GET /Account/Profile | `ProfileViewAsync` |
| `ChangePassword` | Changes the signed-in user's password (rate limited). | HTTP: POST /Account/ChangePassword | `IAuthService.ChangePasswordAsync`, `ProfileViewAsync` |
| `ProfileViewAsync` (private) | Builds `ProfilePageViewModel`. | `Profile`, `ChangePassword` | `IUserRepository.GetByIdAsync`, `IClientRepository.GetProfileAsync` |
| `SignInCookieAsync` (private) | Writes the auth cookie. | `SignInAsync`, `Register` | `IAuthService.CreatePrincipal`, `HttpContext.SignInAsync` |

#### `HomeController` ([HomeController.cs](../Controllers/HomeController.cs))

Public pages.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Index` | Landing page; a signed-in admin goes to `/Admin`, a client to `/Client/Dashboard`. | HTTP: GET / | — |
| `Privacy`, `Design` | Assumptions page and the style guide. | HTTP: GET /Home/Privacy, GET /Home/Design | — |
| `Error` | Error page with no technical detail, not cached. | `UseExceptionHandler("/Home/Error")` | — |
| `Status(code)` | Friendly page for 404, 403, 429 and so on, keeping the status code. | `UseStatusCodePagesWithReExecute` → /Home/Status/{code} | — |

#### `ClientController` ([ClientController.cs](../Controllers/ClientController.cs))

The client dashboard. `[Authorize(Roles = Roles.Client)]`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Dashboard` | Onboarding status, steps, history and changes to confirm; once investing is open, the greeting, performance, health and portfolio. | HTTP: GET /Client/Dashboard | `IClientRepository.GetProfileAsync`, `ReadinessService.Evaluate`, `IPortfolioService.GetInsightsAsync`, `OnboardingRequirements.Steps`, `IOnboardingRepository.GetHistoryAsync`, `GetAssistanceAsync`, `OnboardingPageBuilder.PendingConfirmations`, `IAIService.IsAvailableAsync` |

#### `OnboardingController` ([OnboardingController.cs](../Controllers/OnboardingController.cs))

The client's onboarding wizard, steps 2 to 7. `[Authorize(Roles = Roles.Client)]`. Every save uses
`Editor.Client(...)` (the private `Me` property). Form fields are prefixed `Input.`, `Holder.` or `Nri.`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Index` | Opens the first step that still needs something, or the review page. | HTTP: GET /Onboarding | `OnboardingPageBuilder.ReviewAsync`, `OnboardingPage.StepPages` |
| `Kyc()` / `Kyc(KycInput)` | Step 2 page and save; on success goes to Personal. | HTTP: GET, POST /Onboarding/Kyc | `OnboardingPageBuilder.KycAsync`, `IOnboardingService.SaveKycAsync`, `Done` |
| `Personal()` / `Personal(PersonalInput)` | Step 3 page and save; stays on the page if joint holders, NRI details or a guardian are still missing. | HTTP: GET, POST /Onboarding/Personal | `OnboardingPageBuilder.PersonalAsync`, `IOnboardingService.SavePersonalAsync`, `IClientRepository.GetProfileAsync`, `OnboardingRequirements.Applies`, `IsComplete`, `NextAfterPersonal` |
| `SaveHolder` | Adds or changes a joint holder or the guardian. | HTTP: POST /Onboarding/SaveHolder | `IOnboardingService.SaveHolderAsync`, `OnboardingService.HolderLabel` |
| `RemoveHolder` | Removes a joint holder or the guardian. | HTTP: POST /Onboarding/RemoveHolder | `IOnboardingService.RemoveHolderAsync` |
| `Nri` | Saves NRE/NRO details. | HTTP: POST /Onboarding/Nri | `IOnboardingService.SaveNriAsync` |
| `Nominees(edit)` | Step 4 page, optionally editing one nominee. | HTTP: GET /Onboarding/Nominees | `OnboardingPageBuilder.NomineesAsync` |
| `SaveNominee`, `RemoveNominee`, `OptOut` | Add or change, remove, or opt out of nomination. | HTTP: POST /Onboarding/SaveNominee, /RemoveNominee, /OptOut | `IOnboardingService.SaveNomineeAsync`, `RemoveNomineeAsync`, `OptOutOfNominationAsync` |
| `Bank()` / `Bank(BankInput)` | Step 5 page and save. | HTTP: GET, POST /Onboarding/Bank | `OnboardingPageBuilder.BankAsync`, `IOnboardingService.SaveBankAsync` |
| `Documents` | Step 6 page. | HTTP: GET /Onboarding/Documents | `OnboardingPageBuilder.DocumentsAsync` |
| `Upload` | Uploads one document (3 MB request limit, 2 MB file limit). | HTTP: POST /Onboarding/Upload | `ReadAsync`, `IOnboardingService.UploadDocumentAsync` |
| `Document(id)` | Downloads one of the client's own documents (the query includes their client id). | HTTP: GET /Onboarding/Document/{id} | `IClientRepository.GetDocumentFileAsync` |
| `Review` | Step 7: every section, the readiness checklist and history. | HTTP: GET /Onboarding/Review | `OnboardingPageBuilder.ReviewAsync` |
| `Submit` | Submits or resubmits the application. | HTTP: POST /Onboarding/Submit | `IOnboardingService.SubmitAsync` |
| `Respond` | Confirms or disputes a change operations made. | HTTP: POST /Onboarding/Respond | `IOnboardingService.RespondToAssistanceAsync` |
| `Done`, `Fail`, `NextAfterPersonal` (private) | Set `TempData` and redirect; show the page again with the error; pick Bank (Minor) or Nominees after step 3. | The actions above | — |
| `ReadAsync` (public static) | Reads an upload into memory, refusing more than `DocumentValidator.MaxBytes` without reading it all. | `Upload`, `AssistController.Upload` | `IFormFile.CopyToAsync` |

#### `OnboardingPageBuilder` ([OnboardingPageBuilder.cs](../Controllers/OnboardingPageBuilder.cs))

Builds the onboarding page models for both the client's wizard and the admin's Assist Client screens, so the same
views serve both. Registered as a scoped service.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `BuildAsync<T>` | Loads the profile and fills the shared page fields: steps, readiness, active step, whether it is an assist page, the form address (`/Onboarding` or `/Admin/Assist/{id}`) and whether editing is allowed. | All methods below, `AssistController.Registration` | `IClientRepository.GetProfileAsync`, `OnboardingRequirements.Steps`, `ReadinessService.Evaluate`, `OnboardingStatuses.ClientCanEdit` |
| `KycAsync`, `BankAsync` | Step 2 and 5 pages; the form is the posted input or the saved data. | `OnboardingController`, `AssistController` | `BuildAsync`, `OnboardingForms.Kyc`, `OnboardingForms.Bank` |
| `PersonalAsync` | Step 3 page with the personal form, NRI form, joint holders, guardian and a blank form for the next joint holder. | `OnboardingController`, `AssistController` | `BuildAsync`, `OnboardingForms.Personal`, `Nri`, `Holder` |
| `NomineesAsync` | Step 4 page; a new nominee's share defaults to what is left of 100%. | `OnboardingController.Nominees`, `SaveNominee`; `AssistController` | `BuildAsync`, `OnboardingForms.Nominee` |
| `DocumentsAsync` | Step 6 page. | `OnboardingController.Documents`, `AssistController.Documents` | `BuildAsync` |
| `ReviewAsync` | Step 7 page with history and pending confirmations. | `OnboardingController.Index`, `Review` | `BuildAsync`, `IOnboardingRepository.GetHistoryAsync`, `GetAssistanceAsync`, `PendingConfirmations` |
| `PendingConfirmations` (static) | Groups assisted edits that need the client's answer by batch. | `ReviewAsync`, `ClientController.Dashboard` | — |

#### `AssistController` ([AssistController.cs](../Controllers/AssistController.cs))

Assist Client: an admin edits a client's onboarding on their behalf. `[Authorize(Roles = Roles.Admin)]`, attribute
route `Admin/Assist/{clientId:int}`. It renders the views in `Views/Onboarding/`. Every POST needs `Assist.Reason`.
There is no action to verify, see a password or sign in as the client.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Index` | Redirects to the KYC step. | HTTP: GET /Admin/Assist/{clientId} | — |
| `Registration` (GET, POST) | Name and mobile (the email is the login and can't change here). | HTTP: GET, POST /Admin/Assist/{clientId}/Registration | `OnboardingPageBuilder.BuildAsync`, `IOnboardingService.SaveRegistrationAsync`, `After` |
| `Kyc` (GET, POST) | Step 2 for the client. | HTTP: GET, POST /Admin/Assist/{clientId}/Kyc | `OnboardingPageBuilder.KycAsync`, `IOnboardingService.SaveKycAsync`, `Page`, `Saved` |
| `Personal` (GET, POST), `SaveHolder`, `RemoveHolder`, `Nri` | Step 3 for the client. | HTTP: GET, POST /Admin/Assist/{clientId}/Personal; POST …/SaveHolder, …/RemoveHolder, …/Nri | `OnboardingPageBuilder.PersonalAsync`, `IOnboardingService.SavePersonalAsync`, `SaveHolderAsync`, `RemoveHolderAsync`, `SaveNriAsync` |
| `Nominees` (GET), `SaveNominee`, `RemoveNominee`, `OptOut` | Step 4 for the client. | HTTP: GET …/Nominees; POST …/SaveNominee, …/RemoveNominee, …/OptOut | `OnboardingPageBuilder.NomineesAsync`, `IOnboardingService.SaveNomineeAsync`, `RemoveNomineeAsync`, `OptOutOfNominationAsync` |
| `Bank` (GET, POST) | Step 5 for the client. | HTTP: GET, POST …/Bank | `OnboardingPageBuilder.BankAsync`, `IOnboardingService.SaveBankAsync` |
| `Documents` (GET), `Upload` | Step 6 for the client. | HTTP: GET …/Documents; POST …/Upload | `OnboardingPageBuilder.DocumentsAsync`, `OnboardingController.ReadAsync`, `IOnboardingService.UploadDocumentAsync` |
| `Admin` (private) | Builds the admin `Editor` from the reason box. | Every POST | `Editor.Admin` |
| `Page`, `Saved`, `After` (private) | Render a `Views/Onboarding` page with the assist box and any error; redirect to `/Admin/Client/{id}?tab=onboarding#section` with a message; or back to the step with the error. | The actions above | — |

#### `AdminController` ([AdminController.cs](../Controllers/AdminController.cs))

The admin portal. `[Authorize(Roles = Roles.Admin)]`. Every decision goes through `VerificationService`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Index` | Dashboard: counts, queues, charts, recent activity. | HTTP: GET /Admin | `IAdminService.GetDashboardAsync` |
| `Activity` | Activity log across clients, filtered and paged. | HTTP: GET /Admin/Activity | `IAdminService.GetActivityPageAsync` |
| `Clients` | Client search with filters in the query string. | HTTP: GET /Admin/Clients | `ClientSearchViewModel.ToCriteria`, `IAdminService.SearchAsync` |
| `Client(id, tab, section)` | Client detail with tabs; `section` shows one onboarding section. Opening it is logged. | HTTP: GET /Admin/Client/{id} | `IAdminService.GetClientAsync` |
| `Document(clientId, id)` | Downloads a client's document; logged. | HTTP: GET /Admin/Document | `IAdminService.GetDocumentAsync` |
| `StartReview` | Takes a submitted application into review. | HTTP: POST /Admin/StartReview | `IVerificationService.StartReviewAsync`, `Back` |
| `ReviewSection` | Verifies a section or marks it as needing changes. | HTTP: POST /Admin/ReviewSection | `IVerificationService.ReviewSectionAsync`, `Back` |
| `ReviewDocument` | Accepts or rejects a document. | HTTP: POST /Admin/ReviewDocument | `IVerificationService.ReviewDocumentAsync`, `Back` |
| `RequestChanges`, `ResumeReview` | Sends the application back, or resumes review after operations fixed it. | HTTP: POST /Admin/RequestChanges, POST /Admin/ResumeReview | `IVerificationService.RequestChangesAsync`, `ResumeReviewAsync` |
| `Verify`, `MarkReady`, `Reject` | Verify the client, mark investment ready, or reject. | HTTP: POST /Admin/Verify, /Admin/MarkReady, /Admin/Reject | `IVerificationService.VerifyClientAsync`, `MarkInvestmentReadyAsync`, `RejectAsync` |
| `AddNote` | Adds a note to the client's activity. | HTTP: POST /Admin/AddNote | `IVerificationService.AddNoteAsync` |
| `ResetPassword` | Resets a client's forgotten password; the temporary password is shown once through `TempData`. | HTTP: POST /Admin/ResetPassword | `IAuthService.ResetClientPasswordAsync` |
| `Back` (private) | Sets the success or error message and returns to the right tab (and section). | All POST actions | — |

#### `InvestmentController` ([InvestmentController.cs](../Controllers/InvestmentController.cs))

The simulated investment platform. `[Authorize(Roles = Roles.Client)]`. Also declares `CalculatorViewModel`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Schemes(filter)`, `Stocks(filter)` | Explore funds or stocks with search, filters and sort. | HTTP: GET /Investment/Schemes, GET /Investment/Stocks | `IPortfolioService.GetSchemesAsync` |
| `Compare(ids, range)` | Two or three instruments rebased to 100. | HTTP: GET /Investment/Compare | `IPortfolioService.CompareAsync` |
| `Insights` | Health check, movers and performance. | HTTP: GET /Investment/Insights | `IPortfolioService.GetInsightsAsync` |
| `Suggestions` | Rule-based fund picks, rebalancing, SIP per goal, stocks. | HTTP: GET /Investment/Suggestions | `IPortfolioService.GetSuggestionsAsync` |
| `Scheme(id, range)` | One fund or stock: chart, returns, facts, AI perspective. | HTTP: GET /Investment/Scheme/{id} | `IPortfolioService.GetSchemeAsync` |
| `Trade` (GET) | Order form; `amount`/`quantity` only prefill it. | HTTP: GET /Investment/Trade | `IPortfolioService.GetTradeFormAsync` |
| `Trade(TradeInput)` (POST) | Places a simulated order, then goes to Holdings. | HTTP: POST /Investment/Trade | `IPortfolioService.TradeAsync`, `GetTradeFormAsync`, `Inr.Format` |
| `Holdings` | Holdings with P&L, XIRR, today's change and the value chart. | HTTP: GET /Investment/Holdings | `IPortfolioService.GetPortfolioAsync`, `GetPerformanceAsync` |
| `Transactions(from, to, type, page)` | Ledger with filters, 25 a page. | HTTP: GET /Investment/Transactions | `IPortfolioService.GetTransactionsAsync` |
| `Sip`, `CreateSip`, `SipStatus`, `RunSip` | SIP page; set up, pause/restart/cancel, pay due instalments. | HTTP: GET /Investment/Sip; POST /Investment/CreateSip, /SipStatus, /RunSip | `IPortfolioService.GetSipPageAsync`, `CreateSipAsync`, `SetSipStatusAsync`, `RunDueInstalmentsAsync` |
| `RiskProfile` (GET, POST) | Risk questionnaire. | HTTP: GET, POST /Investment/RiskProfile | `IPortfolioService.SaveRiskProfileAsync`, `RiskProfiler.FromScore` |
| `Goals(edit)` | Goal cards and the goal form. | HTTP: GET /Investment/Goals | `IPortfolioService.GetPortfolioAsync`, `GetSuggestionsAsync`, `GoalCards.Build` |
| `SaveGoal`, `DeleteGoal(id)` | Add, change or delete a goal. | HTTP: POST /Investment/SaveGoal, POST /Investment/DeleteGoal/{id} | `IPortfolioService.SaveGoalAsync`, `DeleteGoalAsync` |
| `Planner(id, extraSip, haircut, model)` | Monte Carlo goal planner with what-ifs. | HTTP: GET /Investment/Planner/{id} | `IPortfolioService.PlanGoalAsync` |
| `StressTest` | All four stress scenarios. | HTTP: GET /Investment/StressTest | `SimulationService.Scenarios`, `IPortfolioService.StressTestAsync` |
| `Calculator(input)`, `CalculatorData(input)` | SIP calculator page, and the same result as JSON for the live page. | HTTP: GET /Investment/Calculator, GET /Investment/CalculatorData (from `site.js`) | `ScenarioCalculator.Calculate` |

#### `ReportsController` ([ReportsController.cs](../Controllers/ReportsController.cs))

`[Authorize]` on the class, a role on each action.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Index` | The client's own reports. | HTTP: GET /Reports | `IReportService.GetClientReportAsync` |
| `Export` | The client's own CSV. | HTTP: GET /Reports/Export | `IReportService.ExportCsvAsync` |
| `Overview` | Admin reports: AUM, funnel, client types, top schemes. | HTTP: GET /Reports/Admin | `IAdminService.GetReportsAsync` |
| `ClientReport(clientId, …)` | Any client's reports, for an admin. | HTTP: GET /Reports/Admin/{clientId} | `IReportService.GetClientReportAsync` |
| `AdminExport(clientId, …)` | Any client's CSV; logged as `ExportedReport`. | HTTP: GET /Reports/Admin/{clientId}/Export | `IReportService.ExportCsvAsync`, `IAdminRepository.AddActivityAsync` |

#### `SearchController` ([SearchController.cs](../Controllers/SearchController.cs))

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Index(q)` | Ctrl+K search results as JSON for the signed-in role. | HTTP: GET /Search (from `site.js`) | `ISearchService.SearchAsync` |

#### `AIController` ([AIController.cs](../Controllers/AIController.cs))

JSON endpoints for the AI panels. `[Authorize]` and the `ai` rate limit on the class. Also declares `AskRequest`
(`Question` 2 to 1,000 characters, `History` at most 20 turns).

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Insights` | Three to five observations on the client's portfolio. | HTTP: POST /AI/Insights (from `site.js`) | `IAIService.GetInsightsAsync` |
| `Ask(AskRequest)` | Answers a chat question; 413 for an oversized history, 400 for a bad body. | HTTP: POST /AI/Ask (from `site.js`) | `ChatHistory.Sanitize`, `IAIService.AskAsync` |
| `ClientSummary(id)` | Read-only summary of a client for an admin; 404 for an unknown client. | HTTP: POST /AI/ClientSummary/{id} (the `data-ai-summary` button) | `IAIService.SummariseClientAsync` |

### 4.3 Services

Services hold the business rules. Most command methods return a `ServiceResult`. Static classes are pure rules with
no database, so they aren't registered for DI.

#### `AuthenticationService` ([AuthenticationService.cs](../Services/AuthenticationService.cs))

Registration and password checks (`IAuthService`). The cookie itself is written by `AccountController`. The same file
holds `AppClaims` (the `aiw:client_id` claim name) and `ClaimsPrincipalExtensions`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `RegisterAsync` | Refuses a taken email, hashes the password, creates the login, client and onboarding rows. | `AccountController.Register` | `IUserRepository.GetByEmailAsync`, `IPasswordHasher<User>.HashPassword`, `IUserRepository.RegisterClientAsync`, `GetByIdAsync` |
| `SignInAsync(email, password, role)` | Checks the password for one sign-in page: dummy hash for unknown emails, lockout after `MaxFailedAttempts` (5) for `LockoutPeriod` (15 min), same message for the wrong page, rehash of old hashes. | `AccountController.SignInAsync` | `IUserRepository.GetByEmailAsync`, `RecordFailedLoginAsync`, `UpdatePasswordHashAsync`, `RecordSuccessfulLoginAsync`, `IClientRepository.GetClientIdForUserAsync` |
| `ChangePasswordAsync` | Needs the current password; the new one must differ. | `AccountController.ChangePassword` | `IUserRepository.GetByIdAsync`, `UpdatePasswordHashAsync` |
| `ResetClientPasswordAsync` | Makes a temporary password (word, four digits, "!"), stores its hash, logs a `Note`. Only client logins. | `AdminController.ResetPassword` | `IClientRepository.GetProfileAsync`, `IUserRepository.GetByIdAsync`, `UpdatePasswordHashAsync`, `IAdminRepository.AddActivityAsync` |
| `CreatePrincipal` | Builds the claims identity for the cookie. | `AccountController.SignInCookieAsync` | — |
| `ClaimsPrincipalExtensions.GetClientId`, `GetUserId` | Read the client id and user id back from the cookie. | Every controller, `AiDrawerViewComponent` | — |

#### `OnboardingService` ([OnboardingService.cs](../Services/OnboardingService.cs))

Onboarding steps 2 to 7 (`IOnboardingService`). Clients and admins call the same methods; the `Editor` record (in the
same file) says who is editing. `Editor.Client(userId)` and `Editor.Admin(userId, reason, requireConfirmation)` build it.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `SaveRegistrationAsync` | Name and mobile (admin only in practice). | `AssistController.Registration` | `EditAsync`, `IClientRepository.SaveRegistrationAsync` |
| `SaveKycAsync` | Client type, holding mode, name, date of birth, gender, demo PAN; sets which sections apply. | `OnboardingController.Kyc`, `AssistController.Kyc` | `EditAsync`, `OnboardingRequirements.Age`, `PanRequired`, `IsValidPan`, `SectionApplies`, `IClientRepository.SaveKycAsync` |
| `SavePersonalAsync` | Personal details and Indian address (optional for NRI, who must be tax resident abroad). | `OnboardingController.Personal`, `AssistController.Personal` | `EditAsync`, `IClientRepository.SavePersonalAsync` |
| `SaveHolderAsync`, `RemoveHolderAsync` | A second or third joint holder, or a minor's guardian: adult, valid unique PAN, allowed relationship. | `OnboardingController.SaveHolder`, `RemoveHolder`; `AssistController` same | `EditAsync`, `OnboardingRequirements.Applies`, `Age`, `IsValidPan`, `IClientRepository.SaveHolderAsync`, `RemoveHolderAsync` |
| `SaveNriAsync` | NRE/NRO details for an NRI client. | `OnboardingController.Nri`, `AssistController.Nri` | `EditAsync`, `IClientRepository.SaveNriAsync` |
| `SaveNomineeAsync`, `RemoveNomineeAsync`, `OptOutOfNominationAsync` | Up to `MaxNominees` (3) nominees whose shares can't pass 100%, a guardian for a minor nominee; no nomination on a Minor account. | `OnboardingController` and `AssistController` nominee actions | `EditAsync`, `IClientRepository.SaveNomineeAsync`, `RemoveNomineeAsync`, `SetNomineeDecisionAsync` |
| `SaveBankAsync` | Account type allowed for the client type, NRE/NRO match, 9 to 18 digits; keeps only the last 4. | `OnboardingController.Bank`, `AssistController.Bank` | `EditAsync`, `OnboardingRequirements.AllowedBankAccountTypes`, `IClientRepository.SaveBankAsync` |
| `UploadDocumentAsync` | Only documents needed for the type; real PDF/JPG/PNG checked by content; safe file name. | `OnboardingController.Upload`, `AssistController.Upload` | `EditAsync`, `OnboardingRequirements.AllowedDocuments`, `DocumentValidator.Check`, `SafeFileName`, `IClientRepository.AddDocumentAsync` |
| `SubmitAsync` | Step 7: status must be `InProgress` or `ChangesRequested`, everything complete, no open corrections or confirmations. | `OnboardingController.Submit` | `IClientRepository.GetProfileAsync`, `Readiness`, `IOnboardingRepository.ChangeStatusAsync`, `SetCurrentStepAsync` |
| `RespondToAssistanceAsync` | Client confirms or disputes an assisted edit (a dispute needs a comment). | `OnboardingController.Respond` | `IOnboardingRepository.RespondToAssistanceAsync` |
| `Readiness(profile)` | `ReadinessService.Evaluate` with today's India date. | `SubmitAsync`, tests | `ReadinessService.Evaluate` |
| `GetProfileAsync` | Loads a profile. Part of the interface; the app's controllers read profiles through `IClientRepository` and `OnboardingPageBuilder` instead. | No caller found in the app | `IClientRepository.GetProfileAsync` |
| `EditAsync` (private) | The one path for every edit: load the profile, check who may edit now (client statuses, or admin reason and status moves), run the step's checks, build the `SectionEdit`, refuse an assisted save that changes nothing. | Every Save/Remove/Upload method above | `IClientRepository.GetProfileAsync`, `OnboardingStatuses.ClientCanEdit`, `Sections.StepOf` |
| `Changes` (private) | Keeps only the fields whose value changed, as `FieldChange` records for the audit log. | The step lambdas | — |
| `HolderLabel` (public static) | "Second holder", "Third holder", "Guardian". | `OnboardingController`, views `_HolderForm`, `_ProfileSections` | — |

#### `OnboardingRequirements` ([OnboardingRequirements.cs](../Services/OnboardingRequirements.cs))

Static. The requirements matrix: which sections and documents each client type (Individual, Joint, NRI, Minor) needs,
and what is still missing. Also declares `SectionState` and `StepState`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Applies`, `SectionApplies`, `ApplicableSections` | Whether a section applies to a client type (JointHolders only for Joint, Nri for NRI, Guardian for Minor, Nominees for all but Minor). | `OnboardingService`, `VerificationService`, `OnboardingController.Personal`, `ReadinessService` (through `Evaluate`) | — |
| `RequiredDocuments`, `AllowedDocuments` | Mandatory documents per type; allowed = mandatory + optional bank proof. | `ReadinessService.Evaluate`, `VerificationService`, `OnboardingService.UploadDocumentAsync`, `DocumentsPage` | — |
| `AllowedBankAccountTypes` | NRE/NRO for NRI, Savings for Minor, Savings/Current otherwise. | `OnboardingService.SaveBankAsync`, `Missing` | — |
| `PanRequired`, `IsValidPan`, `Age` | PAN rules (a minor's own PAN is optional; format `ABCDE1234F`) and age in whole years. | `OnboardingService`, `Missing` | — |
| `Missing(profile, section, today)` | The list of what is still missing in a section, in plain words. | `Evaluate`, `IsComplete`, `VerificationService.ReviewSectionAsync` | `Applies`, `Age`, `IsValidPan`, `RequiredDocuments` |
| `IsComplete` | `Missing` is empty. | `OnboardingController.Personal` | `Missing` |
| `Evaluate` | A `SectionState` for every section. | `ReadinessService.Evaluate`, `Steps`, `ReportService.ExportCsvAsync` | `Missing`, `Applies` |
| `Steps` | The seven steps and whether each is done. | `OnboardingPageBuilder.BuildAsync`, `ClientController.Dashboard`, `AdminService.GetClientAsync`, `ReportService.GetClientReportAsync` | `Evaluate` |

#### `ReadinessService` ([ReadinessService.cs](../Services/ReadinessService.cs))

Static. Turns a saved profile into the ten readiness checks and the flags that unlock the admin's buttons. Always
worked out from saved data. Also declares `ReadinessCheck` and `ReadinessResult`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Evaluate(profile, today)` | The ten checks (registration, KYC, personal, type-specific, nominees, bank, documents accepted, no open corrections, every section verified, client verified), the completion score, `CanVerify`, `CanMarkInvestmentReady`, `IsReadyToInvest` and `NextAction`. | `OnboardingService.Readiness`, `VerificationService.VerifyClientAsync`, `MarkInvestmentReadyAsync`, `AdminService.GetClientAsync`, `PortfolioService.GetPortfolioAsync`, `ReportService`, `AIService.SummariseClientAsync`, `ClientController.Dashboard`, `OnboardingPageBuilder.BuildAsync` | `OnboardingRequirements.Evaluate`, `RequiredDocuments`, `NextActionFor` |
| `NextActionFor` (private) | One sentence telling the client what to do next. | `Evaluate` | — |

#### `OnboardingStatusMachine` ([OnboardingStatusMachine.cs](../Services/OnboardingStatusMachine.cs))

Static. The table of allowed status moves (see the diagram in 3.4).

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `CanMove(from, to)` | Whether the move is in the table. | `EnsureCanMove`, `VerificationService.RejectAsync`, `AdminClientDetailViewModel.CanReject` | — |
| `EnsureCanMove` | Throws `BusinessRuleException` for a forbidden move. | `VerificationService.Move` | `CanMove` |
| `NextStatuses`, `Table` | The allowed next statuses; the whole table. | `AdminService.GetClientAsync`; `Table` by `Home/Design.cshtml` and tests | — |

#### `VerificationService` ([VerificationService.cs](../Services/VerificationService.cs))

The admin side of the workflow (`IVerificationService`). Each action checks the status machine and, where it matters,
the readiness check.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `StartReviewAsync` | `SubmittedForVerification` → `VerificationInProgress`. | `AdminController.StartReview` | `Run`, `Move`, `IOnboardingRepository.ChangeStatusAsync` |
| `ReviewSectionAsync` | Verify (only if complete, confirmed and, for Documents, all accepted) or mark `ChangesRequired` with a remark; the first review also starts review. | `AdminController.ReviewSection` | `OnboardingRequirements.Missing`, `RequiredDocuments`, `IOnboardingRepository.ReviewSectionAsync` |
| `ReviewDocumentAsync` | Accept or reject a document; a rejection flags the Documents section. | `AdminController.ReviewDocument` | `IOnboardingRepository.ChangeStatusAsync`, `ReviewDocumentAsync`, `ReviewSectionAsync` |
| `RequestChangesAsync` | Sends the application back; needs at least one flagged section. | `AdminController.RequestChanges` | `OnboardingRequirements.ApplicableSections`, `ChangeStatusAsync` |
| `ResumeReviewAsync` | `ChangesRequested` → `VerificationInProgress` once nothing is flagged. | `AdminController.ResumeReview` | `ChangeStatusAsync` |
| `VerifyClientAsync` | Verifies only when `ReadinessResult.CanVerify`. | `AdminController.Verify` | `ReadinessService.Evaluate`, `ChangeStatusAsync` |
| `MarkInvestmentReadyAsync` | Re-runs readiness at that moment; needs notes; only when `CanMarkInvestmentReady`. | `AdminController.MarkReady` | `ReadinessService.Evaluate`, `ChangeStatusAsync` |
| `RejectAsync` | Reason of 10+ characters, and a move the table allows. | `AdminController.Reject` | `OnboardingStatusMachine.CanMove`, `ChangeStatusAsync` |
| `AddNoteAsync` | Adds a `Note` to the admin activity log. | `AdminController.AddNote` | `IClientRepository.GetProfileAsync`, `IAdminRepository.AddActivityAsync` |
| `Run`, `Move`, `ReviewableStatus` (private) | Load the profile and turn exceptions into results; build a checked `StatusChange`; statuses in which reviews are allowed. | The methods above | `IClientRepository.GetProfileAsync`, `OnboardingStatusMachine.EnsureCanMove` |

#### `AdminService` ([AdminService.cs](../Services/AdminService.cs))

The admin portal's read side (`IAdminService`).

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `GetDashboardAsync` | Counts, waiting and needing-help queues, funnel, client types, AUM, last 8 activity events, registrations by month. | `AdminController.Index` | `IAdminRepository.SearchClientsAsync`, `GetDashboardCountsAsync`, `GetActivityFeedAsync`, `IReportRepository.GetOnboardingFunnelAsync`, `GetClientsByTypeAndStatusAsync`, `GetAumByAssetClassAsync`, `RegistrationsByMonthAsync` |
| `SearchAsync` | One page of the client search. | `AdminController.Clients` | `IAdminRepository.SearchClientsAsync` |
| `GetActivityPageAsync` | The activity log page and the client list for its filter. | `AdminController.Activity` | `ActivityPageViewModel.ToFilter`, `IAdminRepository.GetActivityFeedAsync`, `AllClientsAsync` |
| `GetClientAsync` | Everything on the client detail page; logs `ViewedClient`. | `AdminController.Client` | `IClientRepository.GetProfileAsync`, `IAdminRepository.AddActivityAsync`, `ReadinessService.Evaluate`, `OnboardingRequirements.Steps`, `IOnboardingRepository.GetHistoryAsync`, `GetAssistanceAsync`, `IAdminRepository.GetActivityAsync`, `IPortfolioService.GetPortfolioAsync`, `IAiLogRepository.GetRecentAsync`, `OnboardingStatusMachine.NextStatuses` |
| `GetDocumentAsync` | A client's document file; logs `ViewedDocument`. | `AdminController.Document` | `IClientRepository.GetDocumentFileAsync`, `IAdminRepository.AddActivityAsync` |
| `GetReportsAsync` | The admin reports page. | `ReportsController.Overview` | the four `IReportRepository` report methods, `IAdminRepository.GetDashboardCountsAsync` |
| `RegistrationsByMonthAsync`, `AllClientsAsync` (private) | Six months of registrations; every client, 100 a page. | `GetDashboardAsync`, `GetActivityPageAsync` | `IAdminRepository.SearchClientsAsync` |

#### `PortfolioService` ([PortfolioService.cs](../Services/PortfolioService.cs))

The simulated investment platform (`IPortfolioService`). Investing needs `InvestmentReady` and a risk profile.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `GetPortfolioAsync` | Holdings, recent transactions, allocation, goals, SIPs, readiness and realised gain. | `InvestmentController.Holdings`, `Goals`; `AIService.LoadAsync`; `AdminService.GetClientAsync`; `ReportService`; `GetInsightsAsync`, `GetSuggestionsAsync`, `PlanGoalAsync` | `IClientRepository.GetProfileAsync`, `IInvestmentRepository.GetHoldingsAsync`, `GetTransactionsAsync`, `GetGoalsAsync`, `GetSipPlansAsync`, `ComputeAllocation`, `ReadinessService.Evaluate` |
| `ComputeAllocation` (static) | Value per asset class, largest first, percentages rounded so they add to exactly 100. | `GetPortfolioAsync`, tests | — |
| `GetSchemesAsync(clientId, type, filter)` | Funds or stocks with suitability, amount held, 1-year and 3-year returns, filtered and sorted. | `InvestmentController.Schemes`, `Stocks` | `IInvestmentRepository.GetSchemesAsync`, `GetNavHistoryAsync`, `GetHoldingsAsync`, `RiskProfiler.IsSuitable`, `PointToPoint`, `BlockedReason` |
| `GetSchemeAsync` | One instrument's page: history for the range, returns, holding, AI perspective. | `InvestmentController.Scheme` | `IInvestmentRepository.GetSchemeAsync`, `GetNavHistoryAsync`, `GetHoldingsAsync`, `ReturnsAsync`, `FundPerspective.Build`, `PointToPoint` |
| `CompareAsync` | Up to three instruments rebased to 100 over a range, with facts. | `InvestmentController.Compare` | `IInvestmentRepository.GetSchemesAsync`, `GetNavHistoryAsync`, `GetHoldingsAsync`, `PointToPoint`, `RiskProfiler.IsSuitable` |
| `GetInsightsAsync` | Insights page and dashboard card: performance, health, suggestions, movers. | `InvestmentController.Insights`, `ClientController.Dashboard` | `GetPortfolioAsync`, `GetPerformanceAsync`, `SuggestionEngine.Build`, `PortfolioHealth.Evaluate`, `PortfolioAnalytics.Movers`, `ReturnsAsync` |
| `GetPerformanceAsync` | Value series, XIRR and today's change. | `InvestmentController.Holdings`, `GetInsightsAsync` | `IInvestmentRepository.GetTransactionsAsync`, `GetHoldingsAsync`, `GetNavHistoryAsync`, `PortfolioAnalytics.ValueSeries`, `CashFlows`, `Xirr`, `TodayChange` |
| `GetTradeFormAsync` | The order form with the holding and suitability. | `InvestmentController.Trade` (GET and failed POST) | `IInvestmentRepository.GetSchemeAsync`, `GetHoldingsAsync`, `RiskProfiler.IsSuitable` |
| `TradeAsync` | Checks and places one order (see 3.7). | `InvestmentController.Trade` (POST) | `BlockedReason`, `IInvestmentRepository.GetSchemeAsync`, `GetHoldingsAsync`, `RiskProfiler.IsSuitable`, `ExecuteTradeAsync` |
| `GetSipPageAsync` | SIP plans, fund list, due instalments. | `InvestmentController.Sip`, `ReportService.ExportCsvAsync` | `IInvestmentRepository.GetSipPlansAsync`, `GetSchemesAsync`, `DueCount`, `BlockedReason` |
| `CreateSipAsync` | Sets up a SIP (funds only) with the first date on the chosen day. | `InvestmentController.CreateSip` | `BlockedReason`, `IInvestmentRepository.GetSchemeAsync`, `CreateSipPlanAsync`, `RiskProfiler.IsSuitable` |
| `SetSipStatusAsync` | Active, Paused or Cancelled. | `InvestmentController.SipStatus` | `IInvestmentRepository.UpdateSipStatusAsync` |
| `RunDueInstalmentsAsync` | Pays every instalment due up to today, each at its own date's NAV. | `InvestmentController.RunSip` | `IInvestmentRepository.GetDueSipPlansAsync`, `ExecuteTradeAsync` |
| `GetTransactionsAsync` | The filtered ledger. | `InvestmentController.Transactions`, `ReportService.GetClientReportAsync` | `IInvestmentRepository.GetTransactionsAsync` |
| `GetRecentTransactionsAsync` | Latest transactions. | No caller found in the app | `IInvestmentRepository.GetTransactionsAsync` |
| `GetSuggestionsAsync` | The rule-based suggestions. | `InvestmentController.Suggestions`, `Goals` | `GetPortfolioAsync`, `IInvestmentRepository.GetSchemesAsync`, `ReturnsAsync`, `SuggestionEngine.Build` |
| `ReturnsAsync` (static) | 1, 6, 12 and 36-month returns for each instrument. | `GetSchemeAsync`, `GetInsightsAsync`, `GetSuggestionsAsync`, `AIService.BuildContextAsync` | `IInvestmentRepository.GetNavHistoryAsync`, `PointToPoint` |
| `SaveRiskProfileAsync` | Scores the questionnaire. | `InvestmentController.RiskProfile` | `RiskProfiler.FromScore`, `IClientRepository.SaveRiskProfileAsync` |
| `SaveGoalAsync`, `DeleteGoalAsync` | Goals; only the owner's goal can change. | `InvestmentController.SaveGoal`, `DeleteGoal` | `IInvestmentRepository.GetGoalAsync`, `SaveGoalAsync`, `DeleteGoalAsync` |
| `PlanGoalAsync` | The Monte Carlo plan for one goal (see 3.9). | `InvestmentController.Planner` | `IInvestmentRepository.GetGoalAsync`, `GetPortfolioAsync`, `GoalPlanner.ModelAllocation`, `BuildInput`, `ISimulationService.AssumptionsFor`, `RequiredMonthlySip`, `ProjectGoal` |
| `StressTestAsync` | One shock on the current holdings. | `InvestmentController.StressTest` | `IInvestmentRepository.GetHoldingsAsync`, `ISimulationService.StressTest` |
| `PointToPoint` (static) | Return between two NAV dates, annualised over a year. | `GetSchemesAsync`, `GetSchemeAsync`, `CompareAsync`, `ReturnsAsync` | — |
| `BlockedReason`, `DueCount` (private) | Why a client can't invest yet; how many instalments are due. | Trade, SIP and list methods | — |

#### `SimulationService` and `GoalPlanner` ([SimulationService.cs](../Services/SimulationService.cs))

`SimulationService` (`ISimulationService`, singleton) is the Monte Carlo engine and the stress tests. It is
deterministic: a fixed seed means the same input always gives the same answer. `GoalPlanner` (static) turns a saved goal
into simulator input. The file also declares `GoalSimulationInput`, `GoalProjection`, `YearBand`, `PortfolioAssumptions`,
`StressResult`, `StressLine`, `StressScenario` and `WhatIf`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `AssumptionsFor(allocation)` | Expected return and volatility of a mix, using `CapitalMarketAssumptions` and the correlation table. | `PortfolioService.PlanGoalAsync`, `SuggestionEngine.Build`, `AIService.RulesReply`, `AdvisorToolbox` | — |
| `ProjectGoal(input)` | 2,000 paths, monthly steps, SIP step-up each year; probability, inflated target, percentile bands. | `PortfolioService.PlanGoalAsync`, `SuggestionEngine.Build`, `AdvisorToolbox`, `AIService.RulesReply`, `SearchRequiredSip` | `NextGaussian`, `Percentile`, `TotalContributed` |
| `RequiredMonthlySip(input, confidence)` | Smallest SIP (₹500 steps) for an 80% chance, cached; throws if out of reach. | `PortfolioService.PlanGoalAsync`, `SuggestionEngine.Build`, `AdvisorToolbox` | `SearchRequiredSip` |
| `SearchRequiredSip` (private) | Doubles, then bisects. | `RequiredMonthlySip` | `ProjectGoal` |
| `StressTest(holdings, scenario)` | Applies one of `Scenarios` (EquityCrash, RateShock, RupeeFall, Stagflation) per asset class. | `PortfolioService.StressTestAsync`, `AdvisorToolbox` | — |
| `NextGaussian`, `Percentile`, `TotalContributed`, `Money` (private) | Box–Muller normal numbers, percentiles, money rounding. | `ProjectGoal` | — |
| `GoalPlanner.ModelAllocation(profile)` | The model mix for a risk profile (Conservative for none). | `PortfolioService.PlanGoalAsync`, `SuggestionEngine.Build`, `AIService.RulesReply`, `AdvisorToolbox` | — |
| `GoalPlanner.BuildInput` | Goal + portfolio value + assumptions + what-if → `GoalSimulationInput`. | `PortfolioService.PlanGoalAsync`, `SuggestionEngine.Build`, `AIService.RulesReply`, `AdvisorToolbox` | — |

#### Smaller rule classes (all static, all pure)

| Class and method | What it does | Called by | Calls |
|---|---|---|---|
| `ScenarioCalculator.Calculate` ([ScenarioCalculator.cs](../Services/ScenarioCalculator.cs)) | The SIP calculator with an assumed return, year by year (`ScenarioInput` → `ScenarioResult`). | `InvestmentController.Calculator`, `CalculatorData`, `AdvisorToolbox` (`sip_calculator`) | `RequiredSip` |
| `ScenarioCalculator.RequiredSip` | Monthly SIP (rounded up to ₹100) that reaches the target. | `Calculate` | `Calculate` (to confirm) |
| `RiskProfiler.FromScore` ([RiskProfiler.cs](../Services/RiskProfiler.cs)) | Score 5–20 → Conservative … Aggressive. | `PortfolioService.SaveRiskProfileAsync`, `InvestmentController.RiskProfile` | — |
| `RiskProfiler.IsSuitable` | Whether a riskometer level is within the profile's ceiling. | `PortfolioService` (lists, scheme page, trade, SIP, compare), `SuggestionEngine`, `AdvisorToolbox` | — |
| `SuggestionEngine.Build` ([SuggestionEngine.cs](../Services/SuggestionEngine.cs)) | Fund pick per asset class, rebalancing moves (more than `RebalanceBand` 5 points off), SIP per goal for 80%, stock picks for Growth/Aggressive. | `PortfolioService.GetSuggestionsAsync`, `GetInsightsAsync`, `AdvisorToolbox.GetSuggestions` | `GoalPlanner.ModelAllocation`, `BuildInput`, `ISimulationService.AssumptionsFor`, `ProjectGoal`, `RequiredMonthlySip`, `PickFund`, `StockCeiling`, `HasLockIn`, `RiskProfiler.IsSuitable` |
| `SuggestionEngine.StockCeiling`, `HasLockIn`, `PickFund` (private) | Stock budget per profile (20% Aggressive, 10% Growth); lock-in funds are never picked; best fund for a slice. | `Build` | — |
| `PortfolioAnalytics.ValueSeries`, `NavOn` ([PortfolioAnalytics.cs](../Services/PortfolioAnalytics.cs)) | Replays the ledger day by day to draw value against cost. | `PortfolioService.GetPerformanceAsync` | — |
| `PortfolioAnalytics.CashFlows`, `Xirr` | XIRR cash flows and the annualised return (like Excel's XIRR). | `PortfolioService.GetPerformanceAsync` | — |
| `PortfolioAnalytics.TodayChange`, `Movers` | Change since the previous NAV; biggest gains and losses. | `PortfolioService.GetPerformanceAsync`, `GetInsightsAsync` | — |
| `PortfolioHealth.Evaluate` ([PortfolioHealth.cs](../Services/PortfolioHealth.cs)) | Five checks (diversification, concentration, risk fit, cost, goals) scored 0–2 each, and an overall rating. `Tone` maps a status to a colour. | `PortfolioService.GetInsightsAsync` | `Diversification`, `Concentration`, `RiskFit`, `Cost`, `GoalsCheck` (private), `RuleBasedInsights.EquityCeiling` |
| `FundPerspective.Build` ([FundPerspective.cs](../Services/FundPerspective.cs)) | The "AI perspective" paragraphs on a fund or stock page, from its returns against its peers. | `PortfolioService.GetSchemeAsync` | `Purpose`, `Average`, `Signed` (private) |
| `GoalKinds.Infer`, `GoalKinds.Presets`, `GoalCards.Build` ([GoalCards.cs](../Services/GoalCards.cs)) | A goal's kind and icon read from its name; the preset buttons; a goal card (inflated target, progress, chance band). | `InvestmentController.Goals`, `Goals.cshtml`, `Reports/Client.cshtml` | `Ui.ProbabilityBand` |
| `DocumentValidator.Check`, `SafeFileName` ([DocumentValidator.cs](../Services/DocumentValidator.cs)) | File type from its first bytes (PDF, JPEG, PNG) and a matching extension; a safe display name. | `OnboardingService.UploadDocumentAsync` | `Detect` (private) |
| `IndiaTime.Today`, `IndiaTime.Offset` (same file) | Today's date in India (UTC+5:30). | Every service that needs a date, `ClientController`, `OnboardingPageBuilder`, view models | `TimeProvider.GetUtcNow` |
| `Inr.Format`, `Inr.Compact` ([Inr.cs](../Services/Inr.cs)) | `₹1,00,000` grouping and `₹4.50 L` / `₹2.50 Cr`. | Views, `PortfolioService`, `InvestmentController`, `AdvisorToolbox` | — |
| `ServiceResult.Ok`, `ServiceResult.Fail` ([ServiceResult.cs](../Services/ServiceResult.cs)) | The result of a command, with a message for the user. | Every command service | — |

#### `ReportService` and `Csv` ([ReportService.cs](../Services/ReportService.cs))

Client reports (`IReportService`) and the CSV writer. Also declares `ClientReportViewModel` (with the list
`ClientReportViewModel.Reports`).

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `GetClientReportAsync` | Everything the report page shows for one client. | `ReportsController.Index`, `ClientReport` | `IClientRepository.GetProfileAsync`, `ReadinessService.Evaluate`, `OnboardingRequirements.Steps`, `IOnboardingRepository.GetHistoryAsync`, `IPortfolioService.GetPortfolioAsync`, `GetTransactionsAsync` |
| `ExportCsvAsync` | CSV of transactions, holdings, verification, onboarding or SIPs; `null` for other reports. | `ReportsController.Export`, `AdminExport` | `IReportRepository.GetTransactionsTableAsync`, `IPortfolioService.GetPortfolioAsync`, `GetSipPageAsync`, `IOnboardingRepository.GetHistoryAsync`, `OnboardingRequirements.Evaluate`, `Csv.Build`, `Csv.FromDataTable` |
| `Csv.Build` | Header + rows as UTF-8 CSV with a byte-order mark. | `ExportCsvAsync`, `FromDataTable` | `Format`, `Field` (private) |
| `Csv.FromDataTable` | A `DataTable` (from `SqlDataAdapter`) as CSV. | `ExportCsvAsync` | `Build` |

#### `SearchService` ([SearchService.cs](../Services/SearchService.cs))

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `SearchAsync(user, query)` | Pages for the role; plus funds and stocks for a client, or clients for an admin. | `SearchController.Index` | `IInvestmentRepository.GetSchemesAsync`, `IAdminRepository.SearchClientsAsync`, `Score` |
| `Score` (private) | 3 title starts with, 2 contains, 1 keyword match. | `SearchAsync` | — |

#### `NavTopUpService` ([NavTopUpService.cs](../Services/NavTopUpService.cs))

A hosted service (runs once when the app starts).

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `StartAsync` | Opens a DI scope and tops up prices; logs a warning on failure instead of stopping the site. | ASP.NET Core host at start-up | `TopUpAsync` |
| `TopUpAsync` (static) | Adds the synthetic NAVs for every business day since each scheme's last NAV. | `StartAsync`, tests | `IInvestmentRepository.GetLatestNavDatesAsync`, `GetSchemesAsync`, `NavGenerator.Series`, `AddNavPointsAsync` |
| `StopAsync` | Nothing to stop. | Host | — |

#### `AIService` ([AIService.cs](../Services/AIService.cs))

Runs the AI features (`IAIService`). The same file holds `ChatHistory`, `AdvisorToolbox`, `RuleBasedInsights` and the
records `ChatTurn`, `AdvisorReply`, `ToolCallRecord`, `AdvisorToolDefinition`, `AdvisorContext`, `SchemeReturns`.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `IsConfigured`, `IsAvailableAsync` | AI switched on with a model set; and the model actually installed and answering. | `ClientController.Dashboard`, `AiDrawerViewComponent` | `IChatModel.IsAvailableAsync` |
| `GetInsightsAsync` | "Review my portfolio" with the model (`InsightsQuestion`), or `RulesReply` in mock mode; logged as `Insights`. | `AIController.Insights` | `LoadAsync`, `RunAsync`, `RulesReply`, `LogAsync` |
| `AskAsync` | A chat answer, logged as `ClientAssistant`. | `AIController.Ask`, the evaluation | `LoadAsync`, `RunAsync`, `RulesAnswerAsync`, `LogAsync` |
| `SummariseClientAsync` | Admin briefing: facts from `RuleBasedInsights`, rewritten by the model with no tools; logged as `AdminSummary`. | `AIController.ClientSummary` | `IClientRepository.GetProfileAsync`, `ReadinessService.Evaluate`, `IOnboardingRepository.GetHistoryAsync`, `RuleBasedInsights.SummariseOnboarding`, `SummariseInvestments`, `IChatModel.ChatAsync`, `GroundingCheck.FindUnsupportedFigures`, `LogAsync` |
| `SystemPrompt` | The numbered rules and tool guide for a small model. | `RunAsync`, the evaluation's `DatasetGenerator` | — |
| `BuildContextAsync` (static) | The ledger and each instrument's returns for the tools. | `ToolboxAsync`, the evaluation | `IInvestmentRepository.GetTransactionsAsync`, `PortfolioService.ReturnsAsync` |
| `RunAsync` (private) | The tool loop (see 3.11); falls back to mock mode on `LocalModelUnavailableException`. | `GetInsightsAsync`, `AskAsync` | `ToolboxAsync`, `SystemPrompt`, `ChatHistory.Sanitize`, `IChatModel.ChatAsync`, `AdvisorToolbox.Execute`, `Local` |
| `RulesAnswerAsync`, `RulesReply` (private) | Mock-mode answer from `RulesAssistant`, or the general notes from `RuleBasedInsights.Generate`. | `AskAsync`, `RunAsync`, `GetInsightsAsync` | `RulesAssistant.Answer`, `GroundingCheck.FindUnsupportedFigures`, `GoalPlanner`, `ISimulationService` |
| `LoadAsync`, `ToolboxAsync`, `Local`, `LogAsync` (private) | Load the portfolio; build the toolbox; wrap a model answer with the grounding check; write the AI log. | The methods above | `IPortfolioService.GetPortfolioAsync`, `IInvestmentRepository.GetSchemesAsync`, `GroundingCheck.FindUnsupportedFigures`, `IAiLogRepository.AddAsync` |
| `ChatHistory.Sanitize` | Keeps user/assistant turns, 4,000 characters each, the last 12, 16,000 in total. | `AIController.Ask`, `RunAsync` | — |

#### `AdvisorToolbox` (in [AIService.cs](../Services/AIService.cs))

The twelve read-only tools the model may call. Numbers in AI answers come from here, never from the model's own
arithmetic. It is created per request by `AIService.ToolboxAsync` (and by `RulesAssistant` in mock mode).

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `Definitions` | The 12 tool names, descriptions and JSON input schemas sent to the model. | `AIService.RunAsync` | — |
| `Execute(name, inputJson)` | Runs one tool, records it in `Calls`, and turns bad input into an `{"error": ...}` result. | `AIService.RunAsync`, `RulesAssistant.Answer` | the private tool methods below |
| `GetPortfolio` | `get_portfolio`: value, cost, gains, holdings, allocation, SIPs, goals with `goal_id`, model mix. | `Execute` | `Inr.Compact` |
| `GetTransactions`, `SchemePerformance`, `GetOnboardingStatus` | `get_transactions`, `scheme_performance`, `get_onboarding_status`. | `Execute` | the `AdvisorContext` data, `PortfolioViewModel.Readiness` |
| `SipCalculator`, `SimulateSip`, `ProjectGoal`, `StressTest`, `RiskMetrics` | `sip_calculator`, `simulate_sip`, `project_goal` (with `FindGoal`), `stress_test`, `risk_metrics`. | `Execute` | `ScenarioCalculator.Calculate`, `ISimulationService.ProjectGoal`, `RequiredMonthlySip`, `AssumptionsFor`, `StressTest`, `GoalPlanner.BuildInput`, `AllocationFor`, `Number` |
| `CompareFunds`, `LookupKnowledge`, `GetSuggestions` | `compare_funds`, `lookup_knowledge`, `get_suggestions`. | `Execute` | `RiskProfiler.IsSuitable`, `KnowledgeBase.Search`, `SuggestionEngine.Build` |
| `MaxExtraSip`, `MaxHaircut` | What-if limits shared with the planner page. | `InvestmentController.Planner`, `ProjectGoal` | — |

#### Other AI helpers

| Class and method | What it does | Called by | Calls |
|---|---|---|---|
| `RuleBasedInsights.Generate` (in [AIService.cs](../Services/AIService.cs)) | Mock-mode notes: readiness, empty portfolio, equity above the profile's ceiling, cash drag, concentration, realised gains, goal bands. | `AIService.RulesReply` | `EquityCeiling` |
| `RuleBasedInsights.SummariseOnboarding`, `SummariseInvestments` | The facts of the admin summary. | `AIService.SummariseClientAsync` | — |
| `RuleBasedInsights.EquityCeiling` | Typical maximum equity share per profile. | `Generate`, `PortfolioHealth`, `AdvisorToolbox` | — |
| `RulesAssistant.Answer` ([RulesAssistant.cs](../Services/RulesAssistant.cs)) | Mock mode: picks a tool from the question's words (SIP what-if, "What is", suggest, crash, goals, transactions, onboarding, returns, risk, allocation, value) and writes the answer from its output. `WhatICanAnswer` lists what it understands. | `AIService.RulesAnswerAsync` | `AdvisorToolbox.Execute`, and private helpers such as `SipWhatIf`, `Goals`, `Suggest`, `Read` |
| `GroundingCheck.FindUnsupportedFigures` ([GroundingCheck.cs](../Services/GroundingCheck.cs)) | Lists every ₹ amount or % in an answer that matches no number in the tool outputs or the question, comparing sizes and allowing for rounding. | `AIService.Local`, `RulesAnswerAsync`, `SummariseClientAsync` | `Figures`, `CollectNumbers`, `Walk` (private) |
| `GroundingCheck.Mentions` | Whether a text states a value. | The evaluation and tests only | `Figures` |
| `KnowledgeBase.Search`, `KnowledgeBase.Articles` ([KnowledgeBase.cs](../Services/KnowledgeBase.cs)) | Approved explanations (riskometer, SIP, NAV, ELSS, capital gains …) found by keyword. | `AdvisorToolbox.LookupKnowledge` | `Score` (private) |
| `OllamaChatModel.ChatAsync` ([LocalChatModel.cs](../Services/LocalChatModel.cs)) | Sends `POST api/chat` (non-streaming, with tools and `temperature`/`num_ctx`), reads tool calls, marks a reply cut off at the length limit, and throws `LocalModelUnavailableException` when the AI can't be reached. | `AIService.RunAsync`, `SummariseClientAsync` | `ToJson`, `TryParseTextToolCall`, `ArgumentsJson` (private) |
| `OllamaChatModel.IsAvailableAsync` | `GET api/tags` within 3 seconds and checks the configured model is installed. | `AIService.IsAvailableAsync`, `/health/details` | — |
| `LocalAiOptions` | The `LocalAi` settings: `Enabled`, `BaseUrl`, `Model`, `MaxToolRounds`, `TimeoutSeconds`, `Temperature`, `ContextTokens`, `KeepAlive`. | `Program.cs`, `AIService`, `OllamaChatModel` | — |

### 4.4 Data

Every repository interface (in [Repositories.cs](../Data/Repositories.cs)) has two implementations: the ADO.NET class
for SQL Server and `DemoDataStore`. Services only see the interfaces. Repositories turn SQL errors into
`BusinessRuleException`, `DuplicateValueException` or `ConcurrencyException`, so no `SqlException` reaches a service.

#### Shared database helpers

| Class and method | What it does | Called by | Calls |
|---|---|---|---|
| `IDb.OpenAsync` / `SqlDb` ([Db.cs](../Data/Db.cs)) | Opens a `SqlConnection` from the `WealthDb` connection string (ADO.NET pools them). | Every SQL repository | — |
| `SqlHelpers.AddParam`, `AddDecimal`, `Command` | Add a typed parameter (null → SQL NULL); a `DECIMAL` with precision and scale; create a command inside a transaction. | Every SQL repository, `WorkflowSql`, `DatabaseSetup` | — |
| `SqlHelpers.Str`, `StrOrNull`, `Int`, `IntOrNull`, `Long`, `Dec`, `DecOrNull`, `Date`, `DateOrNull`, `Bool`, `Guid` | Read a column by name. | Every SQL repository | — |
| `SqlErrors.IsUniqueViolation`, `IsConstraintViolation` | Recognise SQL errors 2627/2601 and 547. | `UserRepository`, `ClientRepository` (`IsConstraintViolation` has no caller) | — |
| `SqlProbe.CanConnect` | Opens a connection within a time limit; never throws. | `Program.cs`, the SQL test fixture | — |
| `SqlProbe.SchemaIsCurrent` | Checks the `InstrumentType` column exists (a database from before stocks is unusable). | `Program.cs`, `DatabaseSetup.EnsureAsync` | — |
| `SqlProbe.ProceduresAreCurrent` | Checks `usp_SearchClients` has this version's `@CreatedFrom` and `'AwaitingReview'`. | `DatabaseSetup.RefreshProceduresAsync` | — |
| `DataModes.Resolve` ([DataMode.cs](../Data/DataMode.cs)) | `Sql`, `Demo`, or `Auto` (SQL if it connects); anything else stops start-up. `DataModeInfo.IsDemo` is shown in the UI and `/health/details`. | `Program.cs` | the `canConnect` function it is given |
| `DatabaseSetup.EnsureAsync` ([DatabaseSetup.cs](../Data/DatabaseSetup.cs)) | Creates the database from the scripts if missing; leaves an existing current one alone (refreshing its procedures); reports or rebuilds an outdated one. | `Program.cs` (`--setup-database`) | `SqlProbe.SchemaIsCurrent`, `RefreshProceduresAsync`, `SqlScriptRunner.RunAsync` |
| `DatabaseSetup.RefreshProceduresAsync`, `RefreshConfiguredDatabaseAsync` | Rerun script 04 only if the procedures are old (no data changes). | `Program.cs`, `EnsureAsync` | `SqlProbe.ProceduresAreCurrent`, `SqlScriptRunner.RunAsync` |
| `SqlScriptRunner.FindScriptsFolder`, `RunAsync`, `Batches` ([SqlScriptRunner.cs](../Data/SqlScriptRunner.cs)) | Find `SQL Scripts`; run scripts the way SSMS does, split at `GO` lines, optionally under another database name (for tests). | `Program.cs`, `DatabaseSetup`, the SQL tests | — |
| `WorkflowSql.ApplyEditAsync` ([WorkflowSql.cs](../Data/WorkflowSql.cs)) | After a section save, inside the caller's transaction: section back to `PendingReview`, editor stamped, step moved on, one `AdminAssistanceLog` row per changed field, an `AssistedEdit` history row, and any status move. | `ClientRepository.InTransactionAsync` | `ApplyStatusChangeAsync`, `InsertHistoryAsync` |
| `WorkflowSql.ApplyStatusChangeAsync` | Moves the status with `WHERE Status = @From` (else `ConcurrencyException`), stamps the dates and who did it, writes history. | `ApplyEditAsync`, `OnboardingRepository.ChangeStatusAsync`, `ReviewSectionAsync` | `InsertHistoryAsync` |
| `WorkflowSql.InsertHistoryAsync`, `Truncate` | One `dbo.ClientVerificationHistory` row; cut text to a column's size. | `WorkflowSql`, `OnboardingRepository`; `Truncate` also by other repositories and `DemoDataStore` | — |

#### `UserRepository` ([UserRepository.cs](../Data/UserRepository.cs)) — `IUserRepository`

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `GetByEmailAsync`, `GetByIdAsync` | One login with its role name. | `AuthenticationService`, `AccountController.ProfileViewAsync`, `OnValidatePrincipal` | `GetOneAsync` (private) |
| `RegisterClientAsync` | One transaction: `Users`, `Clients`, `ClientOnboarding` and nine `OnboardingSectionStatus` rows. | `AuthenticationService.RegisterAsync` | `SqlErrors.IsUniqueViolation` |
| `RecordSuccessfulLoginAsync`, `RecordFailedLoginAsync`, `UpdatePasswordHashAsync` | Sign-in bookkeeping, lockout and password changes. | `AuthenticationService` | — |

#### `ClientRepository` ([ClientRepository.cs](../Data/ClientRepository.cs)) — `IClientRepository`

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `GetClientIdForUserAsync` | The client id of a login. | `AuthenticationService.SignInAsync` | — |
| `GetProfileAsync` | The whole profile in one round trip: one command with nine SELECTs read with `NextResultAsync` (file bytes not loaded). | Most services, `OnboardingPageBuilder`, `ClientController`, `AccountController`, `AiDrawerViewComponent` | — |
| `SaveRegistrationAsync`, `SaveKycAsync`, `SavePersonalAsync`, `SaveHolderAsync`, `RemoveHolderAsync`, `SaveNriAsync`, `SaveNomineeAsync`, `RemoveNomineeAsync`, `SetNomineeDecisionAsync`, `SaveBankAsync`, `AddDocumentAsync` | Each saves one section and its workflow bookkeeping in one transaction. `SaveKycAsync` also marks sections that no longer apply and deletes their data; `AddDocumentAsync` keeps the old document but marks it not current. | `OnboardingService` (the matching method) | `InTransactionAsync`, `UpsertHolderAsync`, `AddEditor` |
| `GetDocumentFileAsync` | One document's bytes, only for that client. | `OnboardingController.Document`, `AdminService.GetDocumentAsync` | — |
| `SaveRiskProfileAsync` | Stores the profile and score. | `PortfolioService.SaveRiskProfileAsync` | — |
| `InTransactionAsync` (private) | Runs a section's write and `WorkflowSql.ApplyEditAsync` in one `SqlTransaction`; a duplicate PAN becomes `DuplicateValueException`. | Every save method | `WorkflowSql.ApplyEditAsync` |
| `UpsertHolderAsync`, `AddEditor`, `SectionOf` (private) | Update-or-insert a holder; add the editor parameters; Guardian or JointHolders section. | Save methods | — |

#### `OnboardingRepository` ([OnboardingRepository.cs](../Data/OnboardingRepository.cs)) — `IOnboardingRepository`

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `ChangeStatusAsync` | A status move in its own transaction. | `OnboardingService.SubmitAsync`, `VerificationService` | `WorkflowSql.ApplyStatusChangeAsync` |
| `SetCurrentStepAsync` | Sets the furthest step. | `OnboardingService.SubmitAsync` | — |
| `ReviewSectionAsync` | Saves a section review (and an optional status move) with a `SectionReviewed` history row. | `VerificationService.ReviewSectionAsync`, `ReviewDocumentAsync` | `WorkflowSql.ApplyStatusChangeAsync`, `InsertHistoryAsync` |
| `ReviewDocumentAsync` | Accepts or rejects a current document with a `DocumentReviewed` history row. | `VerificationService.ReviewDocumentAsync` | `WorkflowSql.InsertHistoryAsync` |
| `GetHistoryAsync`, `GetAssistanceAsync` | The client's timeline; the assisted-edit log. | `ClientController`, `OnboardingPageBuilder`, `AdminService`, `ReportService`, `AIService` | — |
| `RespondToAssistanceAsync` | Records the client's answer on a batch; a dispute sends the section back with the comment. | `OnboardingService.RespondToAssistanceAsync` | `WorkflowSql.InsertHistoryAsync` |

#### `AdminRepository` ([AdminRepository.cs](../Data/AdminRepository.cs)) — `IAdminRepository`

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `SearchClientsAsync` | Runs `dbo.usp_SearchClients`; the total comes back in an OUTPUT parameter. | `AdminService`, `SearchService` | — |
| `GetDashboardCountsAsync` | Runs `dbo.usp_GetAdminDashboardCounts`. | `AdminService`, `_Sidebar.cshtml` (the "awaiting review" badge) | — |
| `AddActivityAsync` | One `dbo.AdminActivityLog` row. | `AdminService`, `VerificationService.AddNoteAsync`, `AuthenticationService.ResetClientPasswordAsync`, `ReportsController.AdminExport` | — |
| `GetActivityAsync` | One client's admin activity. | `AdminService.GetClientAsync` | — |
| `GetActivityFeedAsync` | Workflow events and admin actions across clients: a `UNION ALL` in a CTE, filtered, paged with `OFFSET/FETCH`. | `AdminService.GetDashboardAsync`, `GetActivityPageAsync` | — |

#### `InvestmentRepository` ([InvestmentRepository.cs](../Data/InvestmentRepository.cs)) — `IInvestmentRepository`

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `GetSchemesAsync`, `GetSchemeAsync` | The catalogue (funds and stocks) with each one's latest NAV from `dbo.vw_LatestNav`. | `PortfolioService`, `AIService`, `SearchService`, `NavTopUpService` | `ReadScheme` (private) |
| `GetNavHistoryAsync`, `GetLatestNavDatesAsync` | NAVs between two dates; the newest NAV date per scheme. | `PortfolioService`; `NavTopUpService` | — |
| `AddNavPointsAsync` | Many NAV rows at once with `SqlBulkCopy`. | `NavTopUpService.TopUpAsync` | — |
| `GetHoldingsAsync` | Runs `dbo.usp_GetClientPortfolio`. | `PortfolioService` | — |
| `GetTransactionsAsync` | The ledger, filtered by `TransactionFilter`. | `PortfolioService`, `AIService` | — |
| `ExecuteTradeAsync` | One order, all or nothing (see 3.7). | `PortfolioService.TradeAsync`, `RunDueInstalmentsAsync` | `TradeMath.Buy`, `TradeMath.Redeem` |
| `GetSipPlansAsync`, `GetDueSipPlansAsync`, `CreateSipPlanAsync`, `UpdateSipStatusAsync` | SIP plans with totals; due plans; create; change status. | `PortfolioService` | `ReadPlansAsync` (private) |
| `GetGoalsAsync`, `GetGoalAsync`, `SaveGoalAsync`, `DeleteGoalAsync` | Goals, always scoped to the client. | `PortfolioService`, `AiDrawerViewComponent` (`GetGoalsAsync`), `DemoSeeder` | `ReadGoal` (private) |

#### `ReportRepository` ([ReportRepository.cs](../Data/ReportRepository.cs)) and `AiLogRepository` ([AiLogRepository.cs](../Data/AiLogRepository.cs))

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `GetAumByAssetClassAsync`, `GetOnboardingFunnelAsync`, `GetClientsByTypeAndStatusAsync`, `GetTopSchemesAsync` | Run `dbo.usp_Report_AumByAssetClass`, `usp_Report_OnboardingFunnel`, `usp_Report_ClientsByTypeAndStatus`, `usp_Report_TopSchemes`. | `AdminService.GetDashboardAsync`, `GetReportsAsync` | `ReadAsync` (private) |
| `GetTransactionsTableAsync` | The ledger as a `DataTable`, filled by `SqlDataAdapter.Fill`. | `ReportService.ExportCsvAsync` | — |
| `AiLogRepository.AddAsync`, `GetRecentAsync` | Write one `dbo.AIAnalysisLogs` row; read the latest for a client. | `AIService.LogAsync`; `AdminService.GetClientAsync` | — |

#### `DemoDataStore` ([DemoDataStore.cs](../Data/DemoDataStore.cs)) and `DemoSeeder` ([DemoSeeder.cs](../Data/DemoSeeder.cs))

`DemoDataStore` implements all seven interfaces in memory. One lock (`_gate`) guards every operation, every read
returns copies, and it applies the same rules as the SQL constraints and transactions (unique email and PAN, one
current document per type, status moves that check the current status, no overselling). It uses the same `TradeMath`
and `WorkflowSql.Truncate` as the SQL side. The `WorkflowContract` tests (run as `InMemoryWorkflowTests` and `SqlWorkflowTests`) run the same checks on both to keep them equal.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| All interface methods (`GetByEmailAsync` … `GetRecentAsync`) | The in-memory version of each repository method above. | The services, through DI in demo mode; the tests | the private helpers below |
| `AddAdmin`, `AddScheme` | Add an admin login; add a scheme with its NAVs up to a date. | `DemoSeeder`, tests | `NavGenerator.Series` |
| `SetActive` | Enables or disables a login. | No caller found | — |
| `Edit` (private) | The in-memory version of a section save's transaction: check the status move, change the data, then the bookkeeping. | Every save method | `ApplyStatusChange`, `AddHistory` |
| `ApplyStatusChange`, `AddHistory`, `UpsertHolder`, `ClientOrThrow`, `NameOf`, `LatestNav`, `WithLatestNav`, `PlanWithTotals`, `FilterTransactions`, `Normalise`, `Copy` (private) | Status moves, history rows, holders, lookups, latest NAV, SIP totals, transaction filters and copies. | The interface methods | — |
| `DemoSeeder.CreateSeeded`, `SeedAsync` | Build a store with the same people and data as `03_SeedDemoData.sql`: two admins, nine clients covering all eight statuses, schemes, stocks, the ledger and goals. | `Program.cs` (demo mode), tests, the evaluation | `AddAdmin`, `AddSchemes`, `SeedPeopleAsync` (private) |
| `DemoSeeder.AddSchemes` | The 12 funds and 15 stocks with their synthetic prices. | `SeedAsync`, the evaluation | `DemoDataStore.AddScheme` |
| `DemoSeeder.SamplePdf` | A tiny one-page PDF marked as a synthetic sample. | `SeedPeopleAsync`, tests | — |

### 4.5 Models

Plain data classes and a few rules that both stores share ([Models/](../Models)).

| File | Classes | Methods that matter | Used by |
|---|---|---|---|
| [Constants.cs](../Models/Constants.cs) | `Roles`, `EditorRoles`, `ClientTypes`, `HoldingModes`, `HolderRoles`, `OnboardingStatuses`, `Sections`, `ReviewStatuses`, `NomineeDecisions`, `DocumentTypes`, `DocumentReviewStatuses`, `HistoryEvents`, `AdminActions`, `InstrumentTypes`, `TransactionTypes`, `SipStatuses`, `BankAccountTypes`, `Occupations`, `IncomeBands`, `Relationships`, `RiskProfiles`, `RiskLevels`, `AiFeatures`, `AiModes` | Each `Label(...)` turns a stored code into words. `OnboardingStatuses.ClientCanEdit` says when a client may edit. `Sections.StepOf` maps a section to its step. The strings must match the SQL CHECK constraints. | Everywhere |
| [Security.cs](../Models/Security.cs) | `User`, `NewClientRegistration` | — | `AuthenticationService`, `UserRepository` |
| [ClientProfile.cs](../Models/ClientProfile.cs) | `Client`, `ClientHolder`, `ClientPersonalDetails`, `ClientNriDetails`, `Nominee`, `BankDetails`, `ClientDocument`, `DocumentFile`, `NewDocument`, `ClientProfile` | `ClientProfile.Primary`, `Guardian`, `JointHolders`, `Document(type)`, `Section(code)`; `BankDetails.MaskedAccountNumber` | Services, repositories, views |
| [OnboardingRecords.cs](../Models/OnboardingRecords.cs) | `ClientOnboarding`, `SectionReview`, `VerificationEvent`, `AssistanceEntry`, `AdminActivity`, `FieldChange`, `AssistanceBatch`, `StatusChange`, `SectionEdit`, `KycUpdate`, `SectionReviewUpdate`, `DocumentReviewUpdate`, `AssistanceResponse` | `SectionEdit.IsAssisted`. These records carry an edit and its audit data from the services to the repositories. | `OnboardingService`, `VerificationService`, repositories |
| [Investments.cs](../Models/Investments.cs) | `MutualFundScheme`, `NavPoint`, `PortfolioHolding`, `Transaction`, `SipPlan`, `TradeRequest`, `TradeResult`, `TradeOutcome`, `TradeMath` | `TradeMath.Buy` and `TradeMath.Redeem` (units to 4 decimals, rupees to 2, average-cost realised gain); `PortfolioHolding.CurrentValue`, `Gain`, `GainPercent`; `IsStock` | `InvestmentRepository.ExecuteTradeAsync`, `DemoDataStore.ExecuteTradeAsync`, `PortfolioService` |
| [NavGenerator.cs](../Models/NavGenerator.cs) | `NavGenerator` | `Series` (every business-day NAV), `IsBusinessDay`, `Uniform` (hash-based number matching SQL Server exactly), `SeriesStart` | `NavTopUpService`, `DemoDataStore.AddScheme`, `PortfolioService` (`SeriesStart`) |
| [Goal.cs](../Models/Goal.cs) | `Goal` | — | `PortfolioService`, `SimulationService` |
| [ReportRows.cs](../Models/ReportRows.cs) | `AumByAssetClassRow`, `OnboardingFunnelRow`, `ClientsByTypeRow`, `TopSchemeRow`, `DashboardCounts`, `ClientSearchCriteria`, `ClientSearchRow`, `SearchPage<T>`, `ActivityRecord`, `ActivityFilter`, `TransactionFilter`, `AiLogEntry` | `SearchPage<T>.PageCount`; `ActivityFilter.Kinds` and `Types` map the page's kinds to event types; `ClientSearchCriteria.SortColumns` and `AwaitingReview` | Repositories, `AdminService`, `ReportService` |
| [DomainExceptions.cs](../Models/DomainExceptions.cs) | `BusinessRuleException`, `DuplicateValueException`, `ConcurrencyException` | — | Thrown by repositories and `TradeMath`, caught by services |
| [ErrorViewModel.cs](../Models/ErrorViewModel.cs) | `ErrorViewModel` | `ShowRequestId` | `HomeController.Error` |

### 4.6 ViewModels

Form inputs (with DataAnnotations that both the browser and the server check) and page models
([ViewModels/](../ViewModels)).

| File | Classes | Methods that matter (called by) |
|---|---|---|
| [LoginViewModel.cs](../ViewModels/LoginViewModel.cs), [RegistrationViewModel.cs](../ViewModels/RegistrationViewModel.cs), [AccountViewModels.cs](../ViewModels/AccountViewModels.cs) | `LoginViewModel`, `RegistrationViewModel`, `ChangePasswordViewModel`, `ProfilePageViewModel` | `LoginViewModel.IsAdmin` (the `Login.cshtml` view) |
| [OnboardingInputs.cs](../ViewModels/OnboardingInputs.cs) | `KycInput`, `PersonalInput`, `HolderInput`, `NriInput`, `NomineeInput`, `BankInput`, `AssistInput`, the option lists (`Genders`, `TaxResidencies`, `NriAccountTypes`, `HoldingModesList`, `HolderRolesList`, `IndianStates`), `OneOfAttribute` | `OneOfAttribute.IsValid` checks a value is one of a list (model binding) |
| [OnboardingPages.cs](../ViewModels/OnboardingPages.cs) | `OnboardingPage` and its subclasses `RegistrationPage`, `KycPage`, `PersonalPage`, `NomineesPage`, `BankPage`, `DocumentsPage`, `ReviewPage`; `ClientDashboardViewModel`; `SectionsView`, `SectionsMode`; `OnboardingForms` | `OnboardingPage.Url` (form addresses in the views), `OnboardingPage.StepPages` (`OnboardingController.Index`, `_Stepper`); `OnboardingForms.Kyc`, `Personal`, `Holder`, `Nri`, `Nominee`, `Bank` fill forms from saved data (`OnboardingPageBuilder`) |
| [AdminViewModels.cs](../ViewModels/AdminViewModels.cs) | `AdminDashboardViewModel`, `ActivityPageViewModel`, `ClientSearchViewModel`, `AdminClientDetailViewModel`, `ApplicationProblems`, `AssistPageViewModel<TInput>`, `AdminReportsViewModel` | `ClientSearchViewModel.ToCriteria` (`AdminController.Clients`) and `Route` (sort and page links in `Clients.cshtml`); `ActivityPageViewModel.ToFilter` (`AdminService`) and `Query` (`Activity.cshtml`); `AdminClientDetailViewModel.CanStartReview`, `CanReviewSections`, `CanAssist`, `CanReject`, `Problems`; `ApplicationProblems.For` explains a rejected or returned application (`_ApplicationProblems.cshtml`). `AssistPageViewModel<TInput>` is declared but not used. |
| [PortfolioViewModel.cs](../ViewModels/PortfolioViewModel.cs) | `PortfolioViewModel`, `AllocationSlice`, `InsightsViewModel`, `GoalPlanViewModel`, `GoalInput`, `SchemeListViewModel`, `SchemeRow`, `SchemeFilter`, `SchemeDetailViewModel`, `CompareViewModel`, `CompareItem`, `TradeInput`, `SipInput`, `SipPageViewModel`, `TransactionListViewModel`, `RiskProfileInput` | `PortfolioViewModel.CurrentValue`, `TotalInvested`, `Gain`, `GainPercent`; `TransactionListViewModel.PageCount` and `PageRows` (paging); `RiskProfileInput.Score` and `Questions`; `SchemeFilter.Sorts`, `IsFiltered` |
| [Ui.cs](../ViewModels/Ui.cs) | `Ui`, `Nav`, `StepperView`, `SideLink`, `CopilotViewModel`, `EmptyState` | `Ui.StatusTone`, `StatusLabel`, `ProbabilityBand` (also `GoalCards.Build`), `AssetColor`, `AssetHex`, `EditorLabel` (also `ReportService`), `HistoryLabel`, `Activity`, `Ago`, `When`, `Day`, `IndiaDay` — display helpers for the views. `Nav.Is` marks the current sidebar link. |

### 4.7 ViewComponents

#### `AiDrawerViewComponent` ([AiDrawerViewComponent.cs](../ViewComponents/AiDrawerViewComponent.cs))

Renders the "Ask AI" drawer on client pages.

| Method / action | What it does | Called by | Calls |
|---|---|---|---|
| `InvokeAsync` | Returns nothing unless the user is a client whose onboarding is (or was) investment-ready. Asks whether the AI is running at most every 30 seconds (cache key `ai-available`) and passes the goal names to the `_Copilot` partial. | `_Layout.cshtml` (`Component.InvokeAsync("AiDrawer")`) | `IClientRepository.GetProfileAsync`, `IMemoryCache`, `IAIService.IsAvailableAsync`, `IInvestmentRepository.GetGoalsAsync` |

### 4.8 Views (by folder)

Razor views turn view models into HTML. MVC finds a view by controller and action name, then in `Views/Shared`.

| Folder | Rendered by | What is in it |
|---|---|---|
| [Views/Home](../Views/Home) | `HomeController` | `Index` (landing page), `Privacy` (assumptions), `Design` (the style guide, uses `OnboardingStatusMachine.Table`), `Status` (friendly error-status page) |
| [Views/Account](../Views/Account) | `AccountController` | `Login` (both sign-in pages), `Register`, `Profile` with the `_ChangePassword` partial, `AccessDenied`, `ForgotPassword` |
| [Views/Client](../Views/Client) | `ClientController` | `Dashboard`: onboarding status and steps, changes to confirm, then the portfolio, value chart and insight card |
| [Views/Onboarding](../Views/Onboarding) | `OnboardingController` and `AssistController` | `Registration` (assist only), `Kyc`, `Personal`, `Nominees`, `Bank`, `Documents`, `Review`. The same views serve both controllers; `OnboardingPage.FormBase` decides where the forms post, and `_AssistFields` adds the reason box on assist pages |
| [Views/Admin](../Views/Admin) | `AdminController` | `Index` (dashboard), `Clients` (search), `Client` (detail tabs and the actions panel), `Activity`, and the `_ApplicationProblems` partial |
| [Views/Investment](../Views/Investment) | `InvestmentController` | `Schemes` and `Stocks` (both use `_Explorer`), `Scheme`, `Compare`, `Trade`, `Holdings`, `Transactions`, `Sip`, `RiskProfile`, `Goals`, `Planner`, `StressTest`, `Calculator`, `Insights`, `Suggestions`; `_Blocked` explains why investing isn't open yet |
| [Views/Reports](../Views/Reports) | `ReportsController` | `Client` (all seven client reports, for a client or an admin), `Overview` (admin reports) |
| [Views/Shared](../Views/Shared) | Layouts and partials | `_Layout` (sidebar, top bar, toasts, confirm dialog, search modal, AI drawer), `_AuthLayout` (sign-in pages), `_Sidebar`, `_BrandMark`, `_Stepper`, `_OnboardingHeader`, `_ProfileSections` (renders a `SectionsView`), `_HolderForm`, `_AssistFields`, `_Copilot` (the AI chat panel), `_ValueChart`, `_AllocationBar`, `_FanChart` (server-drawn SVG), `_EmptyState`, `_ValidationScriptsPartial`, `Error`, and `Components/AiDrawer/Default.cshtml` for the view component |

### 4.9 LocalAI

[LocalAI/](../LocalAI) holds AIWealth Advisor, a private Ollama instance that listens on `127.0.0.1:11535` only and is
separate from any other Ollama on the PC. The web app reaches it only through `IChatModel` / `OllamaChatModel`.

| File | Job |
|---|---|
| `runtime/ollama.exe` | The engine (CPU build), started by `start-ai.ps1` or the launcher |
| `models/` | The model files: `aiwealth-advisor:3b` and `aiwealth-advisor:7b` (built on Qwen 2.5) |
| `Modelfile.3b`, `Modelfile.7b` | How each AIWealth Advisor model is built from its base model |
| `ai-env.ps1` | Sets the per-session environment (`OLLAMA_HOST`, `OLLAMA_MODELS` …), the same values as `AppLayout.LocalAiEnvironment` |
| `setup-ai.ps1`, `start-ai.ps1`, `stop-ai.ps1`, `ai.ps1` | Download and build the models; start; stop; run an Ollama command against this instance only |
| `run-eval.ps1` | Runs the AI evaluation (`Tests/AIWealthSimulator.Eval`) |
| `install-finetuned.ps1`, `finetune/` | Optional fine-tuning kit: a notebook, a prompt template, and a script that installs and evaluates a fine-tuned model |
| `logs/` | Server and evaluation logs |

### 4.10 Launcher

[Launcher/](../Launcher) builds `AIWealthSimulator.exe`, a console program that runs the whole stack for a user with
one double-click. It is a separate project (`AIWealthSimulator.Launcher.csproj`).

| Class and method | What it does | Called by | Calls |
|---|---|---|---|
| `Program.Main` ([Program.cs](../Launcher/Program.cs)) | Parses options and runs one command. | The user (double-click or command line) | `LauncherOptions.Parse`, `Help`, `SetupAsync`, `StatusAsync`, `Stop`, `StartAsync` |
| `StartAsync` | Starts or reuses the AI and the server, checks them, opens the browser, waits, then stops what it started (see 3.2). | `Main` | `AppLayout.FindServer`, `FindLocalAi`, `ChildProcessJob`, `AnswersAsync`, `StartLogged`, `WaitForAsync`, `ModelsAsync`, `PortInUse`, `DetailsAsync`, `OpenBrowser` |
| `SetupAsync`, `SetupAiAsync`, `DownloadMacEngineAsync` | One-time set-up: the database (through the server's `--setup-database`), then the AI engine (macOS download) and models, asking before each download. | `Main` | `RunCapturedAsync`, `RunVisibleAsync`, `Ask` |
| `StatusAsync` | Prints whether the AI and the server run, the data mode and the AI model. | `Main` | `AnswersAsync`, `DetailsAsync` |
| `Stop`, `StopProcesses` | Ends this folder's launcher windows, server and AI only. | `Main` | `AppLayout.FindServer`, `FindLocalAi` |
| `StartLogged`, `AnswersAsync`, `WaitForAsync`, `ModelsAsync`, `DetailsAsync`, `PortInUse`, `OpenBrowser`, `Tail`, `RunCapturedAsync`, `RunVisibleAsync`, `Ask`, `PauseIfDoubleClicked`, `Title`, `Step`, `Ok`, `Warn`, `Info`, `Line` (private) | Start a process with its output in a log; HTTP checks; wait for a URL; read installed models; read `/health/details`; port check; console output. | The commands above | — |
| `LauncherOptions.Parse` ([LauncherOptions.cs](../Launcher/LauncherOptions.cs)) | `--setup`, `--stop`, `--status`, `--help`, `--port`, `--no-browser`, `--yes`, `--skip-ai`. `Usage` is the help text. | `Main`, tests | — |
| `AppLayout.FindServer`, `FindLocalAiRoot`, `FindLocalAi`, `WindowsEngine`, `MacEngine`, `ServerFileName` ([AppLayout.cs](../Launcher/AppLayout.cs)) | Where the server and the AI engine are, on Windows and macOS. | `StartAsync`, `SetupAsync`, `Stop`, tests | — |
| `AppLayout.LocalAiEnvironment`, `ServerEnvironment` | The environment variables for the AI (port 11535, its model folder, allowed origins) and the server (`127.0.0.1` only, `Hosting__LocalOnly`). | `StartAsync`, `RunVisibleAsync` | — |
| `ChildProcessJob` constructor, `Add`, `Dispose` ([ChildProcessJob.cs](../Launcher/ChildProcessJob.cs)) | Windows: a job object with kill-on-close, so every started process ends with the launcher, even after a crash. macOS: kills them on exit and on SIGHUP/SIGTERM. | `StartAsync` | Windows API `CreateJobObjectW`, `SetInformationJobObject`, `AssignProcessToJobObject`, `CloseHandle` |

The folder [Launcher/macos](../Launcher/macos) holds the double-click `.command` files and the packaging scripts for
macOS. [build-exe.ps1](../build-exe.ps1) at the repository root publishes the server and the launcher into `dist`.

### 4.11 SQL Scripts

[SQL Scripts/](../SQL%20Scripts) is the one definition of the database. The app runs scripts 01 to 04 through
`SqlScriptRunner`; SSMS or `sqlcmd` can run them too.

| Script | Job | Defines |
|---|---|---|
| `01_CreateDatabase.sql` | Creates `AIWealthSimulatorDB` if missing and turns on `READ_COMMITTED_SNAPSHOT` (readers don't wait for writers). | The database |
| `02_CreateTables.sql` | **Drops** and recreates everything (all data is lost). | 21 tables (`Roles`, `Users`, `Clients`, `ClientHolders`, `ClientPersonalDetails`, `ClientNriDetails`, `ClientNominees`, `ClientBankDetails`, `ClientDocuments`, `ClientOnboarding`, `OnboardingSectionStatus`, `ClientVerificationHistory`, `AdminAssistanceLog`, `AdminActivityLog`, `MutualFundSchemes`, `NAVHistory`, `PortfolioHoldings`, `SIPPlans`, `Transactions`, `Goals`, `AIAnalysisLogs`), the view `dbo.vw_LatestNav`, the sequence `dbo.UccSequence`, CHECK constraints and the filtered unique indexes `UX_ClientHolders_PrimaryPan` and `UX_ClientDocuments_Current` |
| `03_SeedDemoData.sql` | Inserts the synthetic demo data in one transaction: two admins, nine clients covering all eight statuses, 12 funds, 15 stocks, NAV history by the same formula as `NavGenerator`, holdings, SIPs, transactions and goals. | Data only |
| `04_StoredProcedures.sql` | `CREATE OR ALTER` only, so it is safe to rerun and the app reruns it when the procedures are old. | `dbo.usp_SearchClients` (filtered, sorted, paged admin search with an OUTPUT total; sort column from a fixed list), `dbo.usp_GetAdminDashboardCounts` (the dashboard cards), `dbo.usp_GetClientPortfolio` (holdings at the latest NAV with realised gain), `dbo.usp_Report_AumByAssetClass`, `dbo.usp_Report_OnboardingFunnel`, `dbo.usp_Report_ClientsByTypeAndStatus`, `dbo.usp_Report_TopSchemes` |
| `05_SampleQueries.sql` | Ten optional, read-only queries for exploring the data in SSMS (for example in the viva). | — |

Writes that must succeed or fail together (registration, orders, reviews, assisted edits) are done in C# with
`SqlTransaction`, not in procedures, so the whole rule is visible in one place.

### 4.12 `wwwroot/js/site.js` (and `theme.js`)

[site.js](../wwwroot/js/site.js) is loaded at the end of every page. Each behaviour is attached through a `data-*`
attribute, because the CSP forbids inline scripts. Every page works without it. [theme.js](../wwwroot/js/theme.js) is
the only script in `<head>`: it applies the saved theme and the hide-amounts choice before the page draws, and
exposes `window.AIW` (`setTheme`, `setAmountsHidden` …).

| Behaviour | Data attributes | Talks to |
|---|---|---|
| AI assistant (drawer or page) | `#copilot` with `data-ask-url` and `data-insights-url`; `data-copilot-insights`, `data-copilot-ask`, `data-copilot-form`. Escapes model text, applies minimal Markdown, shows each tool call and "Check these figures", keeps the last 12 turns. | `POST /AI/Ask`, `POST /AI/Insights` with the `RequestVerificationToken` header |
| "Ask AI" buttons anywhere | `data-ask-ai="question"`, `data-ask-ai-insights`; hidden where there is no `#copilot` | Opens the drawer |
| Hide amounts | `data-toggle-amounts`, `data-hide-amounts-choice`; wraps each ₹ figure in `span.amt` with the real value in `data-v` | `window.AIW` |
| Theme menu | `data-set-theme`, `data-cycle-theme`, `data-theme-choice`, `data-theme-icon` | `window.AIW.setTheme` |
| Ctrl+K search | `#searchModal` with `data-search-url` | `GET /Search?q=` |
| Confirm dialog | `data-confirm="question"`, `data-confirm-text`, `data-confirm-ok` | — |
| Busy spinner on submit | adds `is-busy` to the submit button unless `data-no-busy` | — |
| Print, go back | `data-print`, `data-history-back` | — |
| Filters that apply at once | `form[data-auto-submit]` (search boxes after 450 ms) | The page's own GET |
| Goal presets | `data-goal-preset` | — |
| Assisted-edit highlighting | `data-assist-fields`, `data-assist-changes`: shows "Was: …" under a changed field and lists the changes in the reason box | — |
| Compare tray | `data-compare-form`, `data-compare-tray`, `data-compare-count`, `data-compare-go` (two to three items) | `GET /Investment/Compare` |
| Style-guide samples | `data-demo`, `data-demo-seg` | — |
| Toasts and tooltips | `.toast[data-autohide]` (closes after 6 s), `data-bs-toggle="tooltip"` | Bootstrap |
| Charts | `canvas[data-chart='{json}']`, range buttons `data-chart-ranges` / `data-range`; colours from the CSS tokens, redrawn on theme change; optional `links` make slices clickable | Chart.js (`wwwroot/lib/chartjs`) |
| Live SIP calculator | `form[data-live-calc]`, `data-sync` (slider ↔ box), `data-calc`, `data-calc-errors`, `data-calc-width`, `data-calc-target`, `data-calc-rows` | `GET /Investment/CalculatorData` |
| Admin "Summarise with AI" | `data-ai-summary="/AI/ClientSummary/{id}"` | `POST /AI/ClientSummary/{id}` |

### 4.13 Result records and private helpers

The tables above describe what each class *does*. This section lists the small types those methods return and the
private helpers inside them, so that every name in the code appears somewhere on this page. A *record* is a short
C# class that only carries values.

**Records and enums that services return**

| Name | File | What it carries | Made by / used by |
|---|---|---|---|
| `AuthResult` | [AuthenticationService.cs](../Services/AuthenticationService.cs) | Whether sign-in or registration worked, the error for the user, the `User` and the client id. | `AuthenticationService.SignInAsync`, `RegisterAsync` → `AccountController` |
| `DatabaseSetupOutcome`, `DatabaseSetupResult` | [DatabaseSetup.cs](../Data/DatabaseSetup.cs) | What setting up the database did (`Created`, `AlreadyThere`, `NoServer`, `Outdated`, `Rebuilt`) and a message to print. | `DatabaseSetup.EnsureAsync` → `Program.cs` `--setup-database` |
| `LocalAiLayout` | [AppLayout.cs](../Launcher/AppLayout.cs) | Where the local AI's engine, models, logs and root folder are. | `AppLayout.FindLocalAi`, used by `AppLayout.LocalAiEnvironment` and the launcher |
| `PerspectiveItem` | [FundPerspective.cs](../Services/FundPerspective.cs) | One "how this fund compares" note: title, icon, text. | `FundPerspective.Build` → `PortfolioService` (fund page) |
| `GoalCard` | [GoalCards.cs](../Services/GoalCards.cs) | A goal's kind, icon, inflated target, money earmarked, progress, years left, chance of success and required SIP. | `GoalCards.Build` → `InvestmentController` (goals page) |
| `KnowledgeArticle` | [KnowledgeBase.cs](../Services/KnowledgeBase.cs) | A built-in explainer article: id, title, keywords, body. | `KnowledgeBase.Search` → the knowledge tool in `AIService` (the rules assistant reads that tool's result) |
| `ChatMessage`, `ModelToolCall` | [LocalChatModel.cs](../Services/LocalChatModel.cs) | One message in the AI conversation (role, text, tool calls, tool name) and one tool call the model asked for (name, JSON arguments). | `AIService` builds them; `OllamaChatModel.ChatAsync` sends and parses them |
| `ValuePoint`, `PortfolioPerformance` | [PortfolioAnalytics.cs](../Services/PortfolioAnalytics.cs) | One day of portfolio value and money invested; the performance figures built from that series. | `PortfolioAnalytics.ValueSeries` → `PortfolioService` (portfolio chart) |
| `HealthCheck`, `HealthReport` | [PortfolioHealth.cs](../Services/PortfolioHealth.cs) | One health check (status, what was found, why it matters) and the overall score. | `PortfolioHealth.Evaluate` → `PortfolioService` |
| `ScenarioYear` | [ScenarioCalculator.cs](../Services/ScenarioCalculator.cs) | One year of the SIP calculator: SIP, invested so far, value, gain. | `ScenarioCalculator.Calculate` → `InvestmentController` calculator, `AIService` |
| `FundPick`, `RebalanceMove`, `SipSuggestion`, `StockPick` | [SuggestionEngine.cs](../Services/SuggestionEngine.cs) | The four kinds of rule-based suggestion: a fund for an asset class, a rebalancing move, a SIP change for a goal, a stock idea; each with its reason. | `SuggestionEngine` → `get_suggestions` tool, `PortfolioHealth` |

**Private helpers inside classes**

| Helper | File | What it does |
|---|---|---|
| `ScalarAsync`, `ClientsAsync` | [DatabaseSetup.cs](../Data/DatabaseSetup.cs) | Run one parameterised scalar query; count the clients in an existing database for the setup message ("tables not readable" if it can't). |
| `NextId` | [DemoDataStore.cs](../Data/DemoDataStore.cs) | The next id for a row in the in-memory store. |
| `GoLine` | [SqlScriptRunner.cs](../Data/SqlScriptRunner.cs) | The regular expression that splits a SQL script into batches at `GO` lines. |
| `BasicLimitInformation`, `IoCounters`, `ExtendedLimitInformation` | [ChildProcessJob.cs](../Launcher/ChildProcessJob.cs) | Windows API structures passed to `SetInformationJobObject`, so the job object kills its processes when the launcher ends. |
| `ServerMissing`, `ServerDetails`, `LauncherException`, `GetConsoleProcessList` | [Launcher/Program.cs](../Launcher/Program.cs) | The message when the server program can't be found; what `/health/details` reports (data mode, AI available, model); the launcher's own error; and the Windows call `PauseIfDoubleClicked` uses to keep a double-clicked window open. |
| `Kinds`, `Presets` | [GoalCards.cs](../Services/GoalCards.cs) | The goal kinds with their icons and keywords, and the example goals offered on the form. |
| `Multiplier`, `FigurePattern`, `Figure` | [GroundingCheck.cs](../Services/GroundingCheck.cs) | Turn "lakh", "crore", "k" into a number; find the rupee amounts and percentages in an AI answer to check them against the tool results; `Figure` holds one found figure with its value and rounding tolerance. |
| `StartOfIndiaDayUtc` | [AdminViewModels.cs](../ViewModels/AdminViewModels.cs) | Turns the client search's "from"/"to" dates into midnight India time in UTC, so the filter matches the day an admin means. |
| `ParseObject`, `TextToolCall` | [LocalChatModel.cs](../Services/LocalChatModel.cs) | Parse a tool's JSON arguments; recognise a tool call that a small model wrote as plain text instead of a real tool call (`TryParseTextToolCall`). |
| `Normal`, `Clean`, `NormalisePan`, `D` | [OnboardingService.cs](../Services/OnboardingService.cs) | Trim a value or make it null when blank; upper-case a PAN; format a date for the audit's old/new values. |
| `Reports` | [ReportService.cs](../Services/ReportService.cs) | The list of downloadable reports (key and title). |
| `SipWhatIf` (returns a `SipQuestion`: monthly amount, lump sum, years, return), `Amount`, `Scenario`, `TransactionType`, `Has`, `Knowledge`, `Names`, `Portfolio`, `Allocation`, `Json`, `D`, `N`, `DefinitionQuestion`, `GoalWords`, `YearsPattern`, `PercentPattern`, `AmountPattern` | [RulesAssistant.cs](../Services/RulesAssistant.cs) | The mock-mode assistant's pieces: read a "what if I invest ₹X for Y years" question and its numbers, pick a scenario or transaction type from the words, write answers from the knowledge, portfolio and allocation tool results, read numbers from JSON, and the regular expressions that recognise definitions, goals, years, percentages and amounts. |
| `PageEntry` | [SearchService.cs](../Services/SearchService.cs) | One page in the Ctrl+K search list (title, URL, icon, keywords). |
| `Mix` | [SimulationService.cs](../Services/SimulationService.cs) | In `GoalPlanner`: builds the target asset mix (equity, hybrid, debt, gold, liquid) for each risk profile, e.g. Conservative 20/10/55/5/10. |
| `Clean` | [VerificationService.cs](../Services/VerificationService.cs) | Trim an admin's note or make it null when blank. |

---

## 5. Cross-cutting pieces

These are used by every layer.

### 5.1 Configuration

| Setting | Where | Used by | Effect |
|---|---|---|---|
| `ConnectionStrings:WealthDb` | [appsettings.json](../appsettings.json) | `SqlDb`, `SqlProbe`, `DatabaseSetup` | The SQL Server database (default `.\SQLEXPRESS`, `AIWealthSimulatorDB`, Windows sign-in) |
| `Data:Mode` | appsettings.json | `DataModes.Resolve` | `Auto` (default), `Sql` or `Demo` |
| `Security:LoginAttemptsPerMinute` | appsettings.json | The `login` rate-limit policy in `Program.cs` | Sign-in and registration attempts per minute per IP (default 10) |
| `LocalAi:*` | appsettings.json | `LocalAiOptions` → `AIService`, `OllamaChatModel`, `/health/details` | `Enabled`, `BaseUrl` (`http://127.0.0.1:11535`), `Model` (`aiwealth-advisor:7b`), `MaxToolRounds` (5), `TimeoutSeconds`, `Temperature`, `ContextTokens`, `KeepAlive` |
| `Hosting:LocalOnly` | Set only by the launcher (`AppLayout.ServerEnvironment`, as `Hosting__LocalOnly=true`) | `Program.cs` | Turns off HTTPS redirection and HSTS and lets the cookie travel over plain http, because the site listens on `127.0.0.1` only |
| `ASPNETCORE_URLS`, environment | [Properties/launchSettings.json](../Properties/launchSettings.json) (development, port 5153) or the launcher (port 5080) | ASP.NET Core | Where the server listens; `Development` shows detailed errors |

### 5.2 Security

- **Sign-in.** A cookie (`aiw.auth`, HTTP-only, SameSite=Lax, 8 hours sliding) issued by `AccountController` from the
  claims that `AuthenticationService.CreatePrincipal` builds. Passwords are hashed with ASP.NET Core's
  `PasswordHasher<User>` (salted PBKDF2). There is no ASP.NET Identity. Lockout after 5 wrong passwords for 15 minutes;
  one error message for every failure so emails can't be discovered.
- **Roles.** Two roles, `Roles.Admin` and `Roles.Client`. `[Authorize(Roles = ...)]` on `AdminController`,
  `AssistController` (admin) and `ClientController`, `OnboardingController`, `InvestmentController` (client);
  per action on `ReportsController` and `AIController`. `OnValidatePrincipal` re-checks the user on every request.
- **Client id.** Always read from the cookie with `ClaimsPrincipalExtensions.GetClientId`, never from the URL, so a
  client can only reach their own data. Only admin routes take a client id, and opening a client, a document or an
  export is logged.
- **Antiforgery.** A global `AutoValidateAntiforgeryTokenAttribute` checks every POST. Forms carry the hidden token;
  `site.js` sends it in the `RequestVerificationToken` header for `fetch` calls.
- **CSP and headers.** The middleware in `Program.cs` sets `Content-Security-Policy` (scripts from this site only, no
  inline script; `/demo/*` gets a relaxed policy), `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY` and
  `Referrer-Policy`. This is why charts use `data-chart` attributes and the theme switch is a file (`theme.js`).
- **Rate limits.** `login` per IP; `ai` 12 calls a minute per user. Over the limit gives `429`.
- **Uploads.** 3 MB request limit, 2 MB file limit, type decided from the file's bytes by `DocumentValidator.Check`.
- **SQL injection.** Every query uses typed parameters (`SqlHelpers.AddParam`); the search's sort column comes from a
  fixed list inside `usp_SearchClients`.
- **CSV injection.** `Csv.Field` prefixes cells that start with `=`, `+`, `-` or `@`.
- **The AI.** Its tools only read data. It can't place orders, change onboarding or approve anything, and it runs on
  this PC, so no data leaves it.

### 5.3 Dates: `TimeProvider` and `IndiaTime`

Every service that needs the date takes a `TimeProvider` in its constructor (registered as `TimeProvider.System` in
`Program.cs`) and never calls `DateTime.Now`. Times are stored in UTC (`clock.GetUtcNow().UtcDateTime`).
`IndiaTime.Today(clock)` ([DocumentValidator.cs](../Services/DocumentValidator.cs)) gives today's date in India
(UTC+5:30), so an 18th birthday or a SIP due date counts from midnight in India. `IndiaTime.Offset` converts stored UTC
times for display (`Ui.When`, `Ui.IndiaDay`) and filters (`ClientSearchViewModel.ToCriteria`, `ActivityPageViewModel.ToFilter`).
The tests replace the clock with `FixedClock`, pinned to 25 September 2026, so every run gives the same answers.

### 5.4 Money: `Inr`

Money is `decimal` everywhere except inside `SimulationService` (which uses `double` for speed and converts back with
`Money`). `Inr.Format` writes whole rupees with Indian grouping (`₹2,50,00,000`); `Inr.Compact` writes headlines
(`₹4.50 L`, `₹2.50 Cr`). The request culture is fixed to `en-IN`. The AI tools give every money field a `_text` twin
made with `Inr.Compact`, because small models quote that more reliably than raw numbers.

### 5.5 Errors: `ServiceResult` and the domain exceptions

- Services return `ServiceResult` (`Succeeded`, `Error`). The error is written for the end user. Controllers show it
  in `TempData["Error"]` or as a form error, and successes in `TempData["Success"]` (shown as a toast).
- Repositories throw `BusinessRuleException` (a rule was broken, for example redeeming more than is held),
  `DuplicateValueException` (email or PAN already used) or `ConcurrencyException` (someone else changed the record
  first, from `WHERE Status = @From` or a SIP instalment already paid). All three carry user-readable messages, and
  services catch them and turn them into `ServiceResult.Fail`.
- The AI uses `LocalModelUnavailableException` to fall back to mock mode, and tool errors become tool results.
- Outside Development an unexpected exception shows `/Home/Error`; a 404 or 403 shows `/Home/Status/{code}`.

### 5.6 Audit log

Four tables record who did what. All are written inside the same transaction as the change they describe, except the
admin activity log and the AI log, which are separate inserts.

| Table | Written by | What it records | Shown on |
|---|---|---|---|
| `dbo.ClientVerificationHistory` | `WorkflowSql.InsertHistoryAsync` (and `DemoDataStore.AddHistory`) | Status changes, section and document reviews, assisted edits, client confirmations and disputes | The client's dashboard and review page, the admin's history tab, the verification report |
| `dbo.AdminAssistanceLog` | `WorkflowSql.ApplyEditAsync` | One row per field an admin changed: old value, new value, reason, batch id, the client's answer | The admin's assistance tab, the client's "please confirm" list |
| `dbo.AdminActivityLog` | `IAdminRepository.AddActivityAsync` | Notes, record views, document views, CSV exports, password resets | The admin's activity tab and `/Admin/Activity` |
| `dbo.AIAnalysisLogs` | `AIService.LogAsync` → `IAiLogRepository.AddAsync` | Every AI request: feature, mode, model, question, answer, tools used, unverified figures, time taken | The admin's AI log tab |

### 5.7 The demo data store

When SQL Server isn't there (or `Data:Mode` is `Demo`), `DemoSeeder.CreateSeeded` fills one `DemoDataStore` with the
same people and data as `03_SeedDemoData.sql`, and it is registered behind all seven repository interfaces. The
services can't tell the difference. Changes last only until the server stops, so the layout shows a banner in demo
mode. The tests use the same store, and the `WorkflowContract` tests run the whole workflow against both stores so they
can't drift apart. The NAVs agree exactly because both use `NavGenerator`, and trades agree because both use
`TradeMath`.

---

## 6. Tests

The solution [AIWealthSimulator.slnx](../AIWealthSimulator.slnx) has two test projects in [Tests/](../Tests).
`dotnet test` runs about 300 test methods, 447 test runs when each data row of a theory and each run on both stores is
counted. Details are in [TESTING.md](TESTING.md).

| Project / area | Main files | What it covers |
|---|---|---|
| Rules and maths | `RulesTests.cs` (status machine, requirements matrix, NAV generator and more), `SimulationServiceTests.cs`, `GoalPlannerTests.cs`, `RiskProfilerTests.cs`, `PortfolioAllocationTests.cs`, `PortfolioAnalyticsTests.cs`, `PortfolioHealthTests.cs`, `FundPerspectiveTests.cs`, `GoalCardTests.cs`, `ScenarioTargetTests.cs`, `SuggestionEngineTests.cs`, `InrTests.cs`, `UiTests.cs` | The static rule classes on their own: allowed status moves, what each client type needs, ages, file checks, the NAV formula matching SQL Server, Monte Carlo and the calculator against closed-form answers, XIRR, health checks, suggestions, money formatting |
| Workflow contract | `WorkflowContractTests.cs` (abstract class `WorkflowContract`, run as `InMemoryWorkflowTests` and `SqlWorkflowTests`), with `TestWorld.cs` and `SqlTestDatabase.cs` | The whole brief through the real services (registration, onboarding for all four client types, assisted edits, reviews, verification, investing, SIPs, goals, search, reports, AI log, activity feed), run twice: on `DemoDataStore` and on a throwaway SQL Server database built from the real scripts |
| SQL seed and set-up | `SqlSeedTests.cs`, `DatabaseSetupTests.cs` | The SQL seed equals the demo world (same clients, statuses and every NAV); `--setup-database` creates, keeps or refreshes a database correctly |
| Web app | `WebAppTests.cs` | The real app hosted in memory (`WebApplicationFactory<Program>`) on demo data: security headers, redirects, roles, antiforgery, one client unable to reach another's data, every page opening, search, the calculator JSON, error pages |
| AI | `AdvisorTests.cs`, `LocalAiTests.cs` | The tools return the simulator's numbers; bad tool input becomes an error result; the Ollama request format; the tool loop and round limit; the grounding check; mock mode; the admin summary. A scripted model (`ScriptedChatModel`) stands in for the real one |
| Launcher | `LauncherTests.cs` | Argument parsing and finding the server and AI folders |
| AI evaluation (not part of `dotnet test`) | `Tests/AIWealthSimulator.Eval` (`EvalRunner.cs`, `DemoFixture.cs`, `DatasetGenerator.cs`, `cases.json`) | Scores the real local model on 84 questions about the demo household; `--check` resolves the expected figures without a model; `--dataset` writes fine-tuning data |

SQL tests use their own throwaway databases on `.\SQLEXPRESS` and are skipped (not failed) when SQL Server isn't there.
Browser checks with Playwright (`tools/check_ui.py`, `tools/check_contrast.py`) test `site.js` and colour contrast
against a running app; they are separate from `dotnet test`.

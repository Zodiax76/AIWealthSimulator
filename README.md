# AI Wealth Simulator

An educational mutual-fund platform for Indian investors: client onboarding, back-office verification and a fund
simulator, with an AI assistant that explains but never decides. Built with ASP.NET Core MVC (.NET 10), plain ADO.NET and
SQL Server.

A client registers, completes a 7-step onboarding that adapts to their client type (Individual, Joint, NRE/NRO or Minor)
and submits it. An admin searches for the client, reviews each section, fixes problems on the client's behalf where
needed (every change is audited and the client can confirm or dispute it), verifies the client and, only when the
server's readiness check passes, marks them investment-ready. The client can then buy, redeem and run SIPs in 12 synthetic
schemes, buy and sell whole shares of 15 synthetic companies, see realised and unrealised profit and loss, get
rule-based suggestions, export reports, and ask **AIWealth Advisor**, a private AI model that runs on this PC. Every
figure the AI quotes comes from the server's own calculations.

> Educational simulator. It places no real orders, takes no payments, performs no real KYC and is not investment advice.
> Every person, PAN, UCC, bank account and NAV in it is synthetic.

## What it does

| Area | Highlights |
|---|---|
| **Portal and login** | Landing page with separate **Client Login** and **Admin Login**, and split-screen sign-in and registration pages. Hashed passwords, role checks on every controller, lockout after 5 failed attempts, a login rate limit. Profile and settings with change password; a forgotten password is reset by operations, because the simulator sends no email. |
| **Look and feel** | A design system with light and dark mode, a grouped sidebar per role, a top bar with **Ctrl+K search**, a "Simulation" badge, an eye that hides every rupee amount, and an **Ask AI** drawer on every client page. Friendly 404 and error pages. |
| **Onboarding** | Registration, KYC, personal details, nominees, bank, documents, review and submit. The forms, checks and required documents depend on the client type. Progress is shown on every step. |
| **Status system** | NotStarted → InProgress → SubmittedForVerification → VerificationInProgress ⇄ ChangesRequested → Verified → InvestmentReady, or Rejected. Any other move is refused, and every move is recorded. |
| **Admin portal** | Dashboard cards and charts (funnel, verification status, registrations by month), portfolio statistics and a recent-activity feed. Server-side search by UCC, PAN, name, email or mobile, with filters, sorting and paging. Each row in the client list offers the next decision (Request corrections, Verify, Mark ready), which opens the record. Client record with a readiness pill, a section jump bar, a review status per section, remarks and full history. An **activity log** across all clients, filtered by client, kind and date. |
| **Admin-assisted onboarding** | An admin can complete or correct any section for a client, with a required reason. Old and new values are logged per field, a changed field shows "Was: …" as it is edited, and the admin can ask the client to confirm. |
| **Verification and readiness** | Separate **Verify Client** and **Mark Investment Ready** actions. A 10-point readiness check runs on the server and lists exactly what's missing. There is no override. |
| **Investment simulator** | Unlocked only for investment-ready clients. Synthetic NAV history, buy and redeem in one database transaction, holdings, average-cost P&L, SIP plans, charts. A dashboard with value, invested, total returns, **XIRR** and a value-over-time chart; explore funds with search, filters and cards; **compare** two or three funds or stocks; goal cards; a live SIP calculator with a target mode; transactions 25 to a page. |
| **AI insights** | A portfolio health score from five fixed checks (diversification, concentration, risk fit, cost, goals), each with what was found, why it matters and the data behind it; contributors and detractors; and an "AI perspective" on each fund against its peers. All worked out by rules on the server; the AI only explains. |
| **Stocks** | 15 fictional listed companies (every name ends in "(Demo)"), each with a Very High riskometer. They share the funds' synthetic price formula, holdings, ledger, P&L and stress tests, but are traded in whole shares at today's price. You can't sell more shares than you hold, and SIPs are for funds only. |
| **AI suggestions** | A fund for each asset class of the risk profile's model mix, rebalancing buys and sells in rupees, the SIP each goal needs for an 80% chance, and (Growth and Aggressive profiles only) up to three stocks with share counts. Fixed, explainable rules work these out; the AI only explains them. Labelled educational, not investment advice. |
| **Reports** | Client report (profile, onboarding, history, holdings, transactions with date and type filters, SIPs), admin reports (AUM, funnel, clients by type and status, top schemes). CSV export and print to PDF. |
| **AI** | Client assistant with 12 read-only tools (one of them returns the suggestions), a deterministic SIP scenario calculator, admin summaries of a client's onboarding and, once they invest, their portfolio, a grounding check that flags any figure no tool produced, a rules-based mock mode that still answers common questions from the same tools, and a log of every AI call. |

## Run it

### Option A: double-click, on Windows or macOS (nothing to install)

The ready-built programs are in the repository. .NET is built into them, and SQL Server is optional.

**Windows** (in `dist\`):
1. Double-click **`Setup AIWealthSimulator.cmd`** once. It creates the SQL Server database if SQL Server is installed
   and the database isn't there yet (an existing one is never changed). It then offers to download the local AI's
   models, about 6.9 GB; say no to use mock mode instead. It's safe to run again.
2. Double-click **`AIWealthSimulator.exe`**. It starts the local AI if it's set up, starts the site on
   `http://127.0.0.1:5080` (this PC only) and opens the browser. Close its window to stop everything.
3. To stop it from anywhere else, double-click **`Stop AIWealthSimulator.cmd`**. It closes the launcher window and
   stops the site and the local AI started from `dist\`. Any other Ollama on the PC is left alone.

**macOS** (in `dist-macos\`; Apple silicon: `…-macos-arm64.tar.gz`, Intel: `…-macos-x64.tar.gz`):
1. Double-click the `.tar.gz` to unpack it.
2. Right-click **`Setup AIWealthSimulator.command`** and choose Open. That's needed the first time only, because the
   files aren't from the App Store. Set-up downloads the Ollama engine for macOS and the models, after asking.
3. Double-click **`Start AIWealthSimulator.command`**. Keep its Terminal window open while you use the app.
4. To stop it, close that window, or double-click **`Stop AIWealthSimulator.command`**.

SQL Server doesn't run on macOS, so a Mac always uses the built-in demo data. The full steps are in
`README-macOS.txt` inside the package ([Launcher/macos/README-macOS.txt](Launcher/macos/README-macOS.txt)).

Without SQL Server, the app uses built-in demo data: the same people and portfolios as the SQL seed, kept in memory
until the server stops. A banner on every page says when it's using demo data.
See [ADR-007](docs/decisions/ADR-007-one-exe-launcher-and-demo-data.md) and [ADR-010](docs/decisions/ADR-010-setup-command-and-macos-packages.md).

| Command (`AIWealthSimulator.exe` on Windows, `./AIWealthSimulator` on macOS) | What it does |
|---|---|
| `AIWealthSimulator` | Start and open the browser |
| `AIWealthSimulator --setup` | One-time set-up: database (if SQL Server is there) and the local AI. `--yes` skips the questions; `--skip-ai` sets up the database only |
| `AIWealthSimulator --status` | Show what is running |
| `AIWealthSimulator --stop` | Stop this folder's launcher window, server and local AI (no other Ollama is touched). The `Stop AIWealthSimulator` file runs this |
| `--port 5081` · `--no-browser` | Use another port · don't open the browser |

To rebuild all of these from source, run `.\build-exe.ps1` (Windows and both macOS packages; `-SkipMacOS` for Windows only).

### Option B: developer setup with SQL Server

1. Install the **.NET 10 SDK**, **SQL Server Express** and **SSMS** (or use Visual Studio 2026).
2. Create the database: in SSMS, connect to `.\SQLEXPRESS` with Windows authentication and run the scripts in
   `SQL Scripts\` in order, 01 to 05. Or restore `Database\AIWealthSimulatorDB.bak`. Step-by-step instructions, with what you should see after each script, are in [docs/college/SETUP-SSMS.md](docs/college/SETUP-SSMS.md).
   From a terminal instead:

   ```powershell
   sqlcmd -S .\SQLEXPRESS -E -C -I -i "SQL Scripts\01_CreateDatabase.sql"
   foreach ($f in "02_CreateTables", "03_SeedDemoData", "04_StoredProcedures") {
       sqlcmd -S .\SQLEXPRESS -E -C -I -d AIWealthSimulatorDB -i "SQL Scripts\$f.sql"
   }
   ```

   `-C` trusts the server's certificate. `-I` turns quoted identifiers on, which the filtered unique indexes need;
   without it the scripts fail. SSMS and the app turn it on for you.
   `02_CreateTables.sql` drops and recreates every table, so re-running it resets the data. If the newer Go-based
   `sqlcmd` can't find `.\SQLEXPRESS` (the SQL Browser service is off), use
   `-S "np:\\.\pipe\MSSQL$SQLEXPRESS\sql\query"` instead.
3. Run the site: `dotnet run` (or F5 in Visual Studio) and open the URL it prints.

The connection string in `appsettings.json` is `Server=.\SQLEXPRESS;Database=AIWealthSimulatorDB;Trusted_Connection=True`
(Windows authentication, no password). For another server, override it without editing files:

```powershell
dotnet user-secrets set "ConnectionStrings:WealthDb" "Server=MYPC\SQL2022;Database=AIWealthSimulatorDB;Trusted_Connection=True;TrustServerCertificate=True"
```

`Data:Mode` is `Auto` by default: SQL Server if it answers within 3 seconds, otherwise the built-in demo data. Set it
to `Sql` or `Demo` to force one.

### Optional: the local AI

```powershell
.\LocalAI\setup-ai.ps1    # once: downloads about 6.9 GB of models (chat and embedding) into LocalAI\models
.\LocalAI\start-ai.ps1    # each session (the exe does this for you)
```

AIWealth Advisor is a private Ollama instance on `127.0.0.1:11535`, separate from any other Ollama on the PC. Nothing
leaves the PC and no API key is needed. Without it, the assistant runs in **Rules mode** (mock mode): it recognises the common kinds of
question (portfolio value, transactions, onboarding, goals, returns, risk, a crash, "What should I invest in?", SIP
what-ifs and "What is ...?")
and answers them from the same read-only tools, so the figures are still the server's. The rest of the app is
unaffected. See [LocalAI/README.md](LocalAI/README.md).

## Demo logins

| Email | Password | Who | Status |
|---|---|---|---|
| `admin@aiwealth.local` | `Admin@123` | Operations Admin (Admin Login) | |
| `verifier@aiwealth.local` | `Admin@123` | KYC Verifier (Admin Login) | |
| `demo@aiwealth.local` | `Demo@1234` | Priya Sharma, Individual | InvestmentReady, with a portfolio, SIPs and goals |
| `rohan@aiwealth.local` | `Demo@1234` | Rohan and Meera Kapoor, Joint | InvestmentReady, with a portfolio |
| `lakshmi@aiwealth.local` | `Demo@1234` | Aarav Iyer (minor), guardian Lakshmi Iyer | Verified, not yet investment-ready |
| `vikram@aiwealth.local` | `Demo@1234` | Vikram and Kavita Mehta, Joint | VerificationInProgress |
| `rahul@aiwealth.local` | `Demo@1234` | Rahul Kulkarni, Individual | SubmittedForVerification |
| `arjun@aiwealth.local` | `Demo@1234` | Arjun Nair, NRE/NRO | ChangesRequested (passport copy rejected) |
| `anita@aiwealth.local` | `Demo@1234` | Anita Desai, Individual | InProgress, stopped at the bank step |
| `sneha@aiwealth.local` | `Demo@1234` | Sneha Patil | NotStarted |
| `farhan@aiwealth.local` | `Demo@1234` | Farhan Qureshi, Individual | Rejected |

These accounts exist only in the demo seed and the built-in demo data.

## Walkthrough video

[`docs/demo/aiwealth-demo.mp4`](docs/demo/aiwealth-demo.mp4) (6.7 minutes, recorded on version 1.3) walks through the
whole project in 14 short chapters: onboarding, the operations desk and assisted edits, the investor dashboard, AI
insights, exploring and comparing funds, stocks, the AI suggestions, the AI assistant, planning, the presenting extras
(hide amounts, quick search, dark mode) and the design system. Captions are burnt in with no box behind them, and are
also in `aiwealth-demo.srt` and `.vtt`.

The narration is **synthesised speech**: Microsoft's neural voice *en-IN-NeerjaExpressiveNeural* at 1.5 times its
normal speed. It is not a recording of a person. To re-record the video after a change, run
`..\AIWealthSimulator-env\venv\Scripts\python.exe tools\record_demo_video.py`, after `build-exe.ps1`. The script resets
the database to the seed, speaks every line, records each scene in Microsoft Edge, and joins them. The scenes and their
narration are in `tools/demo_script.py`.

[`docs/demo/local-ai-walkthrough.mp4`](docs/demo/local-ai-walkthrough.mp4) (4.6 minutes, 19 Oct 2026) is about the local
AI. It covers what it does, how the tutor was fine-tuned and what that changed. It asks the learning assistant the same
question and the same Tutor me turn with `LocalAi:TutorModel` empty (the 7B answered) and set to `aiwealth-tutor:3b-ft3`.
It also says why the copilot stays on the 7B. The voice is Windows' offline *Microsoft Zira Desktop*. The model's
thinking time is cut from the picture, and a note on screen gives the real time each reply took. To re-record it, start
`.\LocalAI\start-ai.ps1`, run `dotnet build`, then run
`..\AIWealthSimulator-env\venv\Scripts\python.exe tools\record_local_ai_video.py`. It runs the app on its built-in demo
data, once per setting. The scenes and their sources are in `tools/local_ai_script.py`.

## A 10-minute demo

1. **Client:** on the landing page choose **Client Login → Register**, create an account and fill in the 7 steps.
   Choose *Joint* at KYC to see the form change. Submit for verification.
2. **Admin:** sign in with **Admin Login** as `admin@aiwealth.local`. Search for the new client, open the record, request
   changes on one section with a remark.
3. **Assist:** open **Assist client** on that section, fix it with a reason, tick *Ask the client to confirm*. The
   client's dashboard now shows the change and asks them to confirm.
4. **Verify:** confirm as the client, then as the admin verify each section and click **Verify Client**. Try **Mark
   Investment Ready**: the readiness panel shows anything still missing. Once everything passes, mark them ready.
5. **Invest:** as the client, buy a scheme, start a SIP, open Holdings and the report, and export CSV. Open
   **Invest → Stocks** and buy a few shares, then **Invest → AI suggestions** to see the rule-based picks.
6. **AI:** click **Ask AI** in the top bar and ask "How much have I gained?" or "What if I invest ₹10,000 a month for
   15 years at 12%?". Each answer shows what was found, the tools behind it and which mode produced it.
7. **Look around:** as `demo@aiwealth.local`, open **AI insights** for the health score, **Compare** two funds, press
   **Ctrl+K** and type a fund name, click the eye to hide amounts, and switch to dark mode from the theme menu.

The same journey (steps 1 to 6) runs as an automated test (`WebAppTests`, the full-workflow test).

## Main pages

| Page | Who | What it shows |
|---|---|---|
| `/` | Anyone | The landing page, with Client login and Admin login |
| `/Home/Design` | Anyone | The style guide: every colour, type style and component |
| `/Client/Dashboard` | Client | Onboarding status, then the portfolio: value, returns, XIRR, chart, AI insight, recent transactions, upcoming SIPs |
| `/Investment/Insights` | Client | The portfolio health score and what moved your returns |
| `/Investment/Schemes` · `/Investment/Stocks` | Client | Explore funds or stocks, with search, filters and a compare tray |
| `/Investment/Compare?ids=1&ids=2` | Client | Two or three funds or stocks side by side |
| `/Investment/Calculator` | Client | The live SIP calculator, with a target mode |
| `/Account/Profile` | Signed in | Profile and settings, change password |
| `/Admin` · `/Admin/Clients` · `/Admin/Activity` | Admin | Operations dashboard, client search, the activity log |

Every route, with its role and what it returns, is in [docs/ROUTES-AND-API.md](docs/ROUTES-AND-API.md).

## Design system

Version 1.3 gives the app one design system: colour, type, spacing and motion tokens as CSS variables in
`wwwroot/css/site.css`, with a dark value for each, so light and dark mode and every component change together. A
sapphire brand colour leaves green and red for gains and losses. Inter and Bootstrap Icons are stored in `wwwroot/lib`,
so nothing comes from a CDN. Open **`/Home/Design`** (linked from the footer) to see every token and component in one
place. The reasons, and the alternatives that were turned down, are in
[ADR-011](docs/decisions/ADR-011-design-system-and-sidebar-layout.md); the full description is in
[docs/DESIGN.md §15](docs/DESIGN.md#15-design-system-13).

## Commands

| Command | What it does |
|---|---|
| `dotnet build AIWealthSimulator.slnx` | Builds the app, launcher and tests. Warnings fail the build. |
| `dotnet test AIWealthSimulator.slnx` | Runs 447 tests. SQL tests use a throwaway database on `.\SQLEXPRESS` and are skipped if SQL Server isn't there. |
| `dotnet run` | Starts the site. |
| `.\build-exe.ps1` | Runs the tests, then builds `dist\AIWealthSimulator.exe` and `dist\server\`. `-SkipTests` skips the tests. |
| `.\LocalAI\start-ai.ps1` / `stop-ai.ps1` | Starts or stops AIWealth Advisor. |
| `.\LocalAI\run-eval.ps1` | Scores the local models on 84 questions. Reports go to `docs\ai-eval\`. |
| `GET /health` · `GET /health/details` | Liveness check · data mode and local AI status. |

## Project structure

```
AIWealthSimulator/
├── Controllers/     Home, Account, Onboarding, Assist, Client, Investment, Reports, Admin, AI, Search
├── Models/          Table-shaped classes, status and role constants, NAV generator, trade maths
├── ViewModels/      Form inputs with validation, page models, presentation helpers
├── ViewComponents/  AiDrawer: the Ask AI drawer on every page of an investment-ready client
├── Data/            ADO.NET: Db helpers, 7 repositories, the in-memory DemoDataStore, the SQL script runner
├── Services/        Business rules: onboarding and status machine, requirements matrix, readiness,
│                    verification, admin, authentication, portfolio, portfolio analytics and health,
│                    reports, scenario calculator, search, AI
├── Views/           Razor pages; Shared/ has the layout, sidebar, onboarding stepper, empty state, charts and AI panel
├── wwwroot/         site.css (the design tokens), theme.js, site.js, Bootstrap 5, Bootstrap Icons, Inter,
│                    Chart.js 4.5 (all local, no CDN)
├── SQL Scripts/     01 database, 02 tables, 03 demo data, 04 stored procedures, 05 sample queries
├── Database/        AIWealthSimulatorDB.bak, a backup of the seeded database
├── LocalAI/         AIWealth Advisor: scripts, Modelfiles, fine-tuning kit
├── Launcher/        AIWealthSimulator.exe: starts the AI and the server, cleans up on close
├── Tests/           xUnit tests, and AIWealthSimulator.Eval (the AI evaluation and dataset generator)
└── docs/            Design, architecture, database, testing, college hand-in documents, ADRs
```

## Documentation

| Document | What's in it |
|---|---|
| [Requirements](docs/requirements/REQUIREMENTS.md) | Every requirement of the brief, with its status and evidence |
| [Design](docs/DESIGN.md) | Folders, client-type matrix, status machine, admin workflows, readiness, reports, the design system |
| [Architecture](docs/ARCHITECTURE.md) | Layers, request flow, security, how the AI is grounded |
| [Database](docs/DATABASE.md) | ER diagram, tables, stored procedures, demo data, ADO.NET |
| [Routes and API](docs/ROUTES-AND-API.md) | Every page and the AI JSON endpoints |
| [Testing](docs/TESTING.md) · [Test cases](docs/college/TEST-CASES.md) | How it's tested, and the test-case table |
| [SSMS setup](docs/college/SETUP-SSMS.md) · [GitHub guide](docs/college/GITHUB-GUIDE.md) | Database and repository step by step |
| [Viva questions](docs/college/VIVA.md) · [Report outline](docs/college/REPORT-OUTLINE.md) | Preparation for the viva and the project report |
| [Simulation engine](docs/SIMULATION-ENGINE.md) | Goal projection, stress tests and risk maths |
| [Local AI](LocalAI/README.md) · [AI evaluation](docs/ai-eval/README.md) | Running and scoring AIWealth Advisor |
| [AI platform](docs/ai-platform/02-STAGE2-DESIGN.md) · [Demonstration guide](docs/ai-platform/03-DEMONSTRATION.md) | Retrieval with checked citations, the AI hook pipeline, fine-tuning, the AI Laboratory, and how to show each one |
| [Decisions](docs/decisions/) · [Changelog](CHANGELOG.md) | Why it's built this way, and what changed |
| [Chat history](docs/chat-history/chat-history.html) | The whole build conversation with Claude, as one page (rebuild it with `python docs/chat-history/build_chat_history.py`) |

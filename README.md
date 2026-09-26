# AIWealthSimulator

An AI-driven mutual-fund wealth simulator for Indian investors, built with ASP.NET Core MVC (.NET 10), Dapper and SQL Server.

A user opens a simulated account through a realistic six-step KYC onboarding, gets a SEBI-style risk profile, and invests
in a catalogue of fictional mutual funds. Each financial goal is projected with a 2,000-path Monte Carlo simulation, and the
user can try what-ifs and stress tests. An AI co-pilot, **AIWealth Advisor**, explains the results. It is a private
local model that runs entirely on this PC. It calls the simulator as tools, so every number in its answer comes from the
engine rather than the model's own arithmetic, and any figure it can't trace to a tool is flagged. An operations back office
reviews applications and reports on AUM and the onboarding funnel.

> Educational simulator. It places no real orders and is not investment advice. All funds, NAVs, people and PANs in the demo data are fictional.

## What it does

| Area | Highlights |
|---|---|
| **Onboarding** | Personal details (18+ check), KYC with PAN validation (individual PANs only, duplicates blocked), bank account (only the last 4 digits stored), nominee, five-question risk profile, review and submit. Steps can't be skipped, and nothing can be edited while under review. |
| **Readiness** | A weighted 0–100 score and a checklist. Investing unlocks only with verified KYC, a bank account, a risk profile and operations approval. |
| **Investing** | Buy, SIP or redeem at the current NAV. Minimum amounts are enforced. Funds riskier than the client's profile (SEBI riskometer) need an explicit acknowledgement. Redemptions can't exceed the value held. |
| **Goal planner** | Monte Carlo on the portfolio's return and risk, derived from correlated asset-class assumptions. Gives the probability of success, 10th/25th/50th/75th/90th percentile fan chart, the inflated target, and the SIP needed for an 80% chance. |
| **What-if lab** | Extra SIP, pessimistic returns, or the model portfolio for the risk profile. Scenarios live in the URL so they can be bookmarked. |
| **Stress tests** | 2008-style equity crash, +2% rate shock, rupee falling 12%, stagflation, applied per asset class to real holdings. |
| **AI co-pilot** | AIWealth Advisor, a private local model (Qwen 2.5 3B or 7B on a separate Ollama instance, port 11535), with seven simulator tools: portfolio, goal projection, SIP simulator, stress test, risk metrics, fund comparison and an approved knowledge base. Every tool call is shown in the chat, and any ₹ or % figure the tools didn't produce is flagged. When the AI isn't running, a deterministic rules engine answers. |
| **Adviser dashboard demo** | The Arthya wealth desk at `/demo/arthya.html`: tax-aware rebalancing, household goals and an AI co-pilot with an approval queue, using the same local AI. |
| **Back office** | Client search (name, email, mobile, PAN, client code) with filters, application review with approve or reject and remarks, AUM by asset class, onboarding funnel, top funds. |

## Fastest start: AIWealthSimulator.exe

Like NetSentry, the app has a double-click launcher. Build it once:

```powershell
.\build-exe.ps1
```

Then double-click **`dist\AIWealthSimulator.exe`**. It needs no .NET, SQL Server or setup. It:

1. starts AIWealth Advisor (the private local AI) if it's installed and not already running;
2. starts the server on `http://127.0.0.1:5080`, reachable from this PC only;
3. checks both, prints the data mode and AI status, and opens the browser.

```
  [1/3] Local AI (AIWealth Advisor)
      ✓ started at 127.0.0.1:11535
      ✓ model aiwealth-advisor:3b ready (7B also installed)
  [2/3] Web server
      ✓ started at http://127.0.0.1:5080
  [3/3] Checks
      ✓ data: built-in demo data (SQL Server not connected; changes last until the server stops)
      ✓ AI co-pilot: aiwealth-advisor:3b on this PC

  AIWealthSimulator is ready: http://127.0.0.1:5080
  Press Ctrl+C or close this window to stop AIWealthSimulator.
```

Closing the window stops everything the launcher started. Anything that was already running is reused and left running.

| Command | What it does |
|---|---|
| `AIWealthSimulator.exe` | Start and open the browser |
| `AIWealthSimulator.exe --status` | Show what is running |
| `AIWealthSimulator.exe --stop` | Stop the server and the local AI started from this folder (no other Ollama is touched) |
| `--port 5081` · `--no-browser` | Use another port · don't open the browser |

**Data:** without SQL Server, the app uses built-in demo data, the same people and portfolios as `03_SeedDemoData.sql`. A banner on every page says so, and changes last until the server stops. With SQL Server set up (below), the app uses it automatically. To force one or the other, set `Data:Mode` to `Sql` or `Demo`; the default is `Auto`. See [ADR-007](docs/decisions/ADR-007-one-exe-launcher-and-demo-data.md).

To move the app to another PC, copy `dist\` (and `LocalAI\` for the AI co-pilot) into one folder. The launcher looks for `LocalAI\` beside it or up to three folders above it.

## Quick start (developer setup with SQL Server)

### 1. Prerequisites

- .NET SDK 10
- SQL Server 2019+ (Developer, Express or LocalDB) and `sqlcmd`, SSMS or Azure Data Studio

### 2. Create the database

Run the four scripts in order. Scripts 02–04 can be re-run on a dev machine, but **02 drops every table**.

```powershell
sqlcmd -S "(localdb)\MSSQLLocalDB" -i "SQL Scripts\01_CreateDatabase.sql"
sqlcmd -S "(localdb)\MSSQLLocalDB" -d AIWealthSimulator -i "SQL Scripts\02_CreateTables.sql"
sqlcmd -S "(localdb)\MSSQLLocalDB" -d AIWealthSimulator -i "SQL Scripts\03_SeedDemoData.sql"
sqlcmd -S "(localdb)\MSSQLLocalDB" -d AIWealthSimulator -i "SQL Scripts\04_StoredProcedures.sql"
```

### 3. Point the app at it

`appsettings.Development.json` uses LocalDB. For another server, override the connection string without editing files:

```powershell
dotnet user-secrets set "ConnectionStrings:WealthDb" "Server=.;Database=AIWealthSimulator;Trusted_Connection=True;TrustServerCertificate=True"
```

### 4. (Optional) Start the local AI

```powershell
.\LocalAI\setup-ai.ps1    # once: downloads about 6.6 GB of models into LocalAI\models
.\LocalAI\start-ai.ps1    # each session
```

AIWealth Advisor is completely separate from any other Ollama on the PC. See [LocalAI/README.md](LocalAI/README.md).
Without it, the app works fully and the co-pilot shows **Rules mode**.

### 5. Run

```powershell
dotnet run
```

If the database can't be reached within 3 seconds, the app starts on the built-in demo data and says so in the console and on every page.

Open the URL printed in the console.

| Login | Password | What you'll see |
|---|---|---|
| `demo@aiwealth.local` | `Demo@1234` | Priya, fully onboarded, portfolio of about ₹5 L, two goals |
| `rahul@aiwealth.local` | `Demo@1234` | Application submitted, waiting for review |
| `anita@aiwealth.local` | `Demo@1234` | Onboarding stopped at the bank step |
| `admin@aiwealth.local` | `Admin@123` | Operations back office |

A short demo: sign in as admin, approve Rahul, sign in as Rahul and make a first purchase, then sign in as Priya and open
**Goal planner → Retire at 55**.

## Commands

| Command | What it does |
|---|---|
| `dotnet build AIWealthSimulator.slnx` | Builds the app and tests. Warnings fail the build. |
| `dotnet test AIWealthSimulator.slnx` | Runs 257 unit and integration tests. No database or AI needed. |
| `dotnet run` | Starts the site. |
| `.\build-exe.ps1` | Runs the tests, then builds `dist\AIWealthSimulator.exe` and `dist\server\`. `-SkipTests` skips the tests. |
| `.\LocalAI\start-ai.ps1` / `stop-ai.ps1` | Starts or stops AIWealth Advisor, the private local AI. |
| `.\LocalAI\run-eval.ps1` | Scores the local models on 80 questions. Reports go to `docs\ai-eval\`. |
| `GET /health` · `GET /health/details` | Liveness check · data mode and local AI status (used by the launcher). |

## Project structure

```
AIWealthSimulator/
├── Controllers/        Home, Account, Client, Onboarding, Admin, Reports, Investment, AI (JSON)
├── Models/             Table-shaped classes (User, Client, ClientKYC, ...), Goal, report rows, status constants
├── ViewModels/         Form inputs with validation, page models, Ui presentation helpers
├── Data/               DbConnectionFactory + five Dapper repositories behind interfaces; DemoDataStore
│                       (built-in demo data when SQL Server isn't there) and the data-mode switch
├── Services/           Business logic: auth, onboarding, readiness, risk profiling, portfolio,
│                       simulation engine, AI co-pilot (local model client, tools, grounding check,
│                       knowledge base), rupee formatting
├── Views/              Razor views; Shared/ has the SVG fan chart, allocation bar and co-pilot panel
├── wwwroot/            site.css design system, site.js co-pilot client, Bootstrap 5, demo/arthya.html
├── SQL Scripts/        01 database, 02 tables, 03 demo data, 04 stored procedures
├── LocalAI/            AIWealth Advisor: scripts, Modelfiles, fine-tuning kit (engine and models not in git)
├── Launcher/           AIWealthSimulator.exe: starts the AI and the server, cleans up on close
├── build-exe.ps1       Builds the launcher and the published server into dist\ (not in git)
├── Tests/              xUnit tests, plus AIWealthSimulator.Eval (80-question AI evaluation and dataset generator)
└── docs/               Architecture, simulation maths, database, routes, testing, AI evaluation, ADRs
```

## Documentation

- [Architecture](docs/ARCHITECTURE.md): layers, request flow, security, how the AI is grounded
- [Simulation engine](docs/SIMULATION-ENGINE.md): the maths behind projections, required SIP, stress tests, readiness and suitability
- [Database](docs/DATABASE.md): schema, constraints, stored procedures, demo data
- [Routes and API](docs/ROUTES-AND-API.md): every page and the co-pilot JSON contract
- [Testing](docs/TESTING.md): what is tested and how
- [Local AI](LocalAI/README.md): running, separating, grounding and fine-tuning AIWealth Advisor
- [AI evaluation](docs/ai-eval/README.md): how the local models are scored, and the results
- [Decisions](docs/decisions/): the ADRs behind the main design choices
- [Changelog](CHANGELOG.md)

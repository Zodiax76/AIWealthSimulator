# Architecture

## Layers

```mermaid
flowchart LR
    Browser -->|HTML forms, GET| Controllers
    Browser -->|fetch JSON + antiforgery header| AIController
    Controllers --> Services
    AIController --> AIService
    AIService -->|tool calls| AdvisorToolbox --> SimulationService
    AIService -->|/api/chat on 127.0.0.1:11535| Local[(AIWealth Advisor<br/>private local model)]
    Services --> Repositories --> SqlServer[(SQL Server)]
    Services --> SimulationService
```

| Layer | Responsibility | Rule |
|---|---|---|
| **Controllers** | HTTP: bind, validate `ModelState`, choose a view or redirect, set `TempData` messages | No business rules. Read the client id from the auth cookie, never from the request. |
| **ViewModels** | Form inputs with DataAnnotations, page models, `Ui` presentation mappings | Formats that can be checked on the form (PAN, IFSC, PIN code, mobile) are validated here. |
| **Services** | Business rules and orchestration. Return `ServiceResult` with messages written for users. | No SQL and no `HttpContext`. Services depend on repository interfaces and `TimeProvider`. |
| **Simulation engine** | `SimulationService`, `GoalPlanner`, `RiskProfiler`, `ReadinessService`, `PortfolioService.ComputeAllocation` | Pure and deterministic, with no I/O. Same input gives the same output. |
| **Data** | Dapper repositories and stored procedures | Converts SQL errors into `BusinessRuleException` / `DuplicateValueException`, so nothing above the data layer sees `SqlException`. |

The admin search and reports controllers read repositories directly because they are read-only and have no rules. Everything that changes state goes through a service.

## Request flow: a purchase

1. `POST /Investment/Transact` is checked by the global `AutoValidateAntiforgeryToken` filter.
2. `InvestmentController` validates `InvestmentViewModel` (amount range, transaction type).
3. `PortfolioService.TransactAsync` checks, in order:
   1. Readiness: onboarding approved, KYC verified, bank linked, risk profile present.
   2. The fund exists and is active.
   3. For a redemption: the amount is no more than the value held.
   4. For a purchase or SIP: the fund minimum is met, and the risk is suitable or acknowledged.
4. `usp_RecordTransaction` converts the amount to units at the current NAV, updates holdings with an average-cost reduction on redemption, and writes the ledger in one transaction.
5. The controller redirects to the dashboard with a success message.

## Dependency lifetimes

| Lifetime | Registrations | Why |
|---|---|---|
| Singleton | `TimeProvider`, `DbConnectionFactory`, `PasswordHasher<User>`, `ReadinessService`, `SimulationService`, `DataModeInfo` | Stateless |
| Singleton (demo mode) | `DemoDataStore` behind all five repository interfaces | One shared in-memory store. It locks every operation and returns copies, so callers can't change it by accident |
| Scoped | Repositories (SQL mode), `AuthenticationService`, `OnboardingService`, `PortfolioService`, `AIService` | One per request |
| Typed HTTP client | `IChatModel` → `OllamaChatModel` via `AddHttpClient` | The HTTP client factory pools connections to AIWealth Advisor |

`TimeProvider` is injected everywhere a date matters (age checks, current year, goal horizons), so tests pin the clock to 25 Sep 2026.

## Data mode and the launcher

At startup `DataModes.Resolve` picks the data source from `Data:Mode`:

- `Sql` uses SQL Server.
- `Demo` uses the built-in demo data.
- `Auto` (the default) uses SQL Server if `SqlProbe` can connect within 3 seconds, and demo data otherwise.

Services can't tell the two apart, because both implement the same repository interfaces. The layout shows a banner in demo mode. See [ADR-007](decisions/ADR-007-one-exe-launcher-and-demo-data.md).

```mermaid
flowchart LR
    Exe[AIWealthSimulator.exe<br/>launcher] -->|starts if not running| AI[LocalAI\runtime\ollama.exe<br/>127.0.0.1:11535]
    Exe -->|starts, Hosting:LocalOnly=true| Server[server\AIWealthSimulator.exe<br/>127.0.0.1:5080]
    Exe -->|waits for /health, reads /health/details| Server
    Exe -->|opens| Browser
    Server --> AI
    Job[[Windows job object<br/>kill on close]] -.holds.-> AI
    Job -.holds.-> Server
```

The launcher adds only the processes it starts to its job object. When the launcher ends in any way (window closed, Ctrl+C or a crash), Windows closes the job and ends them. `--stop` matches processes by their full executable path, so it never touches another program's Ollama or server.

## Security

| Concern | Measure |
|---|---|
| Passwords | ASP.NET Core `PasswordHasher<User>` (PBKDF2, salted). Outdated hashes are upgraded on sign-in. |
| Account enumeration | One message for an unknown email and a wrong password. |
| Brute force | `login` rate limit: 10 attempts a minute per IP, on sign-in and registration. |
| Sessions | HTTP-only `aiw.auth` cookie, SameSite=Lax, 8-hour sliding expiry. |
| Authorisation | `[Authorize(Roles = ...)]` on every controller except Home and Account. The client id comes from the `aiw:client_id` claim, so users can't reach other clients' data. Goal queries also filter by client id. |
| CSRF | Global `AutoValidateAntiforgeryToken`. The co-pilot sends the token in the `RequestVerificationToken` header. |
| Headers | CSP `default-src 'self'` (no inline scripts), `X-Frame-Options: DENY`, `nosniff`, strict referrer policy, HSTS outside development, except under `Hosting:LocalOnly` (the launcher's plain-http server on `127.0.0.1`). Only `/demo/*` (the single-file Arthya dashboard) allows inline scripts and Google Fonts, and its `connect-src` names only the local AI's address. |
| Sensitive data | Only the last 4 digits of bank account numbers and Aadhaar are stored. The AI runs on this PC, so portfolio data never goes to an outside service. |
| Local AI access | AIWealth Advisor listens only on `127.0.0.1:11535` and accepts browser calls only from `http://localhost` and `http://127.0.0.1` pages, not from any website. |
| SQL injection | All SQL is parameterised (Dapper parameters and stored procedure arguments). |
| AI cost | `ai` rate limit: 12 calls a minute per signed-in user, keyed on the user id (the limiter runs after authentication). At most 6 tool rounds per answer. Request bodies are capped at 64 KB (413 above that). History is trimmed on the server to the last 12 turns, 4,000 characters each and 16,000 in total. Questions are capped at 1,000 characters. |
| Revoked access | Every request re-checks that the account still exists and is active, so disabling a user signs them out at once. The auth cookie is Secure-only outside development and local-only hosting. |
| Timing | Sign-in hashes a dummy password for unknown emails, so they take as long as wrong passwords. (Registration still says when an email is taken; a real product would confirm by email instead.) |

## The AI co-pilot

The design goal is **answers you can check**. The model is AIWealth Advisor, a private local model: see [ADR-006](decisions/ADR-006-private-local-model.md) and [LocalAI/README.md](../LocalAI/README.md). The grounding design is [ADR-002](decisions/ADR-002-ground-ai-in-simulator-tools.md).

```mermaid
sequenceDiagram
    participant U as Browser
    participant C as AIController
    participant S as AIService
    participant T as AdvisorToolbox
    participant M as AIWealth Advisor (local)
    U->>C: POST /AI/Ask {question, history}
    C->>S: AskAsync(clientId, ...)
    S->>M: system prompt + history + question + 7 tool schemas
    M-->>S: tool_calls project_goal {goal_id, extra_monthly_sip}
    S->>T: Execute("project_goal", json)
    T-->>S: {probability_percent, median_corpus, ..._text}
    S->>M: role "tool" result
    M-->>S: final text
    S->>S: GroundingCheck: every ₹ and % traced to a tool result?
    S-->>C: AdvisorReply {text, source "local", toolCalls[], model, unverifiedFigures[]}
    C-->>U: JSON, rendered with each tool call expandable
```

- **Tools**:
  - `get_portfolio`: value, holdings with each scheme's return and share of the total gain, allocation and goals.
  - `project_goal`: Monte Carlo with what-ifs.
  - `simulate_sip`: any SIP or lump sum without a saved goal.
  - `stress_test`: four scenarios.
  - `risk_metrics`: volatility, VaR, concentration, category and riskometer exposure, and data limitations.
  - `compare_funds`: two or three schemes side by side.
  - `lookup_knowledge`: approved explanations from `KnowledgeBase`.
- **Grounding**: the prompt has numbered rules and a tool guide written for a small model. Tool outputs carry `_text` fields (for example `"₹5.08 L"`) and `_meaning` fields (for example what a range covers), which small models misread far less than raw numbers.
- **Grounding check**: `GroundingCheck` extracts every ₹ amount and percentage from the answer and matches it to numbers in the tool outputs or the question, allowing for the rounding shown. Anything unmatched goes back in `unverifiedFigures`, and the chat shows it as "Check these figures".
- **Audit trail**: every call is recorded as a `ToolCallRecord` with its input, output and error flag, returned to the browser and shown under the answer.
- **Robust calls**: `OllamaChatModel` also accepts tool calls that a small model writes as text, inside `<tool_call>` tags or a JSON code block, but only for tools it was offered. A reply cut off at the length limit never runs its tools. Tool errors (unknown goal, bad JSON, out-of-range what-ifs) go back to the model as tool results instead of throwing.
- **Offline mode**: if the model is switched off or not running (`LocalModelUnavailableException`), `RuleBasedInsights` answers and the reply says how to start the AI. It covers readiness, empty portfolios, equity above the profile's ceiling, cash drag, single-fund concentration, losses and goal probability bands.
- **Evaluation**: `Tests/AIWealthSimulator.Eval` scores a model on 80 questions. See [docs/ai-eval/README.md](ai-eval/README.md).

## Front end

- Bootstrap 5 grid and forms with a custom token-based stylesheet (`wwwroot/css/site.css`). Asset classes have fixed colours, and status pills always pair colour with a word.
- Charts are server-rendered SVG in Razor (`_FanChart`, `_AllocationBar`, stress bars). There's no chart library, the page works without JavaScript, and each chart has a text or table alternative. See [ADR-004](decisions/ADR-004-server-rendered-svg-charts.md).
- `site.js` only drives the co-pilot panel. It escapes all model output before applying minimal Markdown (paragraphs, bullets, bold).
- The culture is fixed to `en-IN`. Money uses the `Inr` helper: `₹1,00,000` grouping, and `₹4.50 L` / `₹2.50 Cr` for headlines.

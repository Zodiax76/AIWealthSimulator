# AI Wealth Simulator: design (version 1.0, the college brief)

This is the design the build follows. It answers the brief's first request: the proposed folder structure, the database
tables, and the admin and client workflows. Every requirement it covers has an ID in
[requirements/REQUIREMENTS.md](requirements/REQUIREMENTS.md), shown in brackets, for example (R4.2).

> Educational simulator. There are no real investments, payments, KYC checks or links to real market systems. Every person,
> PAN, UCC, bank account and NAV in it is synthetic.

## 1. Architecture in one paragraph

A single ASP.NET Core MVC web application (R1.1). The browser talks to **controllers**. Controllers check who the user is,
then ask **services** to apply the business rules: onboarding status, readiness, portfolio maths, AI. Services read and
write through **repositories** in the `Data` folder, which use plain ADO.NET (`SqlConnection`, `SqlCommand`,
`SqlDataReader`, `SqlTransaction`) against SQL Server (R1.2). There are no separate UI, BAL or DAL projects, no Entity
Framework and no microservices (R15.6).

```mermaid
flowchart LR
    Browser -->|HTTP| Controllers
    Controllers --> Services
    Services --> Repositories["Data/ repositories (ADO.NET)"]
    Repositories --> SQL[(SQL Server<br/>AIWealthSimulatorDB)]
    Services --> AI["AI assistant<br/>(local model or mock mode)"]
    AI -->|tools: read-only facts| Services
```

## 2. Folder structure (R1.8)

| Folder | What lives there, in simple words |
|---|---|
| `Controllers/` | One class per area of the site. A controller receives a request, checks the user is allowed, calls a service, and picks a page to show. It holds no business rules. |
| `Models/` | Plain classes shaped like the database tables (`Client`, `ClientHolder`, `Nominee`, ...), plus the status and role constants. |
| `ViewModels/` | What a page or form needs. Validation attributes (required, email, PAN format) live here so errors show next to the field. |
| `Views/` | Razor pages (HTML plus C#). `Shared/` has the layout, the progress bar, charts and the AI panel. |
| `Data/` | **ADO.NET database code.** `Db` opens connections and builds parameterised commands. Each repository owns one area (users, clients, onboarding, admin, investments, reports, AI log). `DemoDataStore` is an in-memory copy used by the tests and by the no-SQL demo mode of the exe. |
| `Services/` | Business rules that more than one controller needs: the onboarding status machine, the requirements matrix, readiness checks, admin assistance with audit, buying and redeeming, P&L, SIP, projections and the AI assistant. |
| `wwwroot/` | CSS, JavaScript, Bootstrap and Chart.js (stored locally, no CDN), and images. |
| `SQL Scripts/` | `01_CreateDatabase.sql`, `02_CreateTables.sql`, `03_SeedDemoData.sql`, `04_StoredProcedures.sql`, `05_SampleQueries.sql`. |
| `Tests/` | Automated tests (xUnit). Unit tests need nothing installed. SQL tests run the real scripts against SQL Server Express. |
| `LocalAI/` | The free local AI model (optional). Without it the app uses mock mode. |
| `Launcher/` | `AIWealthSimulator.exe`, which starts everything with a double-click. |
| `docs/` | Design, database, testing, viva preparation and project report outline. |

## 3. Users and logins (R2)

- The landing page shows two cards, **Client Login** and **Admin Login** (R2.1). Each goes to its own sign-in page.
- The client page only accepts Client accounts and the admin page only Admin accounts. A wrong role gets the same "Email or password is incorrect" message as a wrong password, so the page doesn't reveal which emails belong to admins.
- Passwords are hashed with ASP.NET Core's `PasswordHasher` (PBKDF2 with a salt) (R2.3). Five failed attempts lock the account for 15 minutes, and a rate limit also applies per IP.
- Sign-in creates an HTTP-only cookie. **Every** admin controller has `[Authorize(Roles = "Admin")]`, and every client area has `[Authorize(Roles = "Client")]` (R2.2). Logout clears the cookie. A disabled account is signed out on its next request.
- A client's id always comes from their sign-in cookie, never from the URL or a form field (R10.5, R13.8). Admin pages take a client id in the URL, but only admins can open them.
- Demo accounts (the admin and the demo clients) come only from `03_SeedDemoData.sql` and the demo store, which are for development and demos (R2.4). No passwords or keys are in source code. The committed connection string uses Windows authentication, so it holds no password; another server can be set with user secrets or an environment variable (R13.9).

## 4. Client onboarding

Registration (step 1) creates the login. Steps 2 to 7 are the onboarding wizard. A progress bar shows all 7 steps with done, current and pending (R3.8).

| Step | Page | Saves to |
|---|---|---|
| 1 Registration | `Account/Register`: name, email, mobile, password, confirm (R3.1) | `Users`, `Clients`, `ClientOnboarding` (NotStarted) |
| 2 KYC | Client type, date of birth, demo PAN. The demo UCC is allotted and shown here (R3.2) | `Clients.ClientType`, `ClientHolders` (Primary) |
| 3 Personal | Address, occupation, income, plus what the client type needs: joint holders, NRI details or guardian (R3.3, R9) | `ClientPersonalDetails`, `ClientHolders`, `ClientNriDetails` |
| 4 Nominees | Add, edit or remove up to 3 nominees whose shares total 100%, or opt out (R3.4) | `ClientNominees`, `ClientOnboarding.NomineeDecision` |
| 5 Bank | Holder name, bank, synthetic account number (only the last 4 are kept), IFSC, account type (R3.5) | `ClientBankDetails` |
| 6 Documents | Upload the demo documents the type needs: PDF, JPG or PNG, 2 MB at most (R3.6) | `ClientDocuments` (the file itself is stored in the row as `VARBINARY`, never under `wwwroot`) |
| 7 Review | Everything on one page with **Edit** links, then **Submit for verification** (R3.7) | `ClientOnboarding.Status = SubmittedForVerification` |

The UCC is allotted by the system (for example `AIW100045`), as a broker would, instead of typed in. That avoids clashes and fake-looking codes; the brief's "collect Demo UCC" is met by showing it at step 2.

### 4.1 Requirements matrix by client type (R9.6)

These are **educational assumptions** for the demo, loosely modelled on Indian mutual-fund practice. They are not regulatory requirements. M = mandatory, O = optional, — = not applicable.

| Information | Individual | Joint | NRE/NRO | Minor |
|---|---|---|---|---|
| Primary holder name, date of birth | M (18+) | M (18+) | M (18+) | M (**under 18**) |
| Primary holder demo PAN | M | M | M | O |
| Address, occupation, income band | M | M | M (Indian address O) | M (occupation "Student") |
| Joint holders (2nd, 3rd) | — | M: at least 1, at most 2; each 18+ with a PAN different from the others | — | — |
| Mode of holding | — | M: "Jointly" or "Anyone or survivor" | — | — |
| NRI details: country of residence (not India), overseas address, NRE or NRO, demo passport number | — | — | M | — |
| Guardian: name, date of birth (18+), demo PAN, relationship (father, mother or court-appointed) | — | — | — | M |
| Nominee decision (nominate or opt out) | M | M | M | — (nomination isn't allowed on a minor's folio) |
| Bank account type | Savings or Current | Savings or Current | **NRE or NRO**, matching the NRI details | Savings (minor's account) |
| Identity proof, address proof, photograph | M | M | M | M |
| Joint holder identity proof | — | M | — | — |
| Passport copy, overseas address proof | — | — | M | — |
| Minor's age proof, guardian identity proof | — | — | — | M |
| Bank proof (cancelled cheque) | O | O | O | O |

The matrix is one C# class, `OnboardingRequirements`. The forms, the review page, the readiness check and the admin screen
all use it, so the rules are written once. The forms show only the fields that apply to the chosen type (R9.5).

## 5. Onboarding status system (R4)

```mermaid
stateDiagram-v2
    [*] --> NotStarted: registers
    NotStarted --> InProgress: first section saved (client or admin assist)
    InProgress --> SubmittedForVerification: client submits (all mandatory sections complete)
    SubmittedForVerification --> VerificationInProgress: admin starts review
    SubmittedForVerification --> ChangesRequested: admin requests corrections
    VerificationInProgress --> ChangesRequested: admin requests corrections
    ChangesRequested --> SubmittedForVerification: client fixes and resubmits
    ChangesRequested --> VerificationInProgress: admin fixes by assisted edit (no confirmation pending)
    VerificationInProgress --> Verified: Verify Client (every section verified)
    Verified --> InvestmentReady: Mark Investment Ready (readiness check passes)
    Verified --> VerificationInProgress: a verified section is corrected
    InvestmentReady --> VerificationInProgress: a verified section is corrected (investing paused)
    NotStarted --> Rejected: admin rejects (reason required)
    InProgress --> Rejected
    SubmittedForVerification --> Rejected
    VerificationInProgress --> Rejected
    ChangesRequested --> Rejected
    Verified --> Rejected
```

- `OnboardingStatusMachine` holds this table and refuses any other move (R4.2). Each move writes a `ClientVerificationHistory` row with who, when, from, to and remarks (R6.4).
- A status change only succeeds if the status in the database is still the one the page showed (`UPDATE ... WHERE Status = @expected`). Two admins can't approve the same client over each other.
- Clients can edit only while `NotStarted`, `InProgress` or `ChangesRequested`. After submitting, sections are locked for the client.
- Investing needs `InvestmentReady` (R4.4). `Verified` isn't enough (R4.5).

### 5.1 Section review (R6.2)

Each client has one `OnboardingSectionStatus` row per section: Registration, KYC, Personal, Joint holders, NRI, Guardian,
Nominees, Bank and Documents. The review status is **Pending review**, **Verified**, **Changes required** or
**Not applicable**. Sections that don't apply to the client type are set to Not applicable automatically.

Whether a section is **complete** is always worked out from the data by `OnboardingRequirements`, never stored, so it
can't go stale. Editing a section, by the client or an admin, sets its review back to Pending review, so a changed section
can't keep an old "Verified". Each uploaded document also has its own review (Accepted or Rejected, with remarks), so a
single bad file can be sent back.

## 6. Admin portal (R5, R6)

| Page | Contents |
|---|---|
| Dashboard | Cards: total clients, awaiting verification, incomplete onboarding, changes requested, verified, investment-ready (R5.1). Counts come from one stored procedure. Charts: onboarding funnel and clients by type. |
| Client search | Search box (UCC, PAN, name, email, mobile) plus filters for client type and status, sort by any column, 20 per page, and Reset (R5.2–R5.4). It runs as `usp_SearchClients` with `OFFSET/FETCH`, so only one page is loaded. |
| Client list | Name, UCC, email, mobile, type, registered, onboarding status, verification, investment-ready, and actions (R5.5, R5.6). |
| Client detail | Tabs: Registration · KYC · Personal · Joint holders / NRI / Guardian (only the tab the type needs) · Nominees · Bank · Documents · Progress · Verification history · Reports · Notes and activity (R6.1). Each section has its review status and **Verify** / **Request changes** buttons with remarks (R6.2, R6.3). |
| Assist client | Edit a section on the client's behalf (§7). |
| Readiness panel | The server-side readiness checklist, with every unmet item shown in red (R8.5). **Verify Client** and **Mark Investment Ready** are separate buttons, and each is disabled until its check passes (R8.2). |

## 7. Admin-assisted onboarding (R7)

```mermaid
sequenceDiagram
    actor A as Admin
    participant S as OnboardingService
    participant DB as SQL Server
    actor C as Client
    A->>S: open Assist Client for a section, enter corrections and a reason
    S->>S: validate with the same rules as the client form (the same EditAsync path the client uses)
    S->>DB: one SqlTransaction: update the section, write old and new values to AdminAssistanceLog, set the section to Pending review, write history
    S-->>A: saved, progress recalculated
    C->>C: dashboard shows "Updated by operations on 26 Sep: reason" (and "Please confirm" if asked)
    C->>S: Confirm (or Report a problem)
    A->>S: continue verification
```

Safeguards:
- The edit and its log are one transaction, so neither can exist without the other. Old and new values are stored per field (R7.3, R7.4). Bank account numbers are logged masked.
- Every section records who last edited it (`Client` or `Admin`), and the admin screens mark admin-assisted data "Assisted" (R7.5).
- The admin can tick **Ask the client to confirm**. The section can't be verified until the client confirms (R7.6).
- The assist forms never show or change the password, and there is no "sign in as client" feature (R7.7).
- Assisting never marks anything Verified; verification is a separate, recorded action on the review screen (R7.8). The history names the admin who assisted and the admin who verified, so a reviewer can see when they were the same person. A real firm would require a second admin (maker-checker); the demo records it instead of blocking it.
- Mark Investment Ready re-runs the readiness check on the server inside the same transaction as the update. There is no override and no exception path at all (R7.9, R7.10): the only optional document, bank proof, is simply optional for every type.
- An admin editing on a client's behalf sees a yellow banner: "You are editing on behalf of <name>. Changes are logged." (R7.11)

## 8. Readiness check (R8)

`ReadinessService.Evaluate(profile)` returns a list of named checks, each met or not, with a reason:

1. Registration details complete.
2. KYC complete for the client type (age rule, PAN rule).
3. Personal details complete.
4. Type-specific details complete: joint holders, NRI details or guardian.
5. Nominee decision recorded (shares total 100%, or opted out), or not applicable.
6. Bank details present, with an account type allowed for the client type.
7. Every mandatory document uploaded and accepted.
8. No section waiting on changes, and no client confirmation pending.
9. Every applicable section verified by an admin.
10. Status is `Verified`.

**Mark Investment Ready** needs all ten. It records the admin, the time and their notes, and unlocks investing (R8.6).
Checks 1–7 must pass for a client to submit; checks 1–9 must pass to Verify. Readiness is never read from the browser (R8.4).

## 9. Investment simulator (R11)

- **Schemes:** 12 fictional schemes (equity, debt, hybrid, gold, liquid) with a riskometer level, expense ratio and minimums. Version 1.2 adds 15 fictional stocks to the same catalogue (§9.1).
- **NAV history:** synthetic daily NAVs for 3 years, generated by a fixed formula (a seeded random walk per scheme with its own drift and volatility), so they're the same on every PC. Shown on the page as "Synthetic NAV (not real market data)" (R11.6). The server fills in any days missing up to today at startup, so NAVs never go stale.
- **Buy:** amount divided by the day's NAV gives units. **Redeem:** by amount or all units. Each is one `SqlTransaction`: lock the holding row, check the rules, write the transaction, update the holding. Either everything is saved or nothing is (R13.7).
- **P&L:** average cost. On a redemption, the realised gain is the proceeds minus the average cost of the units sold, stored on that transaction. Unrealised gain is the current value minus the cost of the units still held (R11.4).
- **SIP plans:** monthly amount, day of month, start date. **Pay due instalments** processes every instalment up to today, at that day's NAV (R11.5).
- **Goal planner and stress tests** (from version 0.x) stay: a Monte Carlo projection and scenario shocks.
- Investing is blocked unless the client is `InvestmentReady`, and fund risk above the client's risk profile needs a tick to acknowledge (R11.1). There are no links to BSE StAR MF, payment gateways or any real system (R11.7).

### 9.1 Stocks (version 1.2, beyond the brief, R17.1)

- **What:** 15 fictional listed companies, one per sector (Metals, Power, IT Services, Banking, FMCG, Pharma and so
  on). Every name ends in "(Demo)" and every code starts with `AIW-ST-`. The "fund house" is "Synthetic exchange
  (demo)". Every stock's riskometer is **Very High**, because one company can fall much further than a fund.
- **Where:** in the same catalogue table as the funds, `dbo.MutualFundSchemes`. A new column, `InstrumentType`, says
  `'MutualFund'` or `'Stock'` (CHECK constraint, default `'MutualFund'`). In C# it is `InstrumentTypes` in
  `Models/Constants.cs` and `IsStock` on `MutualFundScheme` and `PortfolioHolding`.
- **Why one table:** a stock needs everything a fund already has: a daily synthetic price, holdings, the
  `Transactions` ledger, average-cost P&L, stress tests, the NAV top-up at start-up and parity between the SQL seed
  and the demo data. One table means all of that works without a second copy of the code. The asset class is Equity,
  so allocation and stress tests treat a stock as equity.
- **Prices:** the same seeded random-walk formula as the NAVs, with each company's own start price, drift and
  volatility (for example Sunfield Renewables starts at ₹58 with 38% volatility). NAVHistory now holds 27 instruments.
- **Trading:** in whole shares. The order form asks for a number of shares, and the amount is shares × today's price,
  so the units bought are exactly the shares. Selling more shares than you hold is refused with the number you do hold.
  "Sell all my shares" works like "Redeem all my units". Each order is still one `SqlTransaction`, as for funds.
- **What stocks don't have:** SIPs (a SIP for a stock is refused: "SIPs are for mutual funds"), an expense ratio or
  exit load, and a place in the fund list. The fund list (`/Investment/Schemes`) shows funds only; stocks have their
  own page, `/Investment/Stocks`, with price, 1-year return and volatility. A stock's detail page reuses
  `/Investment/Scheme/{id}` and shows the share price and volatility with no SIP button. Holdings show shares.
- **Suitability:** as for funds. A profile below Growth needs the risk tick to buy a stock, because Very High is above
  its limit.

## 10. AI features (R12)

- The AI **explains**. It never calculates or approves (R12.1). Every figure comes from a server "tool", for example `get_portfolio`, `get_transactions`, `sip_calculator` or `get_onboarding_status`. The AI calls tools, then writes the answer, and a grounding check flags any ₹ or % figure no tool produced (R12.3).
- **Client assistant:** portfolio, value changes, allocation, invested vs current, transactions, SIP maths, terminology (R12.2).
- **Scenario simulator:** monthly SIP, years and an assumed annual return, calculated in C# with the standard SIP future-value formula. There's a year-by-year table and a chart, labelled "Illustration based on your assumed return. Not a guarantee or a recommendation." (R12.4)
- **Admin summaries:** "Summarise this client's onboarding" gives progress, missing items, remarks and a report summary. It's labelled "AI summary, check before acting". The AI has no tool that can change data (R12.5).
- **Modes:**
  - **Local model:** a free model running on this PC. Nothing leaves the PC and no key is needed.
  - **Mock mode:** deterministic rule-based answers, used whenever the model isn't running.
  
  Every answer shows which mode produced it (R1.6, R12.6). Each AI call is logged in `AIAnalysisLogs`.
- **Privacy:** tools only ever read the signed-in client's data, or for admins the client they opened. There are no API keys or outside AI services (R12.6).

### 10.1 AI suggestions (version 1.2, beyond the brief, R17.2)

The page `/Investment/Suggestions` (Invest → AI suggestions) and the AI tool `get_suggestions` show the same
suggestions. **Fixed, explainable rules** in `Services/SuggestionEngine.cs` work them out; the language model never
picks an investment, it only explains what the rules returned. So R12.1 still holds: the AI doesn't calculate and
doesn't approve. Every suggestion is labelled "educational suggestions from simple rules applied to synthetic data
… not investment advice".

The rules start from the client's risk profile and its **model mix**, the target share of each asset class:

| Profile | Equity | Hybrid | Debt | Gold | Liquid |
|---|---|---|---|---|---|
| Conservative | 20% | 10% | 55% | 5% | 10% |
| Moderate | 35% | 15% | 40% | 5% | 5% |
| Balanced | 50% | 10% | 30% | 7% | 3% |
| Growth | 65% | 10% | 15% | 7% | 3% |
| Aggressive | 80% | 5% | 7% | 5% | 3% |

1. **A fund for each asset class of the mix.** Among the funds in that class whose riskometer the profile allows, the
   pick is the one with the best score: the 3-year return a year (or the 1-year return if there is no 3-year history)
   minus the expense ratio. A tie goes to the cheaper fund. The returns come from the synthetic price history. A
   lock-in fund (the ELSS tax saver) is never picked, because the money can't be taken out for three years. If no fund
   in a class fits the profile, the least risky one is shown, flagged "above your profile", and buying it still needs
   the risk tick.
2. **Rebalancing.** For each asset class, today's share of the portfolio is compared with the model mix. A class 5 or
   more percentage points away gets a buy (below the mix) or a sell (above it). The amount is the gap in rupees,
   rounded to the nearest ₹100. A buy uses that class's fund pick; a sell uses the largest holding in the class. The
   note gives the net new money the moves need, or the cash they free, and warns that selling can mean tax and exit
   loads in real life. With no investments yet there is nothing to rebalance.
3. **SIP for each goal.** The Monte Carlo engine (`SimulationService`) gives the goal's chance now, and the monthly SIP
   it needs for an 80% chance, rounded up to ₹500. If that is more than the current SIP, the suggestion says by how
   much and names a top-up fund (the equity pick if it fits the profile, otherwise the hybrid pick). If no SIP within
   the simulator's range reaches 80%, it says so and suggests a later year or a smaller target.
4. **Stocks, for Growth and Aggressive profiles only.** A stock's riskometer is Very High, and only these two profiles
   allow it. The ceiling for direct shares is 10% of the portfolio for Growth and 20% for Aggressive; the budget is the
   ceiling minus the shares already held. With a budget of ₹1,000 or more, up to 3 companies are picked from sectors
   the client doesn't hold yet, ranked by 1-year return per unit of volatility. The budget is split equally, and each
   pick shows the whole number of shares that fits its part at today's price. Conservative, Moderate and Balanced
   clients get no stock picks and a note explaining why: the diversified funds cover their equity share.

Every line on the page links to a pre-filled order (`/Investment/Trade?schemeId=…&amount=…` for a fund,
`&quantity=…` for a stock). The order is still checked in full when it is placed: readiness, minimums, holdings and the
risk tick. Nothing is bought automatically.

## 11. Reports (R10)

| Report | Client | Admin |
|---|---|---|
| Profile | own | any client |
| Onboarding completion | own | any |
| Verification history | own, remarks visible to the client | any, plus internal notes |
| Investment summary, holdings, P&L | own | any |
| Transactions (date range and type filters) | own | any |
| SIP summary | own | any |
| Admin reports: AUM by asset class, onboarding funnel, clients by type and status | — | yes |

Every report has **Export CSV** and **Print / Save as PDF**, which uses the browser's own PDF printing with a print
stylesheet, so no PDF library is needed (R10.3).

## 12. Database: AIWealthSimulatorDB (R13)

21 tables in five groups. Full column lists are in [DATABASE.md](DATABASE.md) and the scripts.

| Group | Table | Purpose | Key relationships |
|---|---|---|---|
| Security | `Roles` | Admin, Client | |
| | `Users` | Login: email, hash, role, lockout | → Roles |
| Client profile | `Clients` | One per client account: UCC, type, holding mode, risk profile | → Users (1:1) |
| | `ClientHolders` | **Every person on the account**: the primary holder, joint holders and the guardian (one row each, with a role) | → Clients |
| | `ClientPersonalDetails` | Address, occupation, income, tax residency | → Clients (1:1) |
| | `ClientNriDetails` | NRE/NRO details | → Clients (1:1, NRI only) |
| | `ClientNominees` | Up to 3 nominees and their shares | → Clients |
| | `ClientBankDetails` | Synthetic bank account (last 4 digits only) | → Clients |
| | `ClientDocuments` | Uploaded demo files: type, size, hash, review status | → Clients, Users |
| Onboarding workflow | `ClientOnboarding` | Status, current step, nominee decision, verified and ready stamps | → Clients (1:1), Users |
| | `OnboardingSectionStatus` | Review status per section | → Clients, Users |
| | `ClientVerificationHistory` | Every status change and review, with remarks (the client can see these) | → Clients, Users |
| | `AdminAssistanceLog` | Field-level old and new values for assisted edits, the reason, and confirmation | → Clients, Users |
| | `AdminActivityLog` | Internal admin audit: notes, views, exports, AI summaries | → Users, Clients |
| Investments | `MutualFundSchemes` | Synthetic schemes and stocks (`InstrumentType` tells them apart, §9.1) | |
| | `NAVHistory` | Daily synthetic NAV or share price | → Schemes |
| | `PortfolioHoldings` | Units and cost held per client and scheme | → Clients, Schemes |
| | `Transactions` | The ledger: purchases, redemptions, SIP instalments, realised gain | → Clients, Schemes, SIPPlans |
| | `SIPPlans` | Monthly plans | → Clients, Schemes |
| | `Goals` | Goal-planner targets | → Clients |
| AI | `AIAnalysisLogs` | Every AI request: feature, mode, tools used, flagged figures | → Users, Clients |

The five most important are `Clients`, `ClientHolders`, `ClientOnboarding`, `OnboardingSectionStatus` and `Transactions`.

```mermaid
erDiagram
    Roles ||--o{ Users : has
    Users ||--o| Clients : "logs in as"
    Clients ||--|{ ClientHolders : "has people"
    Clients ||--o| ClientPersonalDetails : has
    Clients ||--o| ClientNriDetails : "has (NRI)"
    Clients ||--o{ ClientNominees : names
    Clients ||--o| ClientBankDetails : has
    Clients ||--o{ ClientDocuments : uploads
    Clients ||--|| ClientOnboarding : "goes through"
    Clients ||--|{ OnboardingSectionStatus : "reviewed per section"
    Clients ||--o{ ClientVerificationHistory : "has history"
    Clients ||--o{ AdminAssistanceLog : "assisted in"
    Users ||--o{ AdminAssistanceLog : "made by"
    Users ||--o{ AdminActivityLog : "did"
    MutualFundSchemes ||--o{ NAVHistory : priced
    Clients ||--o{ PortfolioHoldings : holds
    MutualFundSchemes ||--o{ PortfolioHoldings : in
    Clients ||--o{ Transactions : makes
    MutualFundSchemes ||--o{ Transactions : in
    SIPPlans ||--o{ Transactions : generates
    Clients ||--o{ SIPPlans : sets
    Clients ||--o{ Goals : plans
    Users ||--o{ AIAnalysisLogs : asks
```

Changes from the brief's suggested list, and why:
- **`DemoClients` is `Clients`**, since everything in the database is demo data and the prefix adds nothing.
- **`ClientKYCDetails` is folded into `ClientHolders`.** PAN and date of birth belong to a *person*, and a joint account has several, so one row per person avoids repeating KYC columns for the 2nd holder, 3rd holder and guardian.
- **`DemoOrders` is folded into `Transactions`.** Simulated orders execute at once, so a separate order table would copy every row.

## 13. ADO.NET approach (R13.6–R13.10)

```csharp
// Every query follows the same pattern: open, parameterise, execute, read, dispose.
await using var connection = await db.OpenAsync(ct);                  // SqlConnection from the connection string
await using var command = connection.CreateCommand();
command.CommandText = "SELECT UserId, PasswordHash FROM dbo.Users WHERE Email = @Email";
command.Parameters.Add("@Email", SqlDbType.NVarChar, 256).Value = email;   // never string concatenation
await using var reader = await command.ExecuteReaderAsync(ct);
if (await reader.ReadAsync(ct)) { /* map columns to a Models.User */ }
```

- All SQL uses parameters with explicit types. There is no string concatenation of user input; even the search's sort column is picked from a fixed list.
- `await using` closes every connection, command and reader, even on errors.
- Multi-step money and workflow operations use `SqlTransaction`, with the isolation and locking explained in comments.
- `SqlDataAdapter` fills a `DataTable` for the CSV exports, where a table of rows is exactly what's needed.
- Stored procedures are used where they help: `usp_SearchClients` (paged search), `usp_GetAdminDashboardCounts`, `usp_GetClientPortfolio` and the four `usp_Report_*` admin reports.
- SQL errors are turned into friendly messages in the repository, for example "This PAN is already registered".

## 14. Build phases

The brief's nine phases, each ending with tests and a commit. Progress is tracked in [PROGRESS.md](PROGRESS.md).

1. Setup: tools, git, the app running.
2. Database and ADO.NET: new schema and seed, repositories, SQL integration tests.
3. Authentication: two logins, roles, lockout, seed accounts.
4. Onboarding: 7 steps, 4 types, status machine.
5. Admin portal: dashboard, search, detail, section review, assistance, verification, readiness.
6. Reports: client and admin reports, filters, CSV, print to PDF.
7. Investing: schemes, NAV history, buy and redeem, P&L, SIP, charts.
8. AI: assistant tools on the new data, scenario calculator, admin summaries, logs, mock mode.
9. Testing and hand-over: tests for every requirement, docs, viva Q&A, GitHub guide.

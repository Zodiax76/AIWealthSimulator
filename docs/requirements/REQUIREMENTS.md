# Requirements: AI Wealth Simulator (college project brief)

Every requirement from the project brief ("MASTER DEVELOPMENT PROMPT — AI Wealth Simulator", 26 Sep 2026), numbered so that
each one can be traced to the code, a test and a demo step. This file is also the build checklist.

Status: ☐ not started · ◐ in progress · ☑ done and verified · ✎ changed by a documented decision (see "Decisions")

Brief sections 19 and 20 set the way of working, not features. They are covered by the phase plan in [DESIGN.md](../DESIGN.md).

## 1. Environment and stack

| ID | Requirement | Status |
|---|---|---|
| R1.1 | ASP.NET Core MVC, C#, a single web project (no separate UI/BAL/DAL projects) | ☐ |
| R1.2 | ADO.NET for all database access: `SqlConnection`, `SqlCommand`, `SqlDataReader`, `SqlDataAdapter` where it fits, `SqlTransaction` for all-or-nothing work. No Entity Framework | ☐ |
| R1.3 | SQL Server database `AIWealthSimulatorDB`, built from scripts | ☐ |
| R1.4 | HTML, CSS, Bootstrap, JavaScript. Chart.js for charts where useful | ☐ |
| R1.5 | Git and GitHub, repository `AIWealthSimulator` | ☐ |
| R1.6 | AI that works in demo mode without a paid API key | ☐ |
| R1.7 | Nothing needs installing without a stated reason | ☐ |
| R1.8 | Folders: Controllers, Models, Views, Data (ADO.NET), Services (only where useful), wwwroot, SQL Scripts, Tests. Each folder and major class explained in simple language | ☐ |
| R1.9 | Educational simulator only: no real investments, payments or links to real transaction systems | ☐ |

## 2. Portal, login and security (brief §4)

| ID | Requirement | Status |
|---|---|---|
| R2.1 | Landing page with two separate options: **Admin Login** and **Client Login** | ☐ |
| R2.2 | Role-based authorisation on controller actions, not just hidden menus. Clients can't reach admin pages | ☐ |
| R2.3 | Hashed passwords (never plaintext), auth cookies, roles or policies, session where needed, proper logout | ☐ |
| R2.4 | Demo admin created only by a development seed. No production credentials or secrets in git | ☐ |

## 3. Client onboarding (brief §5)

| ID | Requirement | Status |
|---|---|---|
| R3.1 | Step 1, registration: full name, email, mobile, password, confirm password. Required fields checked; duplicate accounts blocked | ☐ |
| R3.2 | Step 2, KYC: demo UCC, PAN-like demo identifier, date of birth, client type (Individual, Joint, NRE/NRO, Minor). Synthetic identifiers only, never checked against real databases | ☐ |
| R3.3 | Step 3, personal information that depends on the client type | ☐ |
| R3.4 | Step 4, nominees: add one or more, edit, remove, or record an allowed opt-out | ☐ |
| R3.5 | Step 5, synthetic bank details. No real credentials, PINs or OTPs | ☐ |
| R3.6 | Step 6, demo document upload with file type and size checks. Labelled as a demo; never claims real KYC verification | ☐ |
| R3.7 | Step 7, review of everything entered, with edit links, then submit. Status becomes `SubmittedForVerification` | ☐ |
| R3.8 | The client can see their progress and any action they need to take | ☐ |

## 4. Onboarding status system (brief §6)

| ID | Requirement | Status |
|---|---|---|
| R4.1 | Statuses: NotStarted, InProgress, SubmittedForVerification, VerificationInProgress, ChangesRequested, Verified, InvestmentReady, Rejected | ☐ |
| R4.2 | Allowed transitions defined and enforced | ☐ |
| R4.3 | Client dashboard shows: current status, completed steps, pending steps, admin verification status, requested corrections, next action, and whether investing is available | ☐ |
| R4.4 | No simulated investing until the client is `InvestmentReady` | ☐ |
| R4.5 | `Verified` alone doesn't allow investing if any required step is incomplete | ☐ |

## 5. Admin dashboard, search and list (brief §7)

| ID | Requirement | Status |
|---|---|---|
| R5.1 | Summary cards: total clients, awaiting verification, incomplete onboarding, changes requested, verified, investment-ready | ☐ |
| R5.2 | Search by UCC, PAN/demo id, full name, email, mobile, client type or onboarding status | ☐ |
| R5.3 | Filtering, sorting, pagination, and a clear search/reset | ☐ |
| R5.4 | Search runs as parameterised SQL on the server (no loading every record to filter in the browser) | ☐ |
| R5.5 | List columns: name, UCC, email, mobile, client type, registration date, onboarding status, verification status, investment-ready status, actions | ☐ |
| R5.6 | Actions: view details, review onboarding, assist client, request corrections, verify, mark investment-ready (only when all conditions are met), view reports | ☐ |

## 6. Admin client detail and verification (brief §8)

| ID | Requirement | Status |
|---|---|---|
| R6.1 | Profile in sections or tabs: registration, KYC, personal, joint holders, NRE/NRO, guardian and minor, nominees, bank, documents, onboarding progress, verification history, reports, admin notes and activity | ☐ |
| R6.2 | Each section marked Pending review, Verified, Changes required, or Not applicable | ☐ |
| R6.3 | Remarks when requesting changes or verifying | ☐ |
| R6.4 | Who did each action, and when, is recorded | ☐ |

## 7. Admin-assisted onboarding (brief §9, a core feature)

| ID | Requirement | Status |
|---|---|---|
| R7.1 | Workflow: search, open the record, find the incomplete or wrong section, **Assist Client / Edit Onboarding**, save, audit log, progress recalculated, client sees the update and remarks, verification continues | ☐ |
| R7.2 | Covers: registered but no personal details, no nominee, no bank details, wrong information, an invalid document, and a submission needing corrections | ☐ |
| R7.3 | Never silently overwrites: previous and new values recorded for important changes | ☐ |
| R7.4 | Log records admin id, time, client id, section and reason | ☐ |
| R7.5 | Client-entered and admin-assisted information are told apart | ☐ |
| R7.6 | The admin can ask the client to confirm sensitive corrections | ☐ |
| R7.7 | The admin can't impersonate the client or see their password | ☐ |
| R7.8 | The admin can't mark unverified information as verified to skip onboarding | ☐ |
| R7.9 | Investment-ready is impossible while mandatory requirements are incomplete | ☐ |
| R7.10 | Any allowed exception needs a reason, is recorded, and never skips essential checks | ☐ |
| R7.11 | The UI makes it obvious when an admin is editing on a client's behalf | ☐ |

## 8. Verification and investment readiness (brief §10)

| ID | Requirement | Status |
|---|---|---|
| R8.1 | Workflow: registration, onboarding, submission, admin review, corrections, verification, investment ready | ☐ |
| R8.2 | Separate **Verify Client** and **Mark Investment Ready** actions | ☐ |
| R8.3 | Readiness checks: required details, type-specific details, nominee decision, bank details, document checks, no open mandatory corrections, required sections approved by an admin | ☐ |
| R8.4 | Readiness worked out on the server, never trusted from the browser | ☐ |
| R8.5 | If not ready, the admin sees exactly what's missing | ☐ |
| R8.6 | Once ready: status updated, approving admin, time and notes recorded, investing unlocked | ☐ |

## 9. Client types (brief §11)

| ID | Requirement | Status |
|---|---|---|
| R9.1 | Individual: one person | ☐ |
| R9.2 | Joint: several holders, one marked primary | ☐ |
| R9.3 | NRE/NRO: extra demo fields for the NRI case | ☐ |
| R9.4 | Minor: minor's details plus guardian details | ☐ |
| R9.5 | Forms and checks depend on the type (not every field for every type) | ☐ |
| R9.6 | A requirements matrix (mandatory, optional, not applicable) per type, documented as educational assumptions rather than regulation | ☐ |

## 10. Reports (brief §12)

| ID | Requirement | Status |
|---|---|---|
| R10.1 | Per client: profile, onboarding completion, verification history, investment summary, holdings, transactions, profit/loss, SIP summary | ☐ |
| R10.2 | Filters: date range and transaction type | ☐ |
| R10.3 | View on screen, plus CSV or PDF export where practical | ☐ |
| R10.4 | Clients see only their own reports; admins see everyone's | ☐ |
| R10.5 | Changing an id in the URL never exposes another client | ☐ |

## 11. Investment simulator (brief §13)

| ID | Requirement | Status |
|---|---|---|
| R11.1 | Available only once the client is investment-ready | ☐ |
| R11.2 | Demo schemes, scheme details and NAV history | ☐ |
| R11.3 | Buy and redeem simulation | ☐ |
| R11.4 | Transaction history, holdings, current value, invested amount, unrealised and realised profit/loss | ☐ |
| R11.5 | SIP simulation | ☐ |
| R11.6 | NAV data is AMFI history where allowed, or synthetic and clearly labelled. Never presented as live prices | ☐ |
| R11.7 | No link to BSE StAR MF, payment systems or any real execution provider | ☐ |

## 12. AI features (brief §14)

| ID | Requirement | Status |
|---|---|---|
| R12.1 | AI never does the financial calculations and never approves onboarding | ☐ |
| R12.2 | Client assistant: explain portfolio, value changes, allocation, invested vs current value, transaction history, SIP maths, and terminology | ☐ |
| R12.3 | Portfolio explanation uses values the server calculated; the AI can't invent holdings, returns, NAVs, transactions or client data | ☐ |
| R12.4 | Scenario simulator: monthly SIP, duration, assumed annual return, worked out in deterministic C#, labelled as an illustration and not a guarantee or recommendation | ☐ |
| R12.5 | Admin AI summaries: onboarding progress, incomplete sections, verification remarks, client report summaries. Only an admin can verify or approve | ☐ |
| R12.6 | Synthetic data only; nothing sent to an outside AI service; no leaks between clients; no keys in code; mock mode without a key; AI content labelled; AI output explanatory, not authoritative | ☐ |

## 13. Database (brief §15–16)

| ID | Requirement | Status |
|---|---|---|
| R13.1 | New database `AIWealthSimulatorDB`, normalised, with no redundant tables | ☐ |
| R13.2 | Every table has a primary key, foreign keys, types, required fields, constraints, and indexes where useful | ☐ |
| R13.3 | Scripts `01_CreateDatabase.sql`, `02_CreateTables.sql`, `03_SeedDemoData.sql`, plus stored procedures and sample queries | ☐ |
| R13.4 | Synthetic seed clients covering all four types and several onboarding states | ☐ |
| R13.5 | Exact steps for running the scripts in SSMS | ☐ |
| R13.6 | ADO.NET operations: register, authenticate, search clients, load profile, save onboarding section, update details, record verification, update status, mark investment-ready, load reports, create simulated order, update portfolio, load AI context | ☐ |
| R13.7 | Parameterised queries only; `using` for every resource; async where it fits; transactions for multi-step money operations | ☐ |
| R13.8 | Authorisation never trusts a user id sent by the browser | ☐ |
| R13.9 | Connection string kept out of committed source | ☐ |
| R13.10 | ADO.NET code explained simply, for the viva | ☐ |

## 14. GitHub (brief §17)

| ID | Requirement | Status |
|---|---|---|
| R14.1 | Guide: local solution, `git init`, create the GitHub repo, connect, commit, push, clone on another PC, restore and run, recreate the database | ☐ |
| R14.2 | Repo holds source, SQL scripts, seed data, setup steps and docs, and no passwords, keys, real data, secrets or production connection strings | ☐ |
| R14.3 | Never ask for the GitHub password or token; never claim a push that wasn't verified | ☐ |

## 15. Project quality (brief §18)

| ID | Requirement | Status |
|---|---|---|
| R15.1 | Clear home page, separate logins, professional responsive Bootstrap dashboards | ☐ |
| R15.2 | Validation messages, error handling, loading indicators, search and filters, progress indicators | ☐ |
| R15.3 | Demo data and useful charts | ☐ |
| R15.4 | Meaningful comments | ☐ |
| R15.5 | README, setup steps, project report outline, database relationship diagram, workflow diagram, test cases, viva questions and answers | ☐ |
| R15.6 | No needless enterprise architecture, microservices or paid infrastructure | ☐ |

## 16. Central workflow (final requirement)

| ID | Requirement | Status |
|---|---|---|
| R16.1 | End to end: client registers, completes onboarding, admin searches and reviews, admin assists where needed, admin verifies, system checks readiness, admin activates investing, client uses the simulated fund portal and AI assistant. Proven by an automated test and a scripted demo | ☐ |

## Decisions

Changes to the brief, with reasons. The owner asked for these calls to be made without waiting.

| Date | Decision | Why |
|---|---|---|
| 2026-09-26 | Evolve the existing `AIWealthSimulator` project instead of starting a new one | Chosen by the owner. The brief assumed there was no project yet |
| 2026-09-26 | Install SQL Server Express, sqlcmd, SSMS, GitHub CLI and Visual Studio 2026 Community on this PC | Chosen by the owner. None were installed, and the database code can't be checked without SQL Server |

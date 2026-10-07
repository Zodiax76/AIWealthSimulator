# Viva questions and answers

Short answers you can give out loud, each with the file to open if the examiner wants to see the code. Grouped from the
big picture down to the details. The requirement IDs (R…) refer to [REQUIREMENTS.md](../requirements/REQUIREMENTS.md).

## 1. The project

**Q1. What does the project do, in one minute?**
It's an educational mutual-fund platform. A client registers and completes a 7-step onboarding that depends on their
client type. An admin reviews it section by section, can fix problems on the client's behalf with an audit trail,
verifies the client, and then marks them investment-ready once the server's readiness check passes. Only then can the
client buy, redeem and run SIPs in synthetic funds, trade whole shares of synthetic companies, see profit and loss,
get rule-based suggestions, export reports, and ask an AI assistant that explains their figures.

**Q2. Who are the users?**
Two roles: **Client** and **Admin**. They have separate login pages, and every controller checks the role. There are two
demo admins (Operations Admin and KYC Verifier) and nine demo clients covering all four client types and all eight
onboarding statuses.

**Q3. Is anything real?**
No. Every person, PAN, UCC, bank account and NAV is synthetic. There are no payments, no real KYC checks and no link to
BSE StAR MF or any exchange (R1.9, R11.7). The pages say so.

**Q4. What was the hardest part?**
The workflow rules: making sure a client can never reach investing with incomplete or unverified information, even when an
admin edits on their behalf, two admins act at the same time, or a verified section is changed later. That's why the status
machine, the readiness check and the audit are each in one place and tested against both data stores.

## 2. Architecture and MVC

**Q5. Why ASP.NET Core MVC?**
The brief asked for it, and it suits a form-heavy application: server-side validation, Razor views, antiforgery tokens
and cookie authentication are built in. It's one web project (R1.1). There are no separate UI/BAL/DAL projects and no
microservices, because the app doesn't need them (R15.6).

**Q6. Explain the layers.**
Browser → **controller** (checks the user, binds and validates the form) → **service** (business rules) →
**repository interface** → **ADO.NET repository** (SQL Server) or the in-memory **DemoDataStore**. Controllers hold no
rules; services never see SQL. See [ARCHITECTURE.md](../ARCHITECTURE.md).

**Q7. What's the difference between a Model and a ViewModel here?**
`Models/` are shaped like the tables (`Client`, `ClientHolder`, `Transaction`). `ViewModels/` are shaped like a page or
form, and carry the validation attributes, for example `KycInput` with the PAN format rule. A form never binds straight to
a table class, so a user can't post fields they shouldn't set (over-posting).

**Q8. Why are there repository interfaces?**
Services depend on the interface, so the same service runs on SQL Server or on the in-memory store. That gives the exe a
demo mode without SQL, and lets the tests run each workflow on both (`WorkflowContractTests`).

**Q9. What is dependency injection and where is it set up?**
Classes ask for what they need in their constructor, and the framework supplies it. It's all registered in `Program.cs`. On SQL Server, repositories and services are
created per request (scoped). In demo mode the seven repository interfaces all point at one shared `DemoDataStore`
(a singleton). The clock (`TimeProvider`), password hasher and simulation engine are singletons, and the AI model client
is a typed `HttpClient`.

## 3. ADO.NET and the database

**Q10. Why ADO.NET instead of Entity Framework?**
The brief requires it (R1.2), and it keeps every query visible. I can show exactly which SQL runs, which parameters it
takes and where the transaction starts. See [ADR-008](../decisions/ADR-008-plain-ado-net.md).

**Q11. Walk me through one query.**
Open `Data/UserRepository.cs`. `await using` a `SqlConnection`, create a `SqlCommand` with parameterised SQL, add each
parameter with its `SqlDbType` and size, `ExecuteReaderAsync`, then read columns by name into a model. `await using`
closes the reader, command and connection even if something throws.

**Q12. Where do you use each ADO.NET class?**
- `SqlConnection` and `SqlCommand`: everywhere.
- `SqlDataReader`: all reads. `NextResultAsync` loads a client's whole profile, nine result sets, in one round trip
  (`ClientRepository`).
- `SqlDataAdapter`: fills a `DataTable` for the transaction CSV export (`ReportRepository`).
- `SqlTransaction`: every multi-step change.
- `SqlBulkCopy`: adds new synthetic NAV rows in bulk (`InvestmentRepository`).
- Stored procedures with an `OUTPUT` parameter: the paged search.

**Q13. How do you prevent SQL injection?**
Every value is a parameter; user input is never concatenated into SQL. The one thing that can't be a parameter, the
search's sort column, is chosen from a fixed whitelist inside `usp_SearchClients`, so any other value falls back to the
default.

**Q14. Where do you use transactions, and why?**
Wherever two writes must both happen or neither:
- A section edit and its audit rows (`WorkflowSql.ApplyEditAsync`), so there's never an edit without a log.
- A status change and its history row.
- A buy or redeem: the holding row, the transaction and the realised gain (`InvestmentRepository.ExecuteTradeAsync`).

**Q15. What stops two admins changing the same client's status at once?**
Optimistic concurrency. The update says `UPDATE ... SET Status = @To WHERE ClientId = @Id AND Status = @From`. If
another admin changed it first, no row matches, and the repository raises a `ConcurrencyException`, which the admin sees as
"This application changed while you were looking at it. Reload the page and try again." For trades, the holding row is locked with `UPDLOCK, HOLDLOCK` inside the
transaction, so two redemptions can't both sell the same units.

**Q16. Why is READ_COMMITTED_SNAPSHOT on?**
Readers see the last committed version of a row instead of waiting for writers, so a report never blocks an admin who is
saving a review (`01_CreateDatabase.sql`).

**Q17. How many tables, and why those?**
21, in five groups: security, client profile, onboarding workflow, investments, and the AI log. The ER diagram is in
[DATABASE.md](../DATABASE.md). I changed three things from the brief's suggested list:
- KYC details went into `ClientHolders`, one row per person, because a joint account has several people with a PAN each.
- Orders were merged into `Transactions`, since a simulated order executes immediately.
- The "Demo" prefix was dropped, since everything is demo data.

**Q18. Which constraints does the database enforce itself?**
Primary and foreign keys on every table, plus:
- CHECK constraints on every status and type column, matching `Models/Constants.cs`.
- A filtered unique index so a PAN can be the primary holder on only one account.
- Unique emails.
- Allowed document content types.
- A sequence that allots the UCC (`AIW100001`, …).

So even a bug in C# can't store an invalid status.

**Q19. Where is the connection string, and is that safe?**
In `appsettings.json`: `Server=.\SQLEXPRESS;Database=AIWealthSimulatorDB;Trusted_Connection=True`. It uses Windows
authentication, so there's no password in it. Another server can be set with user secrets or an environment variable
without editing files (R13.9).

**Q20. How do I recreate the database on a new PC?**
Run `SQL Scripts/01` to `05` in SSMS in order, or restore `Database/AIWealthSimulatorDB.bak`. See
[SETUP-SSMS.md](SETUP-SSMS.md).

## 4. Security

**Q21. How are passwords stored?**
Hashed with ASP.NET Core's `PasswordHasher` (PBKDF2 with a random salt and many iterations). The plain password is never
stored or logged, and admins can't see it (R2.3, R7.7).

**Q22. How does login work for two roles?**
Two pages, `/Account/ClientLogin` and `/Account/AdminLogin`. Each accepts only its own role. A wrong role gets the same
"email or password is incorrect" message as a wrong password, so the page doesn't reveal who is an admin. Five failed
attempts lock the account for 15 minutes, and a rate limit per IP address slows guessing further.

**Q23. How do you stop a client from opening admin pages, or another client's data?**
- Admin controllers have `[Authorize(Roles = "Admin")]`, and client areas `[Authorize(Roles = "Client")]`, so hiding a
  menu isn't the only protection (R2.2).
- A client's id always comes from their sign-in cookie, never from the URL or a form. Changing a number in the address
  bar can't show another client's report or document (R10.5, R13.8).
- The AI endpoints (`/AI/*`) answer a wrong role with a plain 403 rather than the access-denied page, because a script
  reads them, not a person.
- There are tests for all of this (`A_client_cannot_open_admin_pages`, `A_client_cannot_download_another_clients_document`,
  `A_client_cannot_touch_another_clients_goal_or_SIP_by_changing_an_id`, `A_client_calling_an_admin_AI_endpoint_gets_403_not_a_page`).

**Q24. What other protections are there?**
- Antiforgery tokens on every form.
- A Content Security Policy with no inline script (charts are configured with data attributes).
- Uploads are checked by their actual file signature ("magic bytes"), not just the extension, and limited to 2 MB.
- File names are cleaned.
- CSV exports guard against formula injection.
- Security headers are on every response.

**Q25. Why no Session?**
Nothing needs server-side session state. Who the user is lives in the encrypted auth cookie, and everything else is in
the database. That avoids a whole class of bugs where session and database disagree.

## 5. Onboarding and the status system

**Q26. What are the 7 steps?**
1. Registration.
2. KYC: client type, date of birth, demo PAN (the UCC is allotted here).
3. Personal details, plus joint holders, NRI details or the guardian, as the type needs.
4. Nominees: add, edit, remove or opt out.
5. Bank.
6. Documents.
7. Review and submit.

**Q27. How do the four client types differ?**
One class, `Services/OnboardingRequirements.cs`, is the requirements matrix: mandatory, optional or not applicable, per
type. For example:
- A minor needs a guardian, no nominee and no PAN of their own.
- A joint account needs 1–2 more adult holders with different PANs.
- An NRI needs overseas details and an NRE/NRO bank account.

The forms, review page, readiness check and admin screen all read the same matrix, so the rules are written once. It's
documented as educational assumptions, not regulation (R9.6, [DESIGN.md §4.1](../DESIGN.md)).

**Q28. Name the statuses and one forbidden move.**
NotStarted, InProgress, SubmittedForVerification, VerificationInProgress, ChangesRequested, Verified, InvestmentReady,
Rejected. Forbidden, for example: InProgress straight to Verified, or anything out of Rejected.
`OnboardingStatusMachine` refuses any move not in its table, and every move writes a history row with who, when and
remarks.

**Q29. Why is "Verified" not enough to invest?**
Verified means an admin has approved the information. InvestmentReady is a separate, deliberate action. It re-runs all
ten readiness checks on the server and records who approved it and why (R4.5, R8.2). If a verified section is later
corrected, the client goes back to VerificationInProgress and investing pauses.

**Q30. What are the readiness checks?**
Registration, KYC, personal details, the type-specific details, the nominee decision, bank details, all mandatory
documents accepted, no open corrections or pending client confirmations, every section verified, and status Verified.
The admin sees each unmet item by name (`Services/ReadinessService.cs`, R8.3–R8.5).

## 6. Admin-assisted onboarding

**Q31. What is admin-assisted onboarding?**
An admin can complete or correct a section for a client who is stuck or made a mistake, for example missing bank
details. It uses the same forms and the same validation as the client, and the same `OnboardingService.EditAsync` code
path, so an admin can't save something a client couldn't.

**Q32. How do you make it safe?**
- A reason is required.
- Old and new values are saved per field in `AdminAssistanceLog`, in the same transaction as the edit.
- The section goes back to *Pending review*, so it can't keep an old "Verified".
- The UI shows a yellow "editing on behalf of" banner, and data is marked "Assisted".
- The admin can ask the client to confirm; the section can't be verified until they do. The client sees the
  before and after values and answers "Yes, this is correct" or "It's wrong", with a comment.
- Assisting never marks anything verified, can't touch the password, and there is no "sign in as the client" (R7.1–R7.11).

**Q33. Can an admin skip a check with an override?**
No. There's no override and no exception path. Mark Investment Ready re-runs the checks on the server; the button being
enabled in the browser proves nothing (R7.9, R7.10, R8.4).

## 7. Investment simulator

**Q34. Where do NAVs come from?**
They're synthetic. Each scheme's daily NAV since 2 January 2023 comes from a fixed formula:
- a random walk with the scheme's own drift and volatility;
- the random numbers come from SHA-256 of the scheme code and date, turned into a normal value with Box–Muller.

So it's identical on every PC, in SQL and in the demo store. The pages label it "Synthetic NAV (not real market data)"
(R11.6). A background service adds any missing days up to today.

**Q35. How is a purchase calculated?**
Units = amount ÷ NAV, rounded to 4 decimals. The holding's units and cost go up by those amounts. It's done in one
transaction with the holding row locked (`Models/Investments.cs`, `TradeMath.Buy`).

**Q36. How do you calculate realised and unrealised profit?**
**Average cost.** On a redemption, the units sold take their share of the holding's cost:
cost = invested × units sold ÷ units held. Realised gain = proceeds − that cost, stored on the transaction.
Unrealised gain = current value − cost of the units still held.

**Q37. What if the client tries to redeem more than they hold?**
It's refused with the maximum they can redeem. If the amount is within one paisa of the whole holding (because the value
shown is rounded), it sells exactly the units held, so no dust is left behind.

**Q38. How do SIPs work without a real clock?**
A SIP plan has an amount, a day of the month and a start date. **Pay due instalments** processes every instalment up to
today at that day's NAV, as a normal purchase marked SIP.

## 8. AI

**Q39. What does the AI do, and what doesn't it do?**
It **explains**: portfolio value, gains, allocation, transactions, SIP maths, terms such as NAV or ELSS. For admins, it
summarises a client's onboarding and, once they can invest, their portfolio value, schemes, P&L, SIPs and latest
transaction. It **never calculates and never decides**. It can't approve anyone, and it has no tool that changes data
(R12.1, R12.5). Mock mode does the same job without the model: it answers from the same tools.

**Q40. How do you stop it inventing numbers?**
- The model gets 12 read-only **tools**, for example `get_portfolio`, `get_transactions`, `scheme_performance`,
  `sip_calculator` and `get_suggestions`. The server computes every figure in C#.
- The model calls the tools and writes the answer. In mock mode, keyword rules (`Services/RulesAssistant.cs`) call the
  same tools and fill the answer in from their outputs, so those figures come from the server too.
- A grounding check then compares every ₹ amount and % in the answer with the tool outputs, and flags any it can't
  trace. It compares sizes, so "a fall of ₹1.93 L" matches a tool's impact of -193126 (R12.3,
  [ADR-002](../decisions/ADR-002-ground-ai-in-simulator-tools.md)).

**Q41. Which AI model, and does it need a key?**
AIWealth Advisor: a Qwen 2.5 model (7B by default) running in a private Ollama instance on `127.0.0.1:11535`, on this
PC. No data leaves the PC and no key is needed. If it isn't running, a deterministic rules engine answers ("Rules
mode"). It recognises the common kinds of question (portfolio value, transactions, onboarding, goals, past returns,
risk, a crash, "What should I invest in?", SIP what-ifs, "What is ...?") and answers from the same read-only tools the model would use. Anything
else gets the portfolio notes and a list of what it can answer. Every answer shows which mode produced it (R1.6, R12.6, [ADR-006](../decisions/ADR-006-private-local-model.md)).

**Q42. Why 7B and not 3B?**
I measured it. On an 80-question evaluation with known correct answers, 7B passed 72.5% and 3B 61.2%. (On the
current 84 questions 7B passes 67.9%; see Q64.) 3B is about three
times faster, so it's the option for a slow PC ([docs/ai-eval](../ai-eval/README.md)).

**Q43. What is the scenario simulator?**
A deterministic SIP calculator in C# (`Services/ScenarioCalculator.cs`). Each month the instalment is added, then the pot
grows by the monthly rate that compounds to the assumed yearly return, (1 + R)^(1/12) − 1. There's an optional yearly
step-up and lump sum. It's labelled as an illustration, not a guarantee or recommendation (R12.4).

**Q44. Can one client's data leak to another through the AI?**
No. The tools are built for one client only: the signed-in client, or, for an admin, the client they opened. They read
nothing else. Every AI call is logged in `AIAnalysisLogs` with the feature, the mode and the tools used.

## 9. Testing

**Q45. How did you test it?**
447 automated xUnit tests, all passing. They fall into five layers:
- Rule tests: status machine, requirements matrix, readiness, trade maths, CSV, the suggestion rules, and (1.3) XIRR,
  the value chart, the health score, the fund perspective, goal cards and the SIP needed for a target.
- Workflow contract tests: each scenario runs on both the in-memory store and a real SQL Server test database.
- A seed test that proves the SQL seed and the demo data are the same world.
- Web tests that drive the real app over HTTP, including antiforgery and access checks.
- AI tests, including mock mode answering each kind of question from the right tool.

The formal list is [TEST-CASES.md](TEST-CASES.md).

**Q46. Is the central workflow tested end to end?**
Yes. `WebAppTests.Register_onboard_review_correct_verify_activate_and_invest` registers a client over HTTP, then:
1. fills in all 7 steps and submits;
2. the admin finds the client, requests a change, and the client corrects it and resubmits;
3. the admin corrects a detail on the client's behalf and asks them to confirm, and the client confirms;
4. the admin verifies and marks the client investment-ready;
5. the client buys a fund and asks the AI assistant, which answers from the portfolio tool (R16.1).

**Q47. How do the SQL tests avoid damaging the real database?**
They create a throwaway database, `AIWealthSimulatorDB_Tests`, run the real scripts into it, and drop it afterwards. If
no SQL Server answers, those tests are skipped instead of failing.

## 10. Limitations and next steps

**Q48. What are the limitations?**
- The NAVs and share prices are synthetic.
- There is one admin workflow without maker-checker: the same admin may assist and verify, although it's recorded.
- Documents are stored in the database, which is fine for a demo but not at scale.
- The local AI needs a reasonably fast PC and still makes mistakes, which is why its answers are grounded and labelled.

**Q49. What would you add next?**
- Maker-checker (a second admin must verify what another assisted).
- Real AMFI NAV history, where its licence allows.
- Email notifications for requested changes.
- Moving documents to file storage.

**Q50. What did you learn?**
To put each rule in one place and test it from both sides. Also that an AI feature is only trustworthy if the numbers
come from code, and that concurrency and audit trails have to be designed in from the start, not added later.

## 11. Stocks and AI suggestions (version 1.2)

**Q51. Why do the stocks share the funds' table instead of having their own?**
Because a stock needs everything a fund already has: a daily synthetic price, holdings, the transaction ledger,
average-cost P&L, stress tests, the NAV top-up at start-up and the check that the SQL seed and the demo data match. So
`MutualFundSchemes` has one new column, `InstrumentType` (`'MutualFund'` or `'Stock'`, with a CHECK and a default), and
all of that works for stocks with no second copy of the code. Where they differ, the code checks `IsStock`: a stock is
ordered in whole shares (amount = shares × today's price), you can't sell more shares than you hold, it can't have a
SIP, and it has its own page. The ER diagram changes by one column (R17.1, `Models/Constants.cs`, `InstrumentTypes`).

**Q52. How is a suggestion worked out?**
By fixed rules in `Services/SuggestionEngine.cs`, starting from the client's risk profile and its model mix (for
Balanced: 50% equity, 10% hybrid, 30% debt, 7% gold, 3% liquid):
- **A fund per asset class:** among the funds whose riskometer the profile allows, the best 3-year return a year (or
  1-year) minus the expense ratio. A lock-in (ELSS) fund is never picked. If none fits, the least risky one is shown
  and flagged.
- **Rebalancing:** any class 5 or more points away from the mix gets a buy or a sell, in rupees, rounded to ₹100.
- **SIP per goal:** the Monte Carlo engine gives the monthly SIP needed for an 80% chance, against the current SIP.
- **Stocks:** for Growth and Aggressive profiles only, up to three companies from sectors not already held, ranked by
  1-year return per unit of volatility, with the whole number of shares that fits the budget.

Each suggestion carries its reason, and the page says "educational, not investment advice" (R17.2).

**Q53. Why doesn't the language model pick the investments?**
Because the AI must never do the calculations or approve anything (R12.1). A model can be persuaded, can misread a
number, and could give two clients different advice for the same facts. Rules give the same answer for the same data
every time, each step can be explained and tested (`SuggestionEngineTests`), and a wrong pick can be traced to a rule.
The model only calls the `get_suggestions` tool and explains what it returns, and the grounding check still flags any
figure it didn't get from the tool. A suggested order goes through the same server checks as any other.

**Q54. Why does a Balanced client get no stock picks?**
Every stock's riskometer is **Very High**, because one company can fall much further than a diversified fund. A
Balanced profile allows funds up to **High**, so no stock fits it. Only Growth and Aggressive allow Very High, and even
then direct shares are capped at 10% and 20% of the portfolio. A Balanced client's equity share comes from the fund
picks instead. They can still buy a stock themselves, but only after ticking the risk acknowledgement, as with any
investment above their profile.

**Q55. What does "rebalancing" mean here?**
Bringing the portfolio back to the model mix for the client's risk profile. Prices move, so over time one asset class
grows past its target and another falls behind. The engine compares today's share of each class with the target, and
for any class 5 or more percentage points off it suggests a buy or a sell of the gap in rupees, rounded to ₹100. For
example, an Aggressive client with all ₹1 L in debt is told to buy ₹80,000 of equity and sell ₹93,000 of debt. The
note gives the net new money needed, or the cash freed, and warns that selling can mean tax and exit loads in real
life. Nothing is sold automatically.

**Q56. How many tools does the AI have now, and how is it tested?**
Twelve read-only tools; the new one is `get_suggestions`. `AdvisorToolboxTests.Every_tool_has_a_valid_object_schema`
checks the list, `SuggestionEngineTests` checks each rule, `MockModeTests` checks that "What should I invest in?",
"Should I rebalance?" and "Which stocks…?" are answered from the suggestions, and a web test opens the Stocks and
suggestions pages and buys shares by quantity.

## 12. The UI redesign (version 1.3)

**Q57. Why build a design system instead of just restyling each page?**
Because the old pages each chose their own colours and spacing, so the same card or button came in several versions.
A design system puts every decision in one place: colours, type sizes, radius, shadows and timings are CSS variables
(tokens) at the top of `wwwroot/css/site.css`, and every component is built from them. Changing a token changes every
page at once, dark mode is just a second set of values for the same tokens, and a new page looks right if it uses the
existing classes. The style guide at `/Home/Design` shows every token and component on one page. The brand colour is
sapphire, not green, so green and red can mean only gain and loss (ADR-011, `docs/DESIGN.md` §15).

**Q58. How does dark mode work when the CSP blocks inline scripts?**
Each colour token has a dark value under `[data-bs-theme="dark"]`, the attribute Bootstrap 5.3 uses for its own dark
mode, so Bootstrap's components and ours switch together. Something has to set that attribute before the page is
drawn, or it flashes white. The usual answer is a few lines of inline script in `<head>`, but our Content Security
Policy is `script-src 'self'`, so inline script won't run. Instead `wwwroot/js/theme.js` is a tiny file loaded in
`<head>`, which the policy allows because it comes from our own site. It reads the saved choice from `localStorage`,
or follows the computer's `prefers-color-scheme`, and sets the attribute. The choice never goes to the server, so no
database change was needed. Charts read their colours from the tokens and redraw when the theme changes.

**Q59. How is XIRR worked out?**
XIRR is the annual return that allows for when each rupee went in or came out. `PortfolioAnalytics.CashFlows` lists
each purchase or SIP as money out (negative) on its date, each redemption as money in, and today's portfolio value as
money in today. XIRR is the rate r at which the present value of all of them is zero: the sum of
amount ÷ (1 + r)^(days since the first flow ÷ 365). `PortfolioAnalytics.Xirr` finds r by bisection: start with −99% and
+1,000%, try the middle, keep the half where the sign changes, and repeat until the gap is tiny. Bisection is slower
than Newton's method but can't overshoot or diverge. There's no XIRR without money both in and out, or with less than
a month of history, because an annualised figure for a few days is misleading. The tests check that ₹1,000 that
becomes ₹1,100 in a year gives 10%, and a web test checks the chart ends at each client's real value.

**Q60. How does the portfolio health score work?**
`PortfolioHealth` runs five fixed checks on the server's own figures: diversification (how many asset classes hold 5%
or more), concentration (the largest holding's share), risk fit (equity against the risk profile's model mix and
usual ceiling), cost (the value-weighted expense ratio of the funds) and goals (each goal's Monte Carlo chance). Each
is Good (2 points), Moderate (1) or Needs attention (0), with fixed thresholds, for example a largest holding of 30% or
less is Good and above 45% Needs attention. Out of 10, 8 or more is Good overall and 5 to 7 Moderate. Every card says
what was found, why it matters and the data behind it, so the client can check the reasoning. The thresholds are
educational assumptions, and the page's "Important limitation" note says the checks are simple rules on synthetic
prices, not investment advice (`PortfolioHealthTests`).

**Q61. The page is called "AI insights". Why doesn't the AI work out the numbers?**
For the same reason as everywhere else (R12.1, ADR-002): a language model can misread or invent a figure, and can give
different answers to the same question. So the health score, XIRR, the value chart, the fund perspective and the goal
figures are all deterministic C# with unit tests, and they are the same every time for the same data. The AI's part is
to explain them in plain words when asked: the Ask AI drawer's answers are framed as What I found / Data behind this /
Important limitation, every tool call is shown, and the grounding check still flags any figure no tool produced. The
"AI" on the page means explainable analysis, not a model making decisions.

**Q62. The redesign added a password reset and an activity log. Why didn't the database change?**
The brief said not to change the database for UI work, and a schema change would mean every existing database had to
be rebuilt, losing its data. So the redesign reuses what is there. The activity log reads the two existing audit
tables, `ClientVerificationHistory` and `AdminActivityLog`, with one `UNION ALL` query and paging. The admin password
reset is recorded as an `AdminActivityLog` row with the existing action `Note`, so the CHECK constraint on that column
didn't need a new value. Theme and hide-amounts choices are kept in the browser.

Version 1.3.1 then gave the admin client list a registration-date filter after all. That needed two new optional
parameters on the `usp_SearchClients` stored procedure, but a stored procedure isn't data: script 04 is all
`CREATE OR ALTER`, so it can be run again on a database that already has clients. At start-up the app asks SQL Server
whether the procedure has the newest change (`SqlProbe.ProceduresAreCurrent`) and, if not, reruns script 04 in the
database its connection string names (`DatabaseSetup.RefreshConfiguredDatabaseAsync`). The tables and their rows are untouched, so an existing database
gets the filter without a rebuild.

**Q63. Why not React, or fonts from Google Fonts?**
The brief rules out a SPA framework, and the existing Razor views, validation, antiforgery and the web tests that read
the HTML would all have had to be rewritten. Bootstrap 5.3 plus one token stylesheet gives the same look. Fonts
and icons from a CDN would need exceptions in the CSP, wouldn't load offline from the exe, and would tell a third
party who is using the app, so Inter and Bootstrap Icons are copied into `wwwroot/lib` with their licences (ADR-011).

**Q64. Did the evaluation ever catch something going wrong?**
Yes. On 7 Oct 2026 the 7B model scored 46 of 84, down from 58 of 80 two weeks before, and goal planning fell to 0 of
12. The report showed why: since the evaluation moved to the seeded demo household, Priya's goals have ids 214 and
215, and the model guessed an id instead of reading it from `get_portfolio`. The tool answered "Unknown goal_id" and
the model asked the client to choose rather than trying again. I didn't change the prompt or the model. I made the
tool forgiving: `project_goal` also finds a goal by words from its name ("retirement" finds "Retire at 55"), and
every rupee figure it returns has a written-out twin, because the model had turned ₹4.28 Cr into ₹42.81 Cr. Each
change has unit tests. The rerun passed 57 of 84 (67.9%), with goal planning at 75%. Both reports are kept, so the
before and after can be compared.


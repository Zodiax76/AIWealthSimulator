# Routes and API

Routes come from two places in the code:

- **Conventional routing** in `Program.cs`: `{controller=Home}/{action=Index}/{id?}`. Most pages use this.
- **Attribute routes**: `AssistController` (`[Route("Admin/Assist/{clientId:int}")]`), the three admin actions of
  `ReportsController` (`[HttpGet("Reports/Admin…")]`), `SearchController` (`[HttpGet("/Search")]`) and
  `HomeController.Status` (`[Route("/Home/Status/{code:int}")]`).

Rules that apply everywhere:

- Every POST needs an antiforgery token: the hidden form field, or the `RequestVerificationToken` header for JSON
  calls. A global `AutoValidateAntiforgeryTokenAttribute` filter checks it.
- "Client" and "Admin" are the two roles (`Roles.Client`, `Roles.Admin`). There are no named policies.
- If you aren't signed in, admin pages send you to `/Account/AdminLogin`, `/AI/*` returns `401`, and everything else
  sends you to `/Account/ClientLogin`. Signed in with the wrong role, you see `/Account/AccessDenied`, except that
  `/AI/*` returns a plain `403`, because a script reads it.
- A client's own id always comes from their cookie (the `aiw:client_id` claim). Routes that name a client id are
  admin-only.
- Many page actions (for example `Admin/Index`, `Investment/Schemes` and the onboarding GET pages) have no HTTP method
  attribute. Under conventional routing they would answer a POST too, but they only read data. The tables list the
  method each one is meant for.

## Pages

### Public

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/` | Anyone | Landing page: a hero with a product preview, Explore / Client login / Admin login, six feature cards, how it works, and the disclaimer. A signed-in admin goes to `/Admin`, a client to `/Client/Dashboard`. |
| GET | `/Home/Privacy` | Anyone | Data handling and the simulator's assumptions |
| GET | `/Home/Design` | Anyone | The style guide (1.3): every colour token, type style and component, in light and dark. Linked from the footer and the user menu. |
| any | `/Home/Error` | Anyone | Error page (the exception handler outside Development), not cached. It shows no technical detail. |
| any | `/Home/Status/{code}` | Anyone | A friendly page for an error status, reached through `UseStatusCodePagesWithReExecute` (for example a 404 for a page that isn't there, or a 403). The response keeps the original status code. Not cached. |
| GET | `/demo/arthya.html` | Anyone | Static Arthya adviser dashboard demo. Its co-pilot calls AIWealth Advisor directly. |

### Account

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/Account/Login?returnUrl=` | Anyone | Redirects to `/Account/ClientLogin` |
| GET, POST | `/Account/ClientLogin?returnUrl=` | Anyone | Client sign-in. The POST is rate limited (`login`). |
| GET, POST | `/Account/AdminLogin?returnUrl=` | Anyone | Admin sign-in. The POST is rate limited (`login`). |
| GET, POST | `/Account/Register` | Anyone | Onboarding step 1: create a client account, then go to `/Onboarding/Kyc`. The POST is rate limited (`login`). |
| POST | `/Account/Logout` | Signed in | Sign out |
| GET | `/Account/AccessDenied` | Anyone | Shown for the wrong role |
| GET | `/Account/ForgotPassword` | Anyone | Explains that the simulator sends no email, gives the demo accounts' passwords, and tells a real client to ask operations to reset the password (`POST /Admin/ResetPassword`). Linked from the sign-in page. |
| GET | `/Account/Profile` | Signed in (either role) | Profile and settings: account details (and, for a client, UCC, status and risk profile), the change-password form, and appearance (theme) and privacy (hide amounts by default) choices, which are kept in the browser |
| POST | `/Account/ChangePassword` | Signed in (either role) | Change your own password. Fields `CurrentPassword`, `NewPassword` (8+ characters with a letter and a number), `ConfirmNewPassword`, with no prefix. A wrong current password, or a new one the same as the old, shows the profile page again with the error; success redirects to `/Account/Profile` with a toast. Rate limited (`login`). |

### Client onboarding (`OnboardingController`)

Form fields use a prefix: `Input.` for the main form, `Holder.` for a joint holder or guardian, and `Nri.` for NRE/NRO
details.

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/Onboarding` | Client | Opens the first step that still needs something, or the review page |
| GET, POST | `/Onboarding/Kyc` | Client | Step 2: client type, holding mode, name, date of birth, gender, demo PAN |
| GET, POST | `/Onboarding/Personal` | Client | Step 3: personal details and address |
| POST | `/Onboarding/SaveHolder` | Client | Step 3: add or change a joint holder or the guardian |
| POST | `/Onboarding/RemoveHolder` | Client | Step 3: remove a joint holder or the guardian (`role`) |
| POST | `/Onboarding/Nri` | Client | Step 3: NRE/NRO details |
| GET | `/Onboarding/Nominees?edit=` | Client | Step 4: nominee list and form |
| POST | `/Onboarding/SaveNominee` | Client | Step 4: add or change a nominee |
| POST | `/Onboarding/RemoveNominee` | Client | Step 4: remove a nominee (`id`) |
| POST | `/Onboarding/OptOut` | Client | Step 4: record the choice not to nominate |
| GET, POST | `/Onboarding/Bank` | Client | Step 5: demo bank account (only the last 4 digits are kept) |
| GET | `/Onboarding/Documents` | Client | Step 6: required documents and their review status |
| POST | `/Onboarding/Upload` | Client | Step 6: upload a document (`documentType`, `file`; PDF, JPG or PNG, up to 2 MB) |
| GET | `/Onboarding/Document/{id}` | Client | Download one of the client's own documents |
| GET | `/Onboarding/Review` | Client | Step 7: every section, the readiness checklist and history |
| POST | `/Onboarding/Submit` | Client | Step 7: submit, or resubmit after corrections |
| POST | `/Onboarding/Respond` | Client | Confirm or dispute a change operations made (`batchId`, `confirmed`, `comment`) |

A client can edit only while the status is `NotStarted`, `InProgress` or `ChangesRequested`. `OnboardingService`
enforces this on every POST.

### Client dashboard, investment and reports

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/Client/Dashboard` | Client | Onboarding status, steps, history, changes to confirm and next action. Once investing is open: a greeting, current value, invested, total returns and XIRR, the portfolio value chart (`1M`, `6M`, `1Y`, `3Y`, `Max`, only for periods the history covers), allocation, an AI insight card, recent transactions, upcoming SIP instalments and top holdings; onboarding becomes a one-line strip. The assistant is in the Ask AI drawer. |
| GET | `/Investment/Insights` | Client | AI insights (1.3): the portfolio health score from five fixed checks (diversification, concentration, risk fit, cost, goals), each as What we found / Why it matters / Data behind this; your mix against the model mix; what moved your returns (contributors and detractors); performance. 404 if the client has no portfolio record. |
| GET | `/Investment/Suggestions` | Client | AI suggestions, worked out by `SuggestionEngine`'s fixed rules: a fund for each asset class of the model mix, rebalancing buys and sells in rupees, the SIP each goal needs for an 80% chance, and stock picks with share counts (Growth and Aggressive only). Each line links to a pre-filled order |
| GET | `/Investment/Schemes?q=&assetClass=&risk=&house=&sort=` | Client | Explore funds (funds only): result cards with NAV, 1-year and 3-year returns, riskometer, expense ratio, suitability and amount held, and a compare tray. `q` searches name, category, fund house, code and asset class; `assetClass`, `risk` (riskometer) and `house` (fund house) match exactly; `sort` is `return1y` (the default), `return3y`, `expense` (lowest cost), `risk` (lowest risk) or `name`. All optional, so a search can be bookmarked. "Nothing matches" when the filters find nothing |
| GET | `/Investment/Stocks?q=&category=&sort=` | Client | The 15 synthetic companies, as cards with sector, share price, 1-year and 3-year returns, volatility and the value held. `category` is the sector; `sort` is `return1y`, `return3y` or `name` |
| GET | `/Investment/Scheme/{id}?range=` | Client | One scheme or stock: price chart (`1M`, `6M`, `1Y`, `3Y`, `Max`), returns, key facts, holding, a Compare link, and the "AI perspective" (`FundPerspective`: performance, risk and cost against its peers in the catalogue, what it is, fit for your profile, limitations) with an "Ask the AI to explain" button. A stock shows the share price and volatility, and has no SIP button |
| GET | `/Investment/Compare?ids=&ids=&range=` | Client | Compare (1.3): two or three funds or stocks, each line rebased to 100 over `range` (`1M`, `6M`, `1Y` (default), `3Y` or `Max`), and a facts table (type, category, fund house, riskometer, NAV, 1-month to 3-year returns, volatility, expense ratio, minimum, exit load, amount held). Ids that aren't numbers or aren't in the catalogue are ignored, and only the first three count. With fewer than two it asks you to pick at least two |
| GET | `/Investment/Trade?schemeId=&type=&amount=&quantity=` | Client | Buy or redeem form (`Purchase` or `Redemption`). For a stock it asks for a number of shares. `amount` (funds) and `quantity` (stocks) only prefill the form, capped at ₹1 crore and 10 lakh shares; the suggestions page uses them |
| POST | `/Investment/Trade` | Client | Simulated buy or redemption at today's NAV. For a stock, `Quantity` whole shares at today's price; selling more than you hold is refused |
| GET | `/Investment/Holdings` | Client | Holdings (shares for a stock) with average cost, allocation and profit or loss, plus XIRR, today's change, the value chart and an actions menu per row (view, buy more, redeem or sell, compare) |
| GET | `/Investment/Transactions?from=&to=&type=&page=` | Client | Transaction history with filters, 25 a page. `page` starts at 1 and is clamped to the pages there are. An empty state when nothing matches |
| GET | `/Investment/Sip` | Client | SIP plans and the new-SIP form |
| POST | `/Investment/CreateSip` | Client | Set up a SIP (fields use the `Input.` prefix). Funds only: a SIP for a stock is refused |
| POST | `/Investment/SipStatus` | Client | Pause, restart or cancel a SIP (`id`, `status` = `Active`, `Paused` or `Cancelled`) |
| POST | `/Investment/RunSip` | Client | Pay every instalment due up to today, each at its own day's NAV |
| GET, POST | `/Investment/RiskProfile` | Client | Risk questionnaire |
| GET | `/Investment/Goals?edit=` | Client | Goal cards (type and icon read from the name, target today and in the target year, progress, chance, the SIP for an 80% chance) and the form with presets |
| POST | `/Investment/SaveGoal` | Client | Add or change a goal |
| POST | `/Investment/DeleteGoal/{id}` | Client | Delete a goal. An id that isn't one of the client's own goals gives "Goal not found." |
| GET | `/Investment/Planner/{id}?extraSip=&haircut=&model=` | Client | Monte Carlo goal planner with what-ifs. It can be bookmarked. |
| GET | `/Investment/StressTest` | Client | All four stress scenarios on the current holdings |
| GET | `/Investment/Calculator?MonthlySip=&Years=&AnnualReturnPercent=&StepUpPercent=&LumpSum=&TargetAmount=` | Client | Deterministic SIP calculator with an assumed return. With `TargetAmount` it also shows the monthly SIP needed to reach it and the year the current plan first reaches it. With JavaScript it updates as you type, from `CalculatorData` |
| GET | `/Investment/CalculatorData?` (same parameters) | Client | The same calculation as JSON (1.3), for the live calculator. See [below](#get-investmentcalculatordata) |
| GET | `/Reports?report=&from=&to=&type=` | Client | The client's own reports: `profile`, `onboarding`, `verification`, `investments`, `holdings`, `transactions`, `sip` |
| GET | `/Reports/Export?report=&from=&to=&type=` | Client | CSV of `transactions`, `holdings`, `verification`, `onboarding` or `sip` (404 for the others) |

Investing, SIPs and trades are refused unless the status is `InvestmentReady` and a risk profile exists.

### Admin

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/Admin` | Admin | Dashboard: counts, who is waiting for review or needs help, the onboarding funnel, client types, verification status, registrations by month, portfolio statistics and the last 8 activity events |
| GET | `/Admin/Activity?clientId=&kind=&from=&to=&views=&page=` | Admin | Activity log (1.3): workflow events (`ClientVerificationHistory`) and admin actions (`AdminActivityLog`) across all clients, newest first, 25 a page. `kind` is `status`, `review`, `assist`, `note`, `report` or `view`; `from` and `to` are India dates; record views are left out unless `views=true` or `kind=view`. A client is redirected away |
| GET | `/Admin/Clients?Q=&Type=&Status=&From=&To=&Sort=&Dir=&Page=` | Admin | Client search. `Status` is an onboarding status, or `AwaitingReview` for submitted or in review (what the sidebar badge and the dashboard count). `From` and `To` (`yyyy-MM-dd`, India dates, both ends included) filter by registration date; a date at either end of the calendar sets no limit. The filters are in the query string, so a search can be bookmarked; sort and page links keep them. A submitted application shows how many days it has waited. Each row also links to the next decision for its status: Request corrections and Verify while in review, Mark ready once verified. They open `/Admin/Client/{id}` (the onboarding tab, or the Actions panel at `#actions`), where the server's checks decide. |
| GET | `/Admin/Client/{id}?tab=&section=` | Admin | Client detail. Tabs: `overview`, `onboarding`, `history`, `assistance`, `activity`, `portfolio`, `ai`. A rejected or returned application opens with a panel saying why (the decision, the sections that failed review, the documents turned down). On the onboarding tab, `section` (a section code such as `Bank`) shows that section on its own; an unknown code, or a section that doesn't apply to this client, shows them all. A section review comes back to its own section. Opening it is logged. |
| GET | `/Admin/Document?clientId=&id=` | Admin | Download a client's document. Logged. |
| POST | `/Admin/StartReview` | Admin | Take a submitted application into review (`id`) |
| POST | `/Admin/ReviewSection` | Admin | Verify a section or mark it as needing changes (`id`, `section`, `decision` = `verify` or other, `remarks`) |
| POST | `/Admin/ReviewDocument` | Admin | Accept or reject a document (`id`, `documentId`, `decision` = `accept` or other, `remarks`) |
| POST | `/Admin/RequestChanges` | Admin | Send the application back to the client (`id`, `remarks`) |
| POST | `/Admin/ResumeReview` | Admin | Carry on reviewing after operations fixed the changes itself (`id`) |
| POST | `/Admin/Verify` | Admin | Verify the client (`id`, `remarks`) |
| POST | `/Admin/MarkReady` | Admin | Mark investment-ready after re-running the readiness check (`id`, `notes` of 5+ characters) |
| POST | `/Admin/Reject` | Admin | Reject the application (`id`, `reason` of 10+ characters) |
| POST | `/Admin/AddNote` | Admin | Add a note to the activity log (`id`, `note`) |
| POST | `/Admin/ResetPassword` | Admin | Reset a client's forgotten password (`id`), after a confirm dialog. The client page then shows a one-time temporary password once (never stored in clear, never shown again), and the reset is logged as a note on the client's activity. Admin logins can't be reset here |
| GET | `/Reports/Admin` | Admin | Admin reports: AUM by asset class, onboarding funnel, clients by type and status, top schemes |
| GET | `/Reports/Admin/{clientId}?report=&from=&to=&type=` | Admin | Any client's reports, with the same report keys as `/Reports` |
| GET | `/Reports/Admin/{clientId}/Export?report=&from=&to=&type=` | Admin | CSV export for any client. Logged as `ExportedReport`. |

### Assist Client (`AssistController`, base `/Admin/Assist/{clientId}`)

The admin fills in or corrects a client's details with the client's own pages and the same `OnboardingService`
methods. Every POST needs `Assist.Reason` (5 to 500 characters, shown to the client and logged) and can set
`Assist.RequireClientConfirmation`. Every route has an explicit `[HttpGet]` or `[HttpPost]` template.

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/Admin/Assist/{clientId}` | Admin | Redirects to the KYC step |
| GET, POST | `/Admin/Assist/{clientId}/Registration` | Admin | Name and mobile (`fullName`, `mobile`). The email is the login and can't be changed here. |
| GET, POST | `/Admin/Assist/{clientId}/Kyc` | Admin | Step 2 |
| GET, POST | `/Admin/Assist/{clientId}/Personal` | Admin | Step 3 |
| POST | `/Admin/Assist/{clientId}/SaveHolder` | Admin | Step 3: joint holder or guardian |
| POST | `/Admin/Assist/{clientId}/RemoveHolder` | Admin | Step 3: remove a joint holder or guardian (`role`) |
| POST | `/Admin/Assist/{clientId}/Nri` | Admin | Step 3: NRE/NRO details |
| GET | `/Admin/Assist/{clientId}/Nominees?edit=` | Admin | Step 4 |
| POST | `/Admin/Assist/{clientId}/SaveNominee` | Admin | Step 4: add or change a nominee |
| POST | `/Admin/Assist/{clientId}/RemoveNominee` | Admin | Step 4: remove a nominee (`id`) |
| POST | `/Admin/Assist/{clientId}/OptOut` | Admin | Step 4: record no nomination |
| GET, POST | `/Admin/Assist/{clientId}/Bank` | Admin | Step 5 |
| GET | `/Admin/Assist/{clientId}/Documents` | Admin | Step 6 |
| POST | `/Admin/Assist/{clientId}/Upload` | Admin | Step 6: upload a document for the client |

A successful save goes back to `/Admin/Client/{clientId}?tab=onboarding`. There is no Assist route to verify, to see a
password or to sign in as the client.

### AI JSON endpoints (`AIController`)

The whole controller is `[Authorize]` and rate limited by the `ai` policy (12 calls a minute per user).

| Method | Route | Who | Purpose |
|---|---|---|---|
| POST | `/AI/Insights` | Client | The three to five most important observations on the client's portfolio and goals |
| POST | `/AI/Ask` | Client | Answer a question in the co-pilot chat |
| POST | `/AI/ClientSummary/{id}` | Admin | A read-only summary of one client's onboarding and, once they can invest, their investments |

### Search (`SearchController`)

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/Search?q=` | Signed in (either role) | The Ctrl+K search (1.3). JSON, see [below](#get-search). A signed-out request is sent to the sign-in page. |

### Health

| Method | Route | Who | Purpose |
|---|---|---|---|
| GET | `/health` | Anyone | Liveness (`MapHealthChecks`) |
| GET | `/health/details` | Anyone | Data mode and local AI status, read by the launcher. It holds no client data. |

`/health/details` returns:

```json
{ "status": "healthy", "dataMode": "demo", "localAi": { "available": true, "model": "aiwealth-advisor:7b", "url": "http://127.0.0.1:11535" } }
```

`dataMode` is `"demo"` or `"sql"`. `available` is false when `LocalAi:Enabled` is false or the model isn't installed.

## AI JSON API

Property names are camelCase (MVC's default JSON settings). Tool inputs and outputs inside `toolCalls` are JSON
strings with snake_case names.

### `POST /AI/Insights`

No body. Returns an `AdvisorReply`. With the local model, the service asks it `AIService.InsightsQuestion` and the model
uses its tools. In mock mode the reply is the `RuleBasedInsights` bullet list.

### `POST /AI/Ask`

The body binds to `AskRequest`:

```json
{
  "question": "What SIP gets Retire at 55 to 80%?",
  "history": [
    { "role": "user", "text": "Am I on track?" },
    { "role": "assistant", "text": "..." }
  ]
}
```

| Field | Type | Rules |
|---|---|---|
| `question` | string | Required, 2 to 1,000 characters (`[Required, StringLength(1000, MinimumLength = 2)]`). Trimmed. |
| `history` | `ChatTurn[]` (`role`, `text`) | Optional, at most 20 turns (`[MaxLength(20)]`). `ChatHistory.Sanitize` drops roles other than `user` and `assistant` and blank turns, cuts each turn to 4,000 characters, keeps the last 12, and drops the oldest until the total is 16,000 characters or fewer. |

The body limit is 64 KB (`RequestSizeLimit`). The browser sends at most the last 12 turns.

In mock mode (`source` `"rules"`), `RulesAssistant` works out the kind of question from its words and calls the same
read-only tools the model would: portfolio value and gains, transactions, onboarding, goals (only the goal named, if
one is), past returns, risk, a market crash, a SIP what-if with a return (`sip_calculator`) or without one
(`simulate_sip`), "What is ...?" (`lookup_knowledge`), and "What should I invest in?", "Should I rebalance?",
"Which stocks…?" or anything with "suggest" or "recommend" (`get_suggestions`). The answer is written from the tool outputs, and
`toolCalls` and `unverifiedFigures` are filled in as for the model. A question it can't place gets the
`RuleBasedInsights` notes and a list of what mock mode can answer, with no tool calls.

### `POST /AI/ClientSummary/{id}`

No body. `id` is the client id. Returns an `AdvisorReply` whose `text` is a short list of lines starting with `- `.
The facts come from `RuleBasedInsights.SummariseOnboarding`: status and progress, incomplete sections, requested changes
and their remarks, changes waiting for the client, readiness and the last activity. Once the client is
investment-ready or has any transactions, `SummariseInvestments` adds portfolio value, schemes, amount invested, P&L,
the largest holding, active SIPs and the latest transaction. In mock mode those lines are the `text`. The model gets
no tools. The facts it rewrote are in `toolCalls` as one record named `get_onboarding_record`.

### Response: `AdvisorReply`

```csharp
public record AdvisorReply(string Text, string Source, IReadOnlyList<ToolCallRecord> ToolCalls, string? Model = null, IReadOnlyList<string>? UnverifiedFigures = null);
public record ToolCallRecord(string Name, string Input, string Output, bool IsError);
```

```json
{
  "text": "Your retirement goal has a 58.5% chance of being reached by 2044. For an 80% chance you would need ₹46,000 a month.",
  "source": "local",
  "toolCalls": [
    {
      "name": "project_goal",
      "input": "{\"goal_id\":1}",
      "output": "{\"goal\":\"Retire at 55\",\"probability_percent\":58.5,\"target_confidence_percent\":80,\"required_monthly_sip_for80_percent\":46000,...}",
      "isError": false
    }
  ],
  "model": "aiwealth-advisor:7b",
  "unverifiedFigures": []
}
```

| Field | Meaning |
|---|---|
| `text` | The answer. The browser escapes it, then applies minimal Markdown. |
| `source` | `"local"` when AIWealth Advisor answered. `"rules"` for mock mode: the AI is switched off, not configured, or not running. |
| `toolCalls` | Every tool the model called (or, in mock mode, `RulesAssistant`), in order, with its input, output and whether it failed. A failed call's output is `{"error": "..."}`. Empty for the mock-mode notes (unless the model failed part-way) and for a mock-mode admin summary. |
| `model` | The model name when `source` is `"local"`, otherwise `null` |
| `unverifiedFigures` | Each ₹ amount or percentage in `text` that doesn't match a tool output or the question. The chat shows them as "Check these figures". `null` for a mock-mode admin summary. |

### Errors

| Status | When | Body |
|---|---|---|
| `400` | `Ask` with a missing or invalid body | `{ "error": "Ask a question of up to 1,000 characters." }` |
| `401` | Not signed in | none |
| `403` | Signed in with the wrong role, for example a client calling `ClientSummary` | none |
| `404` | `ClientSummary` for an unknown client | `{ "error": "Client not found." }` |
| `413` | `Ask` body over 64 KB | `{ "error": "That conversation is too long. Start a new one." }` when the app sees it; the server may reject a larger body before that |
| `429` | More than 12 AI calls in a minute | none |

### Tools offered to the model

`AdvisorToolbox.Definitions` has 12 tools. Every tool only reads data. The limits in the "Input" column are checked by the toolbox;
a value outside them comes back to the model as an error.

| Tool | Input | Purpose |
|---|---|---|
| `get_portfolio` | none | Value, invested amount, unrealised and realised gain, holdings with each scheme's return and share of total gain, allocation, SIP plans, risk profile, onboarding status, goals with `goal_id`, model allocation for the profile |
| `get_transactions` | `type` (`Purchase`, `SIP` or `Redemption`), `limit` (1 to 50, default 15) | The simulated transactions, newest first, with total bought, total redeemed and realised gain |
| `scheme_performance` | `fund` (name or scheme code; leave out for every scheme held) | 1-month, 6-month, 1-year and 3-year (a year) returns from the synthetic NAV history |
| `get_onboarding_status` | none | Status, percent complete, next action, and each section's missing items, review status, admin remarks and whether it awaits the client's confirmation |
| `sip_calculator` | `monthly_sip` (100 to 1 crore), `years` (1 to 40), `annual_return_percent` (-10 to 30), `annual_step_up_percent` (0 to 25), `lump_sum` (0 to 10 crore) | The deterministic SIP calculator with an assumed return: total invested, final value, gain, year by year |
| `project_goal` | `goal_id` (required), `extra_monthly_sip` (0 to 10 lakh), `return_haircut_percent` (0 to 6), `use_model_allocation` | Monte Carlo (2,000 paths) for a saved goal: chance of success, inflated target, p10, median and p90 corpus, and the monthly SIP for an 80% chance |
| `simulate_sip` | `years` (1 to 40, required), `monthly_sip`, `lump_sum`, `annual_step_up_percent` (0 to 50), `use_model_allocation` | Likely range of the final value (p10, median, p90) for any SIP or lump sum, with the simulator's own return assumptions |
| `stress_test` | `scenario` (required): `EquityCrash`, `RateShock`, `RupeeFall` or `Stagflation` | An instant shock to the current holdings: value before, impact, value after, and impact by asset class |
| `risk_metrics` | none | Expected return, volatility, 1-year 95% value at risk, equity share against the profile's ceiling, largest holding, exposure by category and riskometer, holdings above the profile, data limitations |
| `compare_funds` | `funds` (required): 2 or 3 names or scheme codes | Category, riskometer, expense ratio, NAV, minimum, suitability, amount held and 1-year return, side by side |
| `lookup_knowledge` | `topic` (required) | Approved explanations from `KnowledgeBase`, or the list of topics when nothing matches |
| `get_suggestions` | none | The rule-based suggestions from `SuggestionEngine`, the same as `/Investment/Suggestions`: `risk_profile`, `model_mix`, `fund_picks` (fund, riskometer, expense ratio, 1-year and 3-year returns, `fits_profile`, reason), `rebalance` (`buy` or `sell`, `amount_text`, instrument, reason) and `rebalance_note`, `sip_per_goal` (current SIP, `required_sip_for80_percent`, chance now, top-up fund, advice), `stocks` (ceiling, budget, picks with shares and amount, note) and `disclaimer` |

## Other JSON endpoints (1.3)

Both are GET requests, so they need no antiforgery token. Property names are camelCase.

### `GET /Search`

`q` is the search text, cut to 100 characters. Returns up to 12 `SearchHit` objects, in groups:

```json
[
  { "kind": "Funds", "title": "Flexi Cap Fund - Direct Growth", "sub": "Flexi Cap · NAV ₹… · Very High risk", "url": "/Investment/Scheme/1", "icon": "pie-chart" },
  { "kind": "Pages", "title": "Holdings", "sub": "Go to page", "url": "/Investment/Holdings", "icon": "briefcase" }
]
```

| Role | `kind` values | Notes |
|---|---|---|
| Client | `Funds`, `Stocks`, `Pages` | Up to 8 funds and stocks (funds first) whose name, category, fund house, asset class or code match, then the client pages that match. A client never finds another client. |
| Admin | `Clients`, `Pages` | From 2 characters, up to 6 clients by name, UCC, PAN, email or mobile, through the same search as the client list, each linking to `/Admin/Client/{id}`; then the admin pages that match. An admin isn't offered funds or investing pages. |

A page matches when its title starts with or contains `q`, or one of its keywords does. An empty `q` returns the
role's pages.

### `GET /Investment/CalculatorData`

Client only. The query string binds to `ScenarioInput`, as on the calculator page: `MonthlySip` (₹100 to ₹1 crore),
`Years` (1 to 40), `AnnualReturnPercent` (-10 to 30), `StepUpPercent` (0 to 25), `LumpSum` (0 to ₹10 crore) and an
optional `TargetAmount` (up to ₹100 crore). It runs the same `ScenarioCalculator.Calculate` as the page:

For `?MonthlySip=10000&Years=15&AnnualReturnPercent=12&TargetAmount=10000000` (one year shown of the 15):

```json
{
  "totalInvested": 1800000, "finalValue": 4759313.99, "gain": 2959313.99,
  "requiredSip": 21100, "targetReachedInYear": null, "principalPercent": 37.8, "monthlyRatePercent": 0.9489,
  "years": [ { "year": 1, "monthlySip": 10000, "invested": 120000, "value": 127664.98, "gain": 7664.98 } ]
}
```

`requiredSip` is the monthly SIP, rounded up to ₹100, that
reaches `TargetAmount` with the same return, step-up and lump sum (0 if the lump sum alone gets there, `null` without
a target). `targetReachedInYear` is the first year the current plan reaches the target, or `null`. An input out of
range gives `400` with `{ "errors": ["Enter a monthly SIP between ₹100 and ₹1 crore."] }`.

## Local AI endpoint

AIWealth Advisor is a private Ollama instance at `http://127.0.0.1:11535`, separate from any other Ollama on the PC.
The app calls:

- `POST /api/chat` with `stream: false`, the tools, and `options` (`temperature`, `num_ctx`);
- `GET /api/tags` to check that the configured model is installed (3-second timeout).

Settings are in the `LocalAi` section of `appsettings.json`: `Enabled`, `BaseUrl`, `Model`, `MaxToolRounds`,
`TimeoutSeconds`, `Temperature`, `ContextTokens` and `KeepAlive`. See [LocalAI/README.md](../LocalAI/README.md).

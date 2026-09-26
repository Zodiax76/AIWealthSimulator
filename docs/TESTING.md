# Testing

```powershell
dotnet test Tests\AIWealthSimulator.Tests
```

There are 257 tests. They need no database, network or running AI, and take about 10 seconds. The AI's answer quality is measured separately by the evaluation in `Tests/AIWealthSimulator.Eval` (see [ai-eval/README.md](ai-eval/README.md)).

## How the code was built

The engine, services and local-AI client were written test first: a stub throwing `NotImplementedException`, then a failing test, then the implementation. The controllers and views were written first and then covered by the in-process web tests below.

## What is covered

| File | Covers |
|---|---|
| `SimulationServiceTests` | Zero-volatility result matches the closed-form future value. Inflated target. Certain or impossible goals. Determinism. A bigger SIP never lowers the probability. Percentile ordering and quartiles. Step-up contributions. Required SIP is the smallest passing ₹500 step. Diversified volatility. Stress shocks. Unknown scenarios rejected |
| `GoalPlannerTests` | Mapping a goal and what-if to simulator input. Minimum horizon. Model mixes add to 100% and equity rises with risk |
| `RiskProfilerTests` | Every band boundary, invalid scores, suitability ceilings, unknown levels |
| `ReadinessServiceTests` | Weights, partial KYC credit, nominee share rule, next-action messages, ready-to-invest rule |
| `PortfolioAllocationTests` | Grouping, ordering, largest-remainder rounding to 100% |
| `InrTests` | Lakh/crore grouping, rounding, negatives, L/Cr short forms |
| `AuthenticationServiceTests` | Hashing, email normalisation and duplicates, generic sign-in error, disabled accounts, rehashing, claims |
| `OnboardingServiceTests` | Age limit, trimming, PAN upper-casing and holder type, duplicate PAN, last-4 storage, nominee share, risk scoring, missing-step messages, locking after submit, review rules, approval unlocking investing |
| `PortfolioServiceTests` | Readiness gate, fund minimums, risk acknowledgement, units at NAV, redemption limit, database rule errors, goal plans on current and model mixes, empty portfolios, cross-client isolation, past target years |
| `AdvisorTests` | Tool schemas. `project_goal` returns exactly the simulator's numbers. Tool errors go back to the model instead of throwing. Audit trail. Rules-engine insights. AI switched off |
| `LocalAiTests` | **Ollama client:** request format (private address, model options, tool schemas, tool results), native and text-format tool calls, length cut-offs, missing model, connection failure, availability. **Co-pilot loop:** system prompt first, tools run and results sent back, unverified figures flagged, cut-off replies never run tools, round limit, empty answers, rules fallback when the model is down. **Grounding check:** ₹, lakh, crore and % matching with rounding, and years and counts ignored. **Knowledge base:** search accuracy and completeness. **New tools:** `simulate_sip`, `risk_metrics`, `compare_funds`, `lookup_knowledge`, readable `_text` fields |
| `UiTests` | Status tones and labels, probability bands, asset colours |
| `ReviewFixTests` | Regressions from the first code review: chat history limits, fallback when the local AI can't be reached, range checks on tool inputs, redeeming everything without leftover units, redemptions under ₹100, dropdown values checked on the form, a review that lost a race, 18+ on the birthday and across leap years in Indian time, full transaction history |
| `DemoDataTests` | **Data mode:** explicit `Sql`/`Demo`, `Auto` probing, unknown modes rejected, an unreachable SQL Server reported quickly without throwing. **Built-in demo data:** the seed logins, Priya's portfolio and goals, Rahul and Anita's onboarding states, the ten funds, purchases and whole redemptions, unique PANs, parallel registrations, admin search and reports |
| `LauncherTests` | Command-line parsing and errors, finding the server and the local AI, the AI's own port, model folder and allowed origins, and the server bound to `127.0.0.1` with local-only hosting |
| `WebAppTests` | The real app in-process: `/health/details`, the demo-data banner, sign-in over plain http with local-only hosting, security headers, the dashboard demo's narrower policy, auth redirects, demo sign-in and dashboard, generic login error, antiforgery rejection, planner SVG and what-ifs, stress page, AI JSON endpoint, role isolation, admin search and reports, risk acknowledgement over HTTP, no skipping onboarding steps by POST, per-user AI rate limit, oversized AI requests refused, a disabled account signed out on its next request, and the full **register → 5 steps → submit → admin approves → first purchase** journey |

## Test doubles

- `Tests/Fakes.cs` has `InMemoryDb`, a single in-memory store that implements all five repository interfaces and mirrors the SQL rules the tests depend on: unique email and PAN, average-cost redemption and business-rule errors. `FixedClock` pins time to 25 Sep 2026.
- `ScriptedChatModel` (in `LocalAiTests.cs`) replays scripted model replies and records what it was sent. `FakeHttp` stands in for Ollama's HTTP API.
- `AppFactory` (in `WebAppTests.cs`) hosts `Program` with those fakes, and a chat model that behaves as if AIWealth Advisor is stopped, so tests never call a real model.

## What the tests don't cover

- The SQL scripts and Dapper SQL against a real SQL Server. Run the scripts and click through the demo logins to check them.
- Answer quality of the real local model. That's what the evaluation measures (80 questions, run with `LocalAI\run-eval.ps1`).
- The launcher's process handling (starting, health waits, job-object clean-up, `--stop`). It was checked by hand against the published exe; see the 0.3.0 notes in the changelog.
- Browser rendering and JavaScript (`site.js`, and the dashboard's local-AI adapter). The dashboard script is syntax-checked but not run by a test.

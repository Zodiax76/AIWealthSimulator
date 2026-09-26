# Changelog

## [0.3.0] - 2026-09-26

### Added
- **`AIWealthSimulator.exe`, a double-click launcher** like NetSentry's (ADR-007). It starts AIWealth Advisor and the server, checks both, prints the data mode and AI status, and opens the browser. A Windows job object stops everything it started when its window closes, even after a crash; anything already running is reused and left alone. It also has `--status`, `--stop`, `--port` and `--no-browser`. It's self-contained, so no .NET install is needed.
- `build-exe.ps1` runs the tests and builds `dist\AIWealthSimulator.exe` (11 MB) and `dist\server\` (125 MB).
- **Built-in demo data when SQL Server isn't available.** `Data:Mode` is `Auto` (default: tries SQL Server for 3 s), `Sql` or `Demo`. `DemoDataStore` holds the same seed as `03_SeedDemoData.sql` and applies the same rules. Every page shows a banner in demo mode.
- `GET /health/details` reports the data mode and whether the local AI is available.
- `Hosting:LocalOnly` for serving over plain http on `127.0.0.1` (set by the launcher).

### Checked by hand
- The published exe: `--status`; a start that reuses a running AI; demo sign-in over http; killing the launcher stops the server it started and leaves the AI running.

## [0.2.0] - 2026-09-26

### Changed
- **Claude is replaced by AIWealth Advisor, a private local AI** (ADR-006). It is an Ollama instance of its own in `LocalAI/`, with its own engine copy, port 11535, model folder and models (`aiwealth-advisor:3b` and `aiwealth-advisor:7b`, built on Qwen 2.5). It's separate from any other Ollama on the PC. The Anthropic SDK is removed, and no data leaves the PC.
- Demo goals are resized so the demo shows both an at-risk goal (retirement, about 58%) and an on-track goal (education, about 98%).

### Added
- Four new co-pilot tools covering more of the AI roadmap: `simulate_sip` (any SIP or lump-sum what-if), `risk_metrics` (volatility, value at risk, concentration, category and riskometer exposure), `compare_funds`, and `lookup_knowledge` (19 approved explanations).
- A grounding check: every ₹ amount and % in an AI answer is traced to a tool result, and the chat shows anything untraceable as "Check these figures".
- Recovery of tool calls that small models write as text, and readable `_text` and `_meaning` fields in tool outputs.
- An 80-question AI evaluation (`Tests/AIWealthSimulator.Eval`, `LocalAI/run-eval.ps1`), reporting to `docs/ai-eval/`.
- A fine-tuning kit: a dataset generator built from the simulator, a Colab notebook, and `install-finetuned.ps1`.
- The Arthya adviser dashboard is served at `/demo/arthya.html` and uses the local AI. The page has a narrower security policy that allows only the local AI's address.
- Setup, start, stop and evaluation scripts for the local AI.

## [0.1.1] - 2026-09-25

Fixes from the first code review. Each has a regression test in `ReviewFixTests` or `WebAppTests`.

### Security
- AI chat history is limited on the server (12 turns, 4,000 characters each, 16,000 in total) and `/AI/Ask` bodies to 64 KB, so a single request can no longer run up a large API bill.
- The AI rate limit is now per user. The limiter runs after authentication and keys on the user id; before, it effectively limited per IP address.
- Disabled accounts are signed out on their next request. The auth cookie is Secure-only outside development. Unknown-email sign-ins take as long as wrong passwords.

### Fixed
- Network failures reaching Claude now fall back to the rules engine instead of returning a 500.
- Out-of-range what-ifs from Claude (such as a 150% return haircut) return a tool error instead of crashing the answer.
- Replies cut off at `max_tokens` are returned with a note, and their tool calls are not run.
- "Redeem everything" no longer fails or leaves unsellable dust for funds with a low NAV. Redemptions below ₹100 are allowed.
- A crafted onboarding POST can no longer skip steps or send dropdown values that the database would reject.
- An admin review that loses a race with another admin no longer leaves onboarding and KYC in conflicting states.
- The 18+ check uses calendar dates in Indian time. It was off by a day around leap years and before 05:30 IST.
- The Transactions page shows up to 100 transactions instead of 10.
- The required-SIP search is memoised. Charts for goals whose target year has passed start at the current year.

### Docs
- Corrected claims about correlated draws, the fallback on network errors, the per-user limit, CHECK validation and search timing.

## [0.1.0] - 2026-09-25

### Added
- Project structure from the Phase 0 design: 8 controllers, models, view models, 5 Dapper repositories, services, Razor views, SQL scripts and tests.
- Six-step KYC onboarding with a readiness score and an operations review.
- Fund catalogue with SEBI-riskometer suitability checks, and simulated purchase, SIP and redemption.
- Goal planner: 2,000-path Monte Carlo, fan chart, required SIP for 80% confidence, and a what-if lab.
- Stress tests for four market scenarios.
- AI co-pilot on Claude with simulator tools and a visible tool-call trail, plus a rules-based offline mode.
- Back office: client search, application review, AUM, funnel and top-fund reports.
- Security: antiforgery on every POST, CSP and security headers, rate limits on login and AI, and API keys via user-secrets.
- 134 unit and in-process integration tests.
- Documentation: README, architecture, simulation engine, database, routes and API, testing, and five ADRs.

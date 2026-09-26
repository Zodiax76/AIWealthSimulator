# AIWealthSimulator: notes for agents

ASP.NET Core MVC on .NET 10 with Dapper and SQL Server. The AI is AIWealth Advisor, a private local model. Read `docs/ARCHITECTURE.md` and `LocalAI/README.md` first.

## Commands
- Build: `dotnet build AIWealthSimulator.slnx` (TreatWarningsAsErrors is on)
- Test: `dotnet test Tests\AIWealthSimulator.Tests` (no DB or AI needed)
- Local AI: `.\LocalAI\start-ai.ps1`, `.\LocalAI\stop-ai.ps1`, `.\LocalAI\ai.ps1 list`
- AI evaluation: `.\LocalAI\run-eval.ps1` (80 questions; reports in `docs/ai-eval/`)
- Exe: `.\build-exe.ps1` builds `dist\AIWealthSimulator.exe` (launcher) and `dist\server\` (ADR-007)

## Conventions
- Business rules live in `Services/` and return `ServiceResult` with messages written for end users. Controllers only bind, validate and redirect.
- Anything that needs the date takes `TimeProvider`. Never call `DateTime.Now` in services.
- Money is `decimal` and shown with `Inr.Format` / `Inr.Compact`. Simulation maths is `double` inside `SimulationService` only.
- Status strings must match the SQL CHECK constraints. Use the constants in `Models/Constants.cs`.
- Repositories throw `BusinessRuleException` / `DuplicateValueException`, never `SqlException`, to services.
- Schema, seed or data-rule changes: edit `SQL Scripts/02_CreateTables.sql` / `03` / `04`, the model, `Data/DemoDataStore.cs` (built-in demo data) and `Tests/Fakes.cs` (`InMemoryDb`) together.
- New engine or service behaviour is written test first. Keep `SimulationService` deterministic (seeded).
- The AI must get numbers from `AdvisorToolbox` tools (ADR-002). Add a tool rather than putting figures in the prompt. Give money fields a `_text` twin and ambiguous numbers a `_meaning` field, because small models need them.
- Talk to the model only through `IChatModel`. The app uses AIWealth Advisor on port 11535 only, never another Ollama instance on the PC (ADR-006).
- After changing the system prompt, tool outputs or the model, rerun the evaluation and compare reports before keeping the change.
- No inline `<script>` in app pages (the CSP blocks it). Charts are server-rendered SVG. Only `/demo/*` has a relaxed policy.

## Gotchas
- Razor treats a top-level `<text>` element inside a code block as its own tag. Wrap SVG `<text>` in `<g>` inside loops.
- Onboarding forms bind with the `Input.` prefix and admin review with the `Review.` prefix.
- `02_CreateTables.sql` drops every table.
- Don't build `Tests/AIWealthSimulator.Eval` while an evaluation is running: its binaries are in use.
- The AI's allowed browser origins can't include `null`; Ollama refuses to start. That's why the dashboard is served by the web app.
- The launcher builds as `AIWealthSimulator.Launcher` and is renamed `AIWealthSimulator` only when published (behind `_IsPublishing`), so the test project can reference it without an assembly-name clash with the web app. Its publish-only settings (self-contained, single-file, trimmed) must stay behind that condition.
- `AIWealthSimulator.exe --stop` also stops a local AI that `start-ai.ps1` started, because it's the same engine. Don't run it during an evaluation.
- `Hosting:LocalOnly` turns off HSTS, HTTPS redirection and the Secure-only cookie. Only the launcher sets it, and only with a `127.0.0.1` listener.

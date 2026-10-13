# AIWealthSimulator: notes for agents

ASP.NET Core MVC on .NET 10 with plain ADO.NET and SQL Server (`AIWealthSimulatorDB`). The AI is AIWealth Advisor, a
private local model. Read `docs/DESIGN.md`, `docs/ARCHITECTURE.md` and `LocalAI/README.md` first. Every requirement of
the college brief is tracked in `docs/requirements/REQUIREMENTS.md`.

## Commands
- Build: `dotnet build AIWealthSimulator.slnx` (TreatWarningsAsErrors is on)
- Test: `dotnet test AIWealthSimulator.slnx` (SQL tests use a throwaway `AIWealthSimulatorDB_Tests` on `.\SQLEXPRESS` and skip without it)
- Local AI: `.\LocalAI\start-ai.ps1`, `.\LocalAI\stop-ai.ps1`, `.\LocalAI\ai.ps1 list`
- RAG evaluation: `dotnet run --project Tests/AIWealthSimulator.Eval -- --rag [--check] [--generate --model aiwealth-advisor:7b]` (retrieval ablation, dev-tuned floor, cited answers; reports in `docs/ai-eval/rag-*.md`)
- MLP classifier: `..\AIWealthSimulator-env\train-venv\Scripts\python.exe LocalAI\ml\train_risk_mlp.py --runs ..\AIWealthSimulator-env\ai-platform\runs` (or the button on `/AiLab/Training`)
- AI evaluation: `.\LocalAI\run-eval.ps1` (84 questions; reports in `docs/ai-eval/`). Quick check without a model: `dotnet run --project Tests/AIWealthSimulator.Eval -- --check`
- Browser checks (app running on the seed data at `http://127.0.0.1:5098`, Development): `tools/check_ui.py` (the JavaScript behaviour, TC-164 to TC-172 and TC-175) and `tools/check_contrast.py` (WCAG AA text contrast on 65 pages in both themes; `--shots` saves dark screenshots). Both use Playwright with Edge from the venv in `..\AIWealthSimulator-env`
- Exe: `.\build-exe.ps1` builds `dist\AIWealthSimulator.exe`, `dist\server\` and the two macOS packages in `dist-macos\` (ADR-007, ADR-010). `AIWealthSimulator --setup` creates the database (if SQL Server is there) and the AI models

## Conventions
- Business rules live in `Services/` and return `ServiceResult` with messages written for end users. Controllers only bind, validate and redirect.
- Anything that needs the date takes `TimeProvider`. Never call `DateTime.Now` in services. India dates come from `IndiaTime`.
- Money is `decimal` and shown with `Inr.Format` / `Inr.Compact`. Simulation maths is `double` inside `SimulationService` only.
- A change to a stored procedure must also move the check in `SqlProbe.ProceduresAreCurrent` to text only the new version has, so existing databases get script 04 rerun at start-up. Script 04 must stay `CREATE OR ALTER` only, never data.
- Status, type and section strings must match the SQL CHECK constraints. Use the constants in `Models/Constants.cs`.
- All data access is ADO.NET through `Data/Db.cs` helpers: parameters with explicit types, `await using`, `SqlTransaction` for multi-step writes (ADR-008). No EF, no Dapper.
- Repositories throw `BusinessRuleException` / `DuplicateValueException` / `ConcurrencyException`, never `SqlException`, to services.
- Every repository interface has two implementations: the SQL repository and `Data/DemoDataStore.cs`. Schema, seed or data-rule changes go into `SQL Scripts/02`/`03`/`04`, the model, both implementations and `DemoSeeder` together. `WorkflowContractTests` and `SqlSeedTests` catch drift.
- Every onboarding edit, by the client or an admin, goes through `OnboardingService.EditAsync` with an `Editor`. Admin edits need a reason and are audited field by field.
- The client-type rules live only in `OnboardingRequirements`. Readiness lives only in `ReadinessService`; status moves only in `OnboardingStatusMachine`.
- New behaviour is written test first. Keep `SimulationService` deterministic (seeded). NAVs must match `NavGenerator` exactly (SQL truncates, it doesn't round).
- The AI must get numbers from `AdvisorToolbox` tools (ADR-002). Add a tool rather than putting figures in the prompt. Give money fields a `_text` twin and ambiguous numbers a `_meaning` field, because small models need them.
- Stocks are an `InstrumentType` (`InstrumentTypes.Stock`) in the one catalogue, `dbo.MutualFundSchemes`, not a separate table. They reuse NAVHistory, holdings, the ledger, P&L and stress tests. Check `IsStock` where they differ: whole-share orders (`TradeInput.Quantity`), no SIPs, and fund-only lists.
- Suggestions are fixed rules in `Services/SuggestionEngine.cs`, never the model. The model only explains the `get_suggestions` output. Keep every rule explainable, keep the "educational, not investment advice" disclaimer, and let a suggested order go through the same checks as any other order.
- Talk to the model only through `IChatModel`. The app uses AIWealth Advisor on port 11535 only, never another Ollama instance on the PC (ADR-006).
- After changing the system prompt, tool outputs or the model, rerun the evaluation and compare reports before keeping the change.
- Every AI request goes through `IAiPipeline` (Services/Pipeline, ADR-013). Add a new check as an `IAiHook` (or `IToolCallHook`) registered in `Program.cs` in its order; guards fail closed. Never call the model around the pipeline.
- Knowledge answers come only from `KnowledgeBase/` through `Services/Rag` (ADR-012). `GroundedAnswers` is the one definition of the cited-answer prompt, schema and validator: serving, the RAG evaluation and the fine-tuning dataset all use it, so change it there and re-run `Eval --rag`.
- The AI Laboratory shows only stored results of real runs (traces, ingestion runs, imported run folders, evaluation reports). Never put sample or typed-in metrics on its pages.
- Fine-tuning (`LocalAI/train`, `LocalAI/finetune`, the tutor dataset) is built by a second session on the `finetune` branch; coordinate before changing those folders or the project Ollama's settings.
- No inline `<script>` in app pages (the CSP blocks it). Charts are `<canvas data-chart='…'>` drawn by `site.js` (ADR-009); the goal fan chart is server-rendered SVG. Only `/demo/*` has a relaxed policy. That is why the early theme switch is a file, `wwwroot/js/theme.js`, loaded in `<head>`; keep it tiny and put every other behaviour in `site.js`, attached by `data-*` attributes.
- The design system (1.3, ADR-011, `docs/DESIGN.md` §15): every colour, radius, shadow and timing is a token on `:root` in `wwwroot/css/site.css`, with dark values under `:root[data-bs-theme="dark"]`. Use the tokens and the existing classes and partials (`_EmptyState`, `_Stepper`, `_ValueChart`); never hard-code a colour in a view. Check new components on `/Home/Design` in both themes. Green and red (`--good`, `--bad`) mean gain and loss only; the brand is `--accent`.
- Fonts and icons are self-hosted (`wwwroot/lib/inter`, `wwwroot/lib/bootstrap-icons`). Never add a CDN link.
- Success messages go in `TempData["Success"]` and show as toasts; errors stay as inline `alert alert-danger`. New page figures (XIRR, health, perspective, goal cards) are pure static classes with unit tests; the AI only explains them.

## Gotchas
- Edit files as UTF-8 with the Edit/Write tools. Never rewrite a file through Windows PowerShell `Get-Content`/`Set-Content`: it re-encodes it and garbles ₹, →, • and similar (a test now catches the "→" in history labels after that happened to `ViewModels/Ui.cs`).
- The Ask AI drawer (`AiDrawerViewComponent`) renders only for a client whose onboarding is investment-ready. On every other page `site.js` hides `[data-ask-ai]` and `[data-ask-ai-insights]` buttons because there is no `#copilot`, so an Ask AI button can go on any client page without a check of its own.
- The hide-amounts eye masks any text containing "₹" by wrapping it in `<span class="amt">`. Text inside `.no-mask`, inputs, `code` and the search modal is left alone; add `no-mask` where a ₹ must always show.
- Razor treats a top-level `<text>` element inside a code block as its own tag. Wrap SVG `<text>` in `<g>` inside loops.
- Onboarding forms bind with the `Input.` prefix, the assist reason with `Assist.` and admin review with `Review.`.
- `AssistController` reuses `Views/Onboarding/*.cshtml`, so partials those pages use must live in `Views/Shared/`.
- `02_CreateTables.sql` drops every table.
- `sqlcmd` needs `-I` (quoted identifiers on, for the filtered unique indexes) as well as `-C`. SSMS and the app set it automatically.
- go-sqlcmd can't resolve `.\SQLEXPRESS` without the SQL Browser service; use `-S "np:\\.\pipe\MSSQL$SQLEXPRESS\sql\query"`.
- `launchSettings.json` sets the dev port (5153) and overrides `ASPNETCORE_URLS`.
- Stop a running server before building: it locks the binaries.
- Don't build `Tests/AIWealthSimulator.Eval` while an evaluation is running: its binaries are in use.
- The AI's allowed browser origins can't include `null`; Ollama refuses to start. That's why the dashboard is served by the web app.
- The launcher builds as `AIWealthSimulator.Launcher` and is renamed `AIWealthSimulator` only when published (behind `_IsPublishing`), so the test project can reference it without an assembly-name clash with the web app. Its publish-only settings (self-contained, single-file, trimmed) must stay behind that condition.
- `AIWealthSimulator.exe --stop` also stops a local AI that `start-ai.ps1` started, because it's the same engine. Don't run it during an evaluation.
- `Hosting:LocalOnly` turns off HSTS, HTTPS redirection and the Secure-only cookie. Only the launcher sets it, and only with a `127.0.0.1` listener.
- Git commits for this repo use `claude10@greeksoft.co.in`, never `claude20@`.

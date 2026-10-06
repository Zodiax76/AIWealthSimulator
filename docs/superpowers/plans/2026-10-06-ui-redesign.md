# UI redesign (1.3) Implementation Plan

> **For agentic workers:** Use superpowers:executing-plans to work through this plan task by task, inline in one
> session. The owner asked for continuous work with a short message after each feature.

**Goal:** Give AI Wealth Simulator a professional fintech UI (design system, sidebar layout, redesigned pages), plus
four extras (hide amounts, compare, dark mode, Ctrl+K), without changing business rules.

**Architecture:**
- The same MVC app. New pure static helpers (`PortfolioAnalytics`, `PortfolioHealth`) feed new view-model fields.
- New repository methods go in both stores and are proven by `WorkflowContract` tests.
- All styling lives in `site.css` tokens. Behaviour is progressive enhancement in `site.js` and `theme.js`.

**Tech stack:** .NET 10 MVC, ADO.NET, SQL Server 2025 Express, Bootstrap 5.3.3, Chart.js, Inter (self-hosted),
Bootstrap Icons (self-hosted), xUnit.

**Spec:** `docs/superpowers/specs/2026-10-06-ui-redesign-design.md`

## Global constraints

- CSP stays `script-src 'self'`: no inline `<script>`. Fonts and icons are self-hosted; no CDN at runtime.
- Errors stay inline as `alert alert-danger`. The tests' `Ok()` helper relies on that.
- Never fabricate figures. Every number comes from a server calculation over the existing data.
- Anything that changes data has both a SQL implementation and a demo-store implementation, with a contract test.
- Commits use `-c user.email=claude10@greeksoft.co.in` and the Co-Authored-By line.
- After every task:
  - run `dotnet test AIWealthSimulator.slnx`, and every test must pass;
  - then commit;
  - after each step, push `college-brief` and `main`.
- Screenshots of changed pages go to the scratchpad for checking, and to `docs/screenshots` in step 7.

---

### Step 0: Bug fixes

**Task 0.1: Gain/loss colour in tables.**
- Modify `wwwroot/css/site.css`: add `.table-app td.gain, .table-app th.gain` (and `.loss`) rules.
- Test (`WebAppTests`): the CSS has the table-cell gain rule.

**Task 0.2: Friendly error and status pages.**
- Modify:
  - `Program.cs`: `UseStatusCodePagesWithReExecute("/Home/Status/{0}")`.
  - `HomeController`: a `Status(int code)` action.
- Create `Views/Home/Status.cshtml`.
- Rewrite `Views/Shared/Error.cshtml`: "We couldn't complete that", a request id, Back and Home buttons.
- Test: GET `/no-such-page` → 404 with "We couldn't find that page".

### Step 1: Design system

**Task 1.1: Assets.**
- Download Inter variable (latin) woff2 + OFL into `wwwroot/lib/inter`.
- Download bootstrap-icons 1.11.3 css + woff2 + LICENSE into `wwwroot/lib/bootstrap-icons`.

**Task 1.2: Tokens and type.**
- Rewrite the `site.css` tokens: light and dark (`[data-bs-theme=dark]`), Inter, the type scale, `.figure`,
  `.figure-xl`, focus and contrast fixes.
- Map Bootstrap variables to the tokens.

**Task 1.3: `js/theme.js`.**
- Loaded in `<head>`.
- Applies the stored or system theme and the hide-amounts class before the page draws.
- Exposes `AIW.setTheme`.

**Task 1.4: Components.**
- Toast region in the layout: TempData Success → toast (text in markup).
- Confirm modal for `data-confirm`.
- Tooltip initialisation.
- `.skeleton`.
- `_EmptyState.cshtml` partial (model `EmptyState(string Icon, string Title, string Text, string? ActionText, string? ActionUrl)`).
- Restyled panels, KPI cards, tables (hover, sticky head), pills, tabs, buttons.
- The chart helper reads colours from CSS variables and redraws on theme change.

**Task 1.5: Style guide.**
- `HomeController.Design`, `Views/Home/Design.cshtml`, linked from the footer.

**Tests:**
- `/Home/Design` renders and lists the components.
- Layout pages link `lib/inter` and `bootstrap-icons`.
- The success message appears inside `.toast`.

### Step 2: Layout and navigation

**Task 2.1: `_Layout`.**
- Signed out: top bar.
- Signed in: sidebar partials `_SidebarClient` / `_SidebarAdmin`, offcanvas on mobile.
- Top bar: Simulation pill, search button, eye, theme, user dropdown.
- Breadcrumbs through `ViewData["Crumbs"]`.
- Favicon: an SVG mark (`wwwroot/favicon.svg`).

**Task 2.2: Ask AI drawer.**
- `_Copilot` moves into an offcanvas for investment-ready clients.
- The dashboard links to it.

**Task 2.3: Hide amounts.**
- `site.js` wraps ₹ amounts in `.amt`.
- CSS masks them.
- Chart tooltips and axes respect `html.hide-amounts`.

**Task 2.4: Ctrl+K search.**
- `Services/SearchService.cs`:
  - `SearchAsync(ClaimsPrincipal user, string q, int take = 12)` returns `IReadOnlyList<SearchHit(string Kind, string Title, string Sub, string Url)>`.
  - It covers pages, funds and stocks for clients, and pages and clients for admins.
- `SearchController.Index(string q)` returns JSON and needs sign-in.
- The modal markup in the layout.
- Keyboard handling in `site.js`.

**Tests:**
- Client search "flexi" finds Flexi Cap and no clients.
- Admin search "AIW100003" finds Anita.
- Signed-out search → login redirect.
- The sidebar renders for each role.

### Step 3: Landing and authentication

**Task 3.1: Landing.** Hero with an HTML/CSS preview, CTAs, six features, how it works, disclaimer.

**Task 3.2: Login and register.** A split layout via a `_AuthShell` partial.

**Task 3.3: Forgot password, change password and admin reset.**
- `AccountController`: `ForgotPassword`, `Profile` (GET), `ChangePassword` (POST).
- `IAuthenticationService.ChangePasswordAsync(int userId, string current, string next)`.
- `AdminService.ResetPasswordAsync(int clientId, string admin)` returns the temporary password and records an
  activity event.
- Repository: `UpdatePasswordAsync(int userId, string hash)` in SQL and Demo.
- Contract test: change and reset on both stores.
- Web tests:
  - the profile page renders;
  - a wrong current password is refused;
  - an admin reset gives a password that signs in.

### Step 4: Client pages

**Task 4.1: `PortfolioAnalytics` (pure).**
- `ValueSeries(IReadOnlyList<Transaction> txns, IReadOnlyDictionary<int, IReadOnlyList<NavPoint>> navs, DateTime asOf)`
  returns `List<ValuePoint(DateTime Date, decimal Value, decimal Invested)>`, weekly plus the last day.
- `Xirr(IEnumerable<(DateTime When, decimal Amount)> flows)` returns `decimal?`.
- `TodayChange(holdings, navs)` returns `(decimal Amount, decimal Percent)?`.
- `Movers(holdings, take)` returns the top contributors and detractors.
- Unit tests for each.

**Task 4.2: Dashboard.**
- `PortfolioViewModel` gains `ValueSeries`, `Xirr`, `TodayChange` and `Insights`.
- New view: greeting, stats, value chart with range buttons, allocation, AI insight card, recent transactions,
  upcoming SIPs, and the compact onboarding strip.

**Task 4.3: Holdings.**
- New columns and expandable rows; today's change; the value chart.

**Task 4.4: Explore funds and stocks.**
- `SchemeListViewModel` gains filter inputs and 3Y returns, plus `SchemeFilter(string? Q, string? AssetClass, string? Risk, string? House, string Sort)`.
- Card grid.
- Tests: the filter narrows results; a search with no match shows the empty state.

**Task 4.5: Fund detail and the AI perspective.**
- `FundPerspective.Build(scheme, returns, peers)` returns `List<PerspectiveItem(string Title, string Text)>`. It is
  pure and unit-tested.
- The block on the page, with "Ask the AI about this fund".

**Task 4.6: Compare.**
- `PortfolioService.CompareAsync(int[] ids, string range)` returns a `CompareViewModel`: rebased series and facts.
- Test: 2 ids render, 1 id asks for more, and more than 3 are trimmed to 3.

**Task 4.7: AI insights.**
- `PortfolioHealth.Evaluate(portfolio, catalogue, returns, simulation)` returns
  `HealthReport(string Overall, List<HealthCheck(string Name, string Status, string Found, string WhyItMatters, string Data)>)`.
- The page, plus a `/Investment/Insights` route in the sidebar.
- Unit tests per band; a web test.

**Task 4.8: AI answer frame.** `site.js` renders "What I found / Data behind this / Important limitation".

**Task 4.9: Calculator.**
- `GET /Investment/CalculatorData` (JSON).
- `ScenarioCalculator.RequiredSip(target, years, rate, stepUp, lumpSum)`.
- Live UI, target mode, a stacked chart.
- Tests: RequiredSip round-trips; the JSON matches the page.

**Task 4.10: Goals.** Cards, `GoalKinds.Infer(name)`, progress, SIP needed. Tests.

**Task 4.11: Transactions and reports.**
- Transactions: paging and an empty state.
- Reports: summary cards and an allocation chart.

### Step 5: Onboarding

**Task 5.1: Stepper.** Section-review states, including changes required.

**Task 5.2: Assist form.** "Was: …" highlights and a changes summary (JS on `[data-assist-form]`).

### Step 6: Admin

**Task 6.1: Activity.**
- `IActivityRepository.GetActivityAsync(ActivityFilter(int? ClientId, string? Kind, DateTime? From, DateTime? To, int Page, int PageSize))`
  returns `(List<ActivityEvent>, int Total)`, in SQL and Demo, with a contract test.
- The `/Admin/Activity` page.
- The dashboard feed and charts (verification doughnut, registrations per month, portfolio statistics).

**Task 6.2: Clients list.** Date filter, days waiting, primary button plus ⋯ menu.

**Task 6.3: Client detail.** Readiness badge, section sub-tabs with icons, Reports tab, Reset password.

### Step 7: Final polish

- Responsive pass at 375, 768, 1280 and 1920px. Accessibility pass. Consistency review against brief §39.
- Docs:
  - README, DESIGN (design-system section), ROUTES, TESTING;
  - CHANGELOG 1.3.0;
  - TEST-CASES, VIVA;
  - ADR-011.
- New screenshots. Re-record the video. Rebuild `dist`. Push.

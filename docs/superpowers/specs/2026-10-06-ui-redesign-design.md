# UI/UX redesign (version 1.3) — design

Date: 6 Oct 2026. Source: `Road map to built for the AiWealthSimulator.docx` (the brief, §1–§41), the read-only audit
of 6 Oct, and the owner's approval of the step plan with all four extras.

## Goal and limits

Make the existing product look and feel like an original, professional Indian wealth platform, without changing what
works. Kept as they are: ASP.NET Core MVC, Razor, ADO.NET, SQL Server, Bootstrap 5.3, Chart.js, the business rules,
the deterministic calculations, and the rule that the language model only explains numbers the server worked out.
Not added: React or any SPA framework, new services, AUM, launch dates, ratings or benchmark indices (none are in the
data, and the brief says to show only data that exists).

## Visual language

- **Brand:** the name stays "AI Wealth Simulator". The mark is a new rising-bars glyph in the brand colour.
- **Colours:** a sapphire brand accent (`--accent` #3346d3) so that green and red stay free for gains and losses.
  - Semantic tokens: `--good` (gain) #0f7b45, `--bad` (loss) #c2362b, `--warn` #8f5b00, `--info` #2563a8.
  - Each token has a soft background, and every pair is at least 4.5:1 on white.
  - Neutrals: `--ground` #f5f6f8, `--surface` #fff, `--line` #e3e6eb, `--ink` #111827, `--ink-2` #3f4856.
  - `--muted` darkens to #5d6675, which passes 4.5:1.
  - Asset-class colours are unchanged.
- **Dark mode:**
  - Every token gets a dark value under `[data-bs-theme=dark]`, so Bootstrap 5.3 restyles its own components too.
  - By default it follows the operating system. A header switch overrides that, and the choice is stored in `localStorage`.
  - `js/theme.js` loads in `<head>` and sets the theme before the page draws. It's an external file, because the CSP
    allows `script-src 'self'` only.
- **Type:**
  - Inter (variable woff2, self-hosted under `wwwroot/lib/inter` with its OFL licence), so the app still works offline
    and inside the CSP.
  - Scale: page title 1.6rem/700, section title 1.1rem/650, label .78rem/600, body .94rem.
  - Money figures: `.figure` 1.6rem and `.figure-xl` 2.2rem, 700, with tabular numerals.
- **Icons:** Bootstrap Icons only (MIT, self-hosted font under `wwwroot/lib/bootstrap-icons`). No emoji in the UI.
- **Shape:** 12px radius on panels and 8px on controls. A soft single-layer shadow on raised cards only. Transitions of
  120–200 ms, all turned off under `prefers-reduced-motion`.

## Components (in `site.css`, documented on a style-guide page)

| Component | How it's built |
|---|---|
| Buttons, inputs, selects, tabs, badges/pills, tables, panels, stat cards | Existing classes, restyled from the tokens |
| Toasts | Success messages (TempData) show as a Bootstrap toast, bottom right, and stay in the HTML for tests and screen readers. Errors stay as an inline `alert alert-danger`, because an error shouldn't disappear |
| Confirm dialog | `data-confirm` opens a Bootstrap modal instead of `window.confirm` |
| Tooltips | `data-bs-toggle=tooltip`, used for the ⓘ "how is this worked out" notes |
| Empty states | `_EmptyState` partial: icon, title, one line, optional action |
| Skeletons | `.skeleton` shimmer blocks while an AI answer or a chart loads |
| Stepper | Numbered circles with ✓ (done), ⚠ (changes required) and the current-step ring |
| Breadcrumbs | Bootstrap breadcrumb on second-level pages |

The style guide is at `/Home/Design`, open to everyone and linked from the footer. It shows every component in both
themes, so you can review step 1 in one place.

## Layout and navigation

- **Signed out:** a slim top bar (brand, Client login, Admin login, Open a demo account).
- **Signed in:** a fixed left sidebar of 248px, which becomes a Bootstrap offcanvas below 992px. A top bar carries:
  - the page title area;
  - Ctrl+K search;
  - the hide-amounts eye;
  - the theme switch;
  - Ask AI (clients);
  - the user menu (Profile and settings, Sign out).
- **Client sidebar:**
  - **Overview:** Dashboard, AI insights.
  - **Invest:** AI suggestions, Explore funds, Stocks, Compare.
  - **Portfolio:** Holdings, SIPs, Transactions.
  - **Plan:** Goals, SIP calculator, Stress test, Risk profile.
  - **Account:** Reports, My application.
- **Admin sidebar:** Dashboard, Clients, Awaiting review (with a count), Activity log, Reports.
- **Simulation badge:** a "Simulation" pill sits in the top bar at all times. The demo-data banner stays as it is.
- **Ask AI drawer:** an offcanvas holding the existing `_Copilot` partial, on every client page once the client is
  investment-ready. The dashboard no longer embeds the full chat.

## Pages

**Bugs fixed first:**
- Gain and loss colours inside tables: `.table-app td.gain` gets a higher specificity than Bootstrap's cell colour.
- A friendly error page, plus status pages for 404 and 403 through `UseStatusCodePagesWithReExecute`.

**Landing and authentication:**
- **Landing:** a hero with a product preview drawn in HTML/CSS (not an image).
  - Buttons: Explore the platform (scrolls to the features), Client login, Admin login.
  - Six feature sections: portfolio intelligence, AI insights, risk analysis, goal planning, MF simulation and
    explainable AI.
  - The disclaimer stays.
- **Login and register:** a split layout, with the brand story and a mini preview on the left and the form on the right.
- **Forgot password:**
  - The page explains that the simulator sends no email and lists the demo logins.
  - A real client is told to ask operations. An admin can then reset the password from the client page: a one-time
    temporary password is shown once, and the reset is logged in the activity history.
- **Profile and settings:**
  - Account details.
  - Change password (current password required).
  - Appearance (theme) and privacy (hide amounts by default), both stored in the browser.

**Client pages:**
- **Dashboard:**
  - A time-of-day greeting.
  - Four stat cards: current value, invested, total returns (unrealised + realised, with %), and XIRR.
  - A portfolio value chart (value against invested) with 1M/6M/1Y/3Y/Max buttons.
  - An allocation doughnut.
  - An AI insight card: the top two rule findings, with a link to AI insights.
  - Recent transactions (5).
  - Upcoming SIP instalments.
  - Onboarding shrinks to a one-line status strip once the client is investment-ready.
- **Holdings:**
  - The same four stats plus today's change.
  - The value chart.
  - Table columns: Fund (category underneath), Units, Avg cost/unit, NAV, Invested, Value, Gain (₹ and %).
  - Realised gain and actions sit in an expandable row.
- **Explore funds:**
  - GET filters, auto-submitted by JS: search, asset class, riskometer, fund house, and sort (1Y, 3Y, expense, name).
  - A card grid: name, category · fund house, NAV, 1Y and 3Y returns, riskometer pill, expense ratio, View fund,
    Compare checkbox.
  - Stocks use the same page with their own filters (sector = category).
- **Fund detail:**
  - Existing content plus key facts in a grid, and Compare.
  - An "AI perspective" block: a rule-based reading of the fund's figures, covering performance against same-category
    funds in the catalogue, volatility against its riskometer, what the category is for, and limitations. It is
    labelled "worked out by the simulator's rules".
  - An "Ask the AI to explain this fund" button sends a prepared question to the assistant drawer.
- **Compare (new):** 2–3 instruments, prices rebased to 100 over the chosen range, and a facts table (NAV, 1Y, 3Y,
  volatility, expense, riskometer, minimums).
- **AI insights (new):**
  - Portfolio health: Good, Moderate or Needs attention, from five deterministic checks:
    - diversification (asset classes held);
    - concentration (largest holding %);
    - risk fit (equity share against the profile's ceiling);
    - cost (weighted expense ratio);
    - goals (share of goals on track).
  - Each check is shown as a card: What we found · Why it matters · Data behind this.
  - Also on the page: top contributors and detractors, the allocation against the model mix, the full assistant, and
    an "Important limitation" footer.
- **AI answers:** rendered in the same frame. The model's text sits under "What I found", the tool calls under "Data
  behind this", and a fixed "Important limitation" line follows. The model's prompt is unchanged.
- **SIP calculator:**
  - Inputs recalculate live: a debounced fetch to a JSON endpoint that uses the same `ScenarioCalculator`, so the
    calculation logic stays on the server.
  - New target-amount mode (the SIP needed for a target).
  - A stacked principal/growth bar chart by year.
  - The form still works without JS.
- **Goals:**
  - A card grid: name, target (today's ₹ and future ₹), year, earmarked current value, progress bar, current SIP, the
    SIP needed for an 80% chance (from the Monte Carlo engine), and an on-track pill.
  - The goal "type" is inferred from its name (home, education, retirement, car, emergency, other) to pick an icon. No
    schema change.
- **Transactions:** pagination (25 per page) and an empty state. **Reports:** summary cards and an allocation chart.

**Onboarding:**
- **Stepper:** circles with states for done, current, pending and changes required, the last read from the section
  reviews.
- **Assisted edit:** each field remembers its original value. A changed field is highlighted and shows "Was: …" under
  it. A summary of changes appears above the reason box.

**Admin:**
- **Dashboard:**
  - The existing six stat cards.
  - A verification-status doughnut.
  - A registrations-per-month bar chart.
  - A recent activity feed (last 10 events across clients).
  - Portfolio statistics (assets, invested, number of investors).
- **Clients:**
  - A "registered from–to" date filter.
  - A "days waiting" chip on submitted rows.
  - Row actions: one primary button plus a ⋯ menu.
- **Client detail:**
  - A readiness badge in the header.
  - Section sub-tabs (KYC, Personal, Nominees, Bank, Documents), each with a ✓/⚠/○ icon.
  - A Reports tab link.
  - Reset password, with a logged event.
- **Activity log (new):** every event across clients (status changes, section reviews, assisted edits, notes), with
  filters for client, event type and date, and pagination. It reads the existing history and audit tables.

## Extras (approved)

- **Hide amounts:**
  - A header eye toggle masks every rupee figure (`₹ ••••`), including chart tooltips and axes.
  - JS wraps each ₹ amount in `<span class="amt">` once, and CSS masks them while `html.hide-amounts` is set.
  - It is remembered in `localStorage`.
- **Compare funds:** as above.
- **Dark mode:** as above.
- **Ctrl+K search:**
  - A modal that queries `/Search?q=` (JSON).
  - Clients get pages, funds and stocks; admins get pages and clients (name, UCC, email).
  - Results respect the user's role, and keyboard navigation works.

## Data and services added

- `PortfolioAnalytics` (static, pure):
  - the value-over-time series replayed from transactions and NAV history (weekly points, plus the last day);
  - XIRR by bisection on dated cash flows;
  - today's change;
  - contributors and detractors.
- `PortfolioHealth` (static, pure): the five checks.
- `IActivityRepository` / repository methods (SQL and demo store, covered by the contract tests):
  - a global activity feed with filters and paging;
  - the admin password reset;
  - change password.
- `SearchService`: the role-aware search index.

## Testing

- **Unit tests:**
  - XIRR (known cash flows), the value series (a buy, then a partial redemption), today's change, the health checks
    (each band), goal-type inference, search role filtering, and calculator target mode.
- **Contract tests** on both stores:
  - the activity feed and paging, password change and admin reset.
- **Web tests:**
  - every new page renders for the right role and is refused for the other;
  - Explore filters narrow the results;
  - Compare takes 2–3 ids;
  - the calculator JSON matches the page;
  - search results are role-aware;
  - the 404 page is friendly;
  - the gain/loss CSS rule;
  - success messages render as toasts that still contain the text.
- **Screenshots:** every step ends with a full test run and new screenshots in `docs/screenshots`.
- **Last:** the walkthrough video is re-recorded.

## Delivery

One commit per feature, pushed to `college-brief` and `main` at the end of each step. After each feature lands, the
owner gets a short message naming what to open and check. Docs are updated in step 7:
- README, DESIGN, ROUTES, TESTING;
- CHANGELOG 1.3.0;
- test cases;
- VIVA;
- ADR-011 (sidebar layout and design system).

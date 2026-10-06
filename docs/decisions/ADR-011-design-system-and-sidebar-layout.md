# ADR-011: A token-based design system and a sidebar layout, on the existing stack

## Status
Accepted. Builds on [ADR-009](ADR-009-chartjs-for-data-charts.md): charts are still `data-chart` canvases drawn by
`site.js`, and now take their colours from the design tokens.

## Date
2026-10-06

## Context
Version 1.2 worked, but it looked like a Bootstrap template: a top navbar that had run out of room, colours chosen page
by page, green used both for the brand and for gains, and several versions of the same card and button. The owner's
brief for version 1.3 (`Road map to built for the AiWealthSimulator.docx`) asks for an original, professional Indian
wealth platform look, with a real design system, dark-mode-ready colours, client and admin navigation that fits the
features that exist, and one icon set. It also sets hard limits:
- keep ASP.NET Core MVC, Razor, ADO.NET and SQL Server; no React, Angular or Vue;
- don't change the database or the business rules for the sake of the UI;
- show only data that exists, and keep the AI explaining figures the server worked out.

The Content Security Policy is `script-src 'self'` (no inline script), and the app must run offline on a PC with no
internet, from the exe or the macOS packages.

## Decision
- **Tokens first.** Every colour, radius, shadow and timing is a CSS variable on `:root` in `wwwroot/css/site.css`,
  and every component is built from them. Bootstrap 5.3's own variables are pointed at the same tokens, so its
  components follow. A sapphire accent (`#3346d3`) is the brand, so green (`--good`) and red (`--bad`) mean gain and
  loss only. Text colours are at least 4.5:1 on white.
- **Dark mode by token.** Each colour token has a dark value under `[data-bs-theme="dark"]`, Bootstrap's own switch.
  `wwwroot/js/theme.js`, loaded in `<head>`, sets the attribute before the page draws, from the saved choice or the
  computer's setting. It is a separate file because inline script is blocked by the CSP. Charts read the tokens and
  redraw when the theme changes.
- **Self-hosted type and icons.** Inter (variable woff2, with the latin-ext file for ₹) in `wwwroot/lib/inter`, and
  Bootstrap Icons in `wwwroot/lib/bootstrap-icons`, each with its licence. No emoji in the UI.
- **Sidebar layout.** Signed-in pages get a fixed left sidebar (248px) grouped by what a client or an operations person
  does (`_Sidebar.cshtml`), which becomes a Bootstrap offcanvas menu below 992px, and a top bar with Ctrl+K search, a
  "Simulation" badge, Ask AI, a hide-amounts eye, the theme menu and the user menu. Signed-out pages keep a slim top
  bar; sign-in pages share a split-screen `_AuthLayout`.
- **The assistant in a drawer.** `AiDrawerViewComponent` puts the existing `_Copilot` partial in an offcanvas drawer
  on every page of an investment-ready client, instead of one large panel on the dashboard.
- **Components as Razor partials and CSS classes**, not a library: `_EmptyState`, `_Stepper`, `_ValueChart`, toasts,
  a confirm dialog (`data-confirm`), tooltips and skeletons. Behaviour stays in `site.js`, attached by `data-*`
  attributes, and every page still works without JavaScript.
- **A style guide page**, `/Home/Design`, shows every token and component in both themes, so a change can be reviewed
  in one place.
- **Feedback.** A success message is a toast; an error stays as an inline `alert alert-danger`, because an error
  shouldn't vanish before it is read.

## Alternatives considered
- **Keep the top navbar and only restyle it.** The least change, but the client side has 15 destinations in five
  groups and the admin side has an activity log and a review queue. A top bar either hides them in dropdowns or wraps
  onto two lines, and it leaves no room for search, the theme and the hide-amounts control. Rejected.
- **A component library or a single-page app (React with a UI kit, or Blazor).** Ready-made components and smooth
  transitions, but the brief rules out a SPA framework; it would mean rewriting every Razor view, the antiforgery and
  validation set-up and the tests that read the HTML; and it would be much harder to explain in a viva. A CSS-only kit
  on top of Bootstrap would still need its own tokens to support dark mode and the brand. Rejected: Bootstrap 5.3 and
  one stylesheet of tokens give the same result with the stack the project already has.
- **Fonts and icons from a CDN (Google Fonts, jsDelivr).** One line each, but the CSP would need `font-src` and
  `style-src` exceptions for outside hosts, the app would lose its font offline and on the exe, and every page view
  would tell a third party who is using the app. Rejected, as Chart.js was in ADR-009.
- **Dark mode with a second stylesheet, or a theme class set by the server.** A second stylesheet doubles the CSS to
  maintain. A server-side class needs the choice in a cookie or the database (a schema change) and still flashes the
  wrong theme for "follow my computer". Rejected in favour of tokens and `theme.js`.
- **Inline `<script>` in the layout to set the theme early.** The usual way to avoid a flash, but it needs a CSP nonce
  or hash on every page. Rejected: a small external file in `<head>` does the same.

## Consequences
- One place to change the look: a token edit changes every page in both themes. New pages must use the tokens and the
  existing components rather than new colours or one-off styles; `/Home/Design` is where to check.
- No database change and no new NuGet or npm package (the font and icons are static files). The redesign touched views, `site.css`, `site.js`, the new `theme.js`, a few
  services for the new figures (all pure and unit-tested) and one repository method for the activity feed.
- `theme.js` must stay small and stay in `<head>`, so the theme is set before the page is drawn; everything else
  belongs in `site.js`.
- The web tests can check markup, assets and JSON, but not what the JavaScript does in a browser. Dark mode, hiding
  amounts, search from the keyboard and the live calculator are manual test cases (TC-164 to TC-172) and are shown in
  `docs/screenshots/`.
- The sidebar takes 248px on a wide screen; below 992px it is a menu, so tables and charts keep the full width on
  tablets and phones.

# ADR-009: Chart.js for data charts, without inline script

## Status
Accepted. Partly supersedes [ADR-004](ADR-004-server-rendered-svg-charts.md): the goal planner's fan chart stays
server-rendered SVG.

## Date
2026-09-27

## Context
The college brief (R1.4, R15.3) asks for Chart.js where charts help. Version 1.0 adds several data charts: NAV history per
scheme, portfolio value and allocation, the admin onboarding funnel and clients by type, the SIP scenario calculator,
and the AUM report. Hand-drawn SVG was fine for one fan chart but doesn't scale to line charts with dates, tooltips
and hover. The Content Security Policy is `script-src 'self'`, so pages can't carry inline `<script>` blocks.

## Decision
- Chart.js 4.5.0 is stored in `wwwroot/lib/chartjs/` (no CDN), with its licence.
- A page declares a chart as data only: a `<canvas data-chart='{...}'>` with the chart type, labels, series and colours
  serialised from the view model. `site.js` finds every `[data-chart]` element and draws it. No page contains script.
- Each chart has a heading, and the same figures are in a table or text on the page, so nothing depends on the chart alone.
- Asset-class colours come from one place (`Ui.AssetHex`), so equity, debt, hybrid and gold look the same on every chart.
- The goal planner keeps `_FanChart` (server-rendered SVG), which has no need for interaction.

## Alternatives considered
- **More server-rendered SVG.** No dependency, but date axes, tooltips and responsive resizing would all be hand-written.
  Rejected for the new charts.
- **Chart.js from a CDN.** Needs a CSP exception and fails offline, and the app must run on a PC without internet. Rejected.
- **Inline `<script>` per page with a CSP nonce.** Works, but it mixes code into views and every page would need the
  nonce plumbing. Rejected in favour of `data-chart` attributes.

## Consequences
- Charts need JavaScript. Without it, the page still shows the tables and figures.
- Adding a chart is a view-model change plus one attribute. Adding a new *kind* of chart is a change in `site.js`.

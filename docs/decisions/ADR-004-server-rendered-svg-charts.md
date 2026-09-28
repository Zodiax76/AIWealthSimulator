# ADR-004: Server-rendered SVG charts

## Status
Partly superseded by [ADR-009](ADR-009-chartjs-for-data-charts.md) on 2026-09-27: data charts use Chart.js; the fan chart is still SVG.

## Date
2026-09-25

## Context
The planner needs a fan chart, the dashboard an allocation bar, and the stress page shock bars. The CSP is `script-src 'self'` with no CDNs, and pages should work without JavaScript.

## Decision
Draw charts as SVG in Razor partials (`_FanChart`, `_AllocationBar`) using the view model's numbers. Tooltips are SVG `<title>` elements. Each chart comes with a legend and a text or table alternative.

## Alternatives considered
- **Chart.js or ApexCharts.** Richer interaction, but a JS dependency, a CSP exception or vendored bundle, and charts that are blank without JS. Rejected.
- **Charts generated as images on the server.** No interaction, harder to style for the theme, and an extra imaging dependency. Rejected.

## Consequences
- There's no front-end build and no chart library, and charts appear on first paint.
- Chart layout code lives in Razor, so changes need care with SVG coordinates.

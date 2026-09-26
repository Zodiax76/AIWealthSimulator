# ADR-003: Deterministic, seeded Monte Carlo on the server

## Status
Accepted

## Date
2026-09-25

## Context
Goal projections must be reproducible: the planner page, the dashboard and the AI co-pilot must agree for the same inputs, and tests need exact assertions. The required-SIP search also needs the probability to never fall as the SIP rises.

## Decision
`SimulationService` simulates monthly log-normal returns for the portfolio as a whole (μ and σ from correlated asset-class assumptions), using `System.Random` with a fixed seed and Box–Muller normals. Every call with the same inputs uses the same random draws. 2,000 paths is the default.

## Alternatives considered
- **A new random seed per request.** More "honest" variation, but the numbers would change on refresh and between the AI and the page. Rejected.
- **Simulating each asset class separately with Cholesky-correlated draws and rebalancing.** More realistic for drifting mixes, but much more work and slower, for little benefit at this level. Rejected for now.
- **Closed-form lognormal approximations.** Instant, but they don't handle SIPs with step-ups well and give no fan chart. Rejected.

## Consequences
- The results are stable and testable (zero volatility matches the closed-form future value).
- The required-SIP bisection is valid because the same draws are reused.
- The required-SIP search runs about 20 projections. The code review measured 190–750 ms per goal for 12- to 40-year horizons in a Debug build. `SimulationService` memoises results (up to 2,000 entries, keyed on the inputs without the current SIP), so the dashboard, planner and AI share the work after the first request. A cold dashboard with many long goals is still slow. Starting the search from a closed-form estimate would cut that further.

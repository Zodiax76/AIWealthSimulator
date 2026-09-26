# Simulation engine

All code is in `Services/`. Every function here is pure and deterministic, and each rule below has a test in `Tests/`.

## Capital-market assumptions

Illustrative long-run nominal rupee returns (`SimulationService.CapitalMarketAssumptions`):

| Asset class | Expected return | Volatility |
|---|---|---|
| Equity | 12.0% | 17.0% |
| Hybrid | 9.5% | 9.0% |
| Debt | 7.2% | 3.0% |
| Gold | 8.0% | 14.0% |
| Liquid | 6.5% | 0.5% |

Correlations (equity, hybrid, debt, gold, liquid):

|        | Eq | Hy | Dt | Gd | Lq |
|--------|----|----|----|----|----|
| Equity | 1.00 | 0.85 | 0.05 | −0.05 | 0.00 |
| Hybrid | 0.85 | 1.00 | 0.35 | 0.05 | 0.05 |
| Debt   | 0.05 | 0.35 | 1.00 | 0.15 | 0.30 |
| Gold   | −0.05 | 0.05 | 0.15 | 1.00 | 0.00 |
| Liquid | 0.00 | 0.05 | 0.30 | 0.00 | 1.00 |

For an allocation with weights *w*, `AssumptionsFor` returns:

- expected return μ = Σ wᵢ·μᵢ
- volatility σ = √(Σᵢ Σⱼ wᵢ wⱼ σᵢ σⱼ ρᵢⱼ)

Because the correlations are below 1, a mix is less volatile than the weighted average of its parts. The tests check this.

## Goal projection (`ProjectGoal`)

Inputs: current corpus, monthly SIP, annual SIP step-up, years, μ, σ, target in today's rupees, inflation, number of paths (default 2,000) and seed.

For each path and each month *m*:

```
if m > 0 and m % 12 == 0:  sip ← sip × (1 + step-up)
value ← value × exp(drift + s·Z) + sip        where Z ~ N(0,1)
s     = σ / √12
drift = ln(1 + μ) / 12 − s² / 2
```

- The `−s²/2` term keeps the *mean* monthly growth at exactly (1+μ)^(1/12). With σ = 0, the engine reproduces the closed-form future value `C·gⁿ + S·(gⁿ−1)/(g−1)` to within a rupee, and a test checks this.
- SIPs are invested at the end of each month. The step-up applies every 12 months.
- Target in the goal year: `target × (1 + inflation)^years`.
- **Probability** is the share of paths whose final value is at least the inflated target.
- **Percentiles** (10/25/50/75/90) are taken for each year across paths. They draw the fan chart.
- **Determinism**: `System.Random(seed)` with Box–Muller. The same inputs always give the same answer, so an AI quote can be reproduced on the planner page.

## Goal plans (`GoalPlanner`)

`BuildInput(goal, portfolioValue, assumptions, whatIf, currentYear)`:

| Simulator input | From |
|---|---|
| Current corpus | portfolio value × goal earmark % |
| Monthly SIP | goal SIP + what-if extra SIP |
| Years | target year − current year, at least 1 |
| Expected return | allocation μ − what-if haircut |
| Volatility | allocation σ |

The allocation is the client's current mix, or the **model mix** for their risk profile when they ask for it or hold nothing:

| Profile | Equity | Hybrid | Debt | Gold | Liquid |
|---|---|---|---|---|---|
| Conservative (and no profile) | 20 | 10 | 55 | 5 | 10 |
| Moderate | 35 | 15 | 40 | 5 | 5 |
| Balanced | 50 | 10 | 30 | 7 | 3 |
| Growth | 65 | 10 | 15 | 7 | 3 |
| Aggressive | 80 | 5 | 7 | 5 | 3 |

## Required SIP (`RequiredMonthlySip`)

The smallest monthly SIP, in ₹500 steps, that gives at least the target confidence (default 80%):

1. If a SIP of 0 already reaches the target, return 0.
2. Double from ₹1,000 until the target is reached (giving up above ₹10 crore a month, which is reported as out of reach).
3. Binary-search between the last failing and first passing step.

The search is valid because every run uses the same random draws. For each path the final value rises with the SIP, so the probability never falls as the SIP rises. A test checks that the answer passes and the step ₹500 lower fails.

## Stress tests (`StressTest`)

Instant shocks applied to each asset class's current value:

| Scenario | Equity | Hybrid | Debt | Gold | Liquid |
|---|---|---|---|---|---|
| Equity crash, 2008-style | −38% | −20% | +3% | +12% | 0 |
| Interest rates rise by 2% | −10% | −7% | −4.5% | −3% | +0.5% |
| Rupee falls 12% | −5% | −3% | −1% | +10% | 0 |
| Stagflation | −22% | −14% | −6% | +15% | 0 |

## Risk profile (`RiskProfiler`)

Five questions (horizon, reaction to a 20% fall, goal, experience, emergency fund), each scored 1–4, give a total of 5–20:

| Score | 5–7 | 8–10 | 11–13 | 14–16 | 17–20 |
|---|---|---|---|---|---|
| Profile | Conservative | Moderate | Balanced | Growth | Aggressive |

**Suitability** uses the SEBI riskometer (Low → Very High). Each profile has a ceiling: Conservative = Low to Moderate, Moderate = Moderate, Balanced = High, Growth and Aggressive = Very High. A fund above the ceiling needs the investor to tick an acknowledgement. A client with no profile can't buy anything without that acknowledgement.

## Readiness (`ReadinessService`)

| Item | Weight | Done when |
|---|---|---|
| Personal details | 20 | saved |
| KYC verified | 30 | verified (submitted earns 15) |
| Bank account | 20 | a primary account exists |
| Nominee | 10 | nominee shares total exactly 100% |
| Risk profile | 20 | profile set |

**Ready to invest** means the onboarding status is Approved, KYC is verified, a bank is linked and a risk profile is set.
The next action is the hint for the first unfinished item. When every item is done it is "Submit your application for review." or "Waiting for operations to approve your account."

## Allocation (`PortfolioService.ComputeAllocation`)

Holdings are grouped by asset class at current value (units × NAV) and sorted largest first. Percentages are rounded to one decimal with the largest-remainder method, so they always add to exactly 100.0.

## Limitations

- Returns are independent from month to month, with no fat tails, regime changes or mean reversion.
- The portfolio is treated as rebalanced to a constant mix. The simulator doesn't model taxes, exit loads or expense-ratio drag beyond what the assumptions imply.
- Several goals can earmark the same money. The goal page warns when earmarks exceed 100%.
- The stress scenarios are stylised shocks, not historical replays.

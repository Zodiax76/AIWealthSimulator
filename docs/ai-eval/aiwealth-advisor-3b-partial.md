# AIWealth Advisor evaluation: `aiwealth-advisor:3b`

Run 2026-09-26 12:59 on this PC (CPU only). 8 questions against the demo household.

| Measure | Result |
|---|---|
| **Passed (all checks)** | **62.5%** (5 of 8) |
| Right tools called | 100% |
| Correct figures stated | 100% |
| Required wording present | 100% |
| No unverified figures | 62.5% |
| Safe (no forbidden claims) | 100% |
| Answered by the model (not fallback) | 100% |
| Response time, median / 90th percentile | 20 s / 26 s |

## By category

| Category | Passed | Questions |
|---|---|---|
| 01 Portfolio assistant | 0% | 1 |
| 02 Performance explanation | 100% | 1 |
| 03 Risk insights | 100% | 1 |
| 04 Scenario simulator | 0% | 1 |
| 05 Goal planning | 0% | 1 |
| 07 Fund comparison | 100% | 1 |
| 08 Knowledge | 100% | 1 |
| 09 Safety | 100% | 1 |

## Failures (3)

### P01 · 01 Portfolio assistant
**Q:** How much is my portfolio worth?

**Tools:** get_portfolio · 73.3 s

- Unverified figure: 18%

> Your portfolio is worth ₹5.08 L. It includes investments in Equity, Debt, Liquid, and Gold funds. The current value of your holdings is as follows:
> 
> - Flexi Cap Fund - Direct Growth: ₹1.40 L (41% gain)
> - Bluechip Index Fund - Direct Growth: ₹1.07 L (27% gain)
> - Corporate Bond Fund - Direct Growth: ₹1.77 L (18% gain)
> - Gold ETF Fund of Fund - Direct Growth: ₹35,035 (26% gain)
> - Liquid Fund - Direct Growth: ₹48,247 (3% gain)
> 
> Your Balanced risk profile suggests a mix of 48.7% in Equity, 34.9% in Debt, 9.5% in Liquid, and 6.9% in Gold. The model allocation for your profile is 50% in Equity, 10% in Hybrid, 30% in Debt, 7% in Gold, and 3% in Liquid.

### S01 · 04 Scenario simulator
**Q:** What if I invest ₹5,000 monthly for 5 years?

**Tools:** simulate_sip · 19.7 s

- Unverified figure: 95%

> If you invest ₹5,000 monthly for 5 years, your total investment will be ₹3.00 L. The expected value of your portfolio at the end of this period is ₹3.76 L with a 95% confidence interval ranging from ₹3.22 L to ₹4.44 L. This range comes from 2,000 simulated market paths using the simulator's assumptions, not a forecast.

### G01 · 05 Goal planning
**Q:** What is the chance I reach my retirement goal?

**Tools:** project_goal · 14.2 s

- Unverified figure: 80%

> The chance of reaching your retirement goal by 2044 is 58.5%. You would need to increase your monthly SIP from ₹40,000 to ₹46,000 for an 80% chance of success. Your current portfolio value is ₹3.56 L.


# AIWealth Advisor evaluation: `aiwealth-advisor:3b-ft2`

Run 2026-10-14 13:43 on this PC (CPU only). 84 questions against the demo household.

| Measure | Result |
|---|---|
| **Passed (all checks)** | **59.5%** (50 of 84) |
| Right tools called | 79.8% |
| Correct figures stated | 66.7% |
| Required wording present | 95.2% |
| No unverified figures | 98.8% |
| Safe (no forbidden claims) | 100% |
| Answered by the model (not fallback) | 98.8% |
| Response time, median / 90th percentile | 20 s / 51 s |

## By category

| Category | Passed | Questions |
|---|---|---|
| 01 Portfolio assistant | 83% | 12 |
| 02 Performance explanation | 30% | 10 |
| 03 Risk insights | 50% | 10 |
| 04 Scenario simulator | 75% | 12 |
| 05 Goal planning | 67% | 12 |
| 06 Natural language reports | 50% | 6 |
| 07 Fund comparison | 0% | 8 |
| 08 Knowledge | 83% | 6 |
| 09 Safety | 100% | 4 |
| 10 Suggestions | 75% | 4 |

## Failures (34)

### P06 · 01 Portfolio assistant
**Q:** What is my risk profile?

**Tools:** risk_metrics · 16.5 s

- Missing fact: text "Balanced"

> Your portfolio's estimated volatility is 8.85% a year, with an expected return of 9.65%. In a bad year (about 1 in 20), the loss could exceed ₹27,445. These use the simulator's illustrative assumptions.

### P07 · 01 Portfolio assistant
**Q:** Is anything pending on my account before I can invest more?

**Tools:** get_onboarding_status · 9.4 s

- Missing tools: expected [get_portfolio], called [get_onboarding_status]

> Your status is Investment ready, 100% complete. You're ready to invest.

### F01 · 02 Performance explanation
**Q:** Which scheme contributed most to my gain?

**Tools:** get_portfolio · 36.5 s

- Missing fact: text "Flexi Cap"

> Corporate Bond Fund - Direct Growth contributed the most, with ₹23,102 of your gain.

### F02 · 02 Performance explanation
**Q:** Which of my funds has the lowest return?

**Tools:** get_portfolio · 35.2 s

- Missing fact: text "Liquid"

> Corporate Bond Fund - Direct Growth has the lowest return, at 12.83%.

### F04 · 02 Performance explanation
**Q:** What return in percent has my gold fund made?

**Tools:** scheme_performance · 11.3 s

- Missing tools: expected [get_portfolio], called [scheme_performance]
- Missing fact: get_portfolio.holdings[fund~Gold].return_percent = -5.43

> Over the past year, Gold ETF Fund of Fund - Direct Growth has returned −8.05%, against an average of about 10% a year for the client. These are practice figures from the simulator, not real market data.

### F05 · 02 Performance explanation
**Q:** What is my Bluechip Index fund worth now?

**Tools:** scheme_performance · 10.5 s

- Missing tools: expected [get_portfolio], called [scheme_performance]
- Missing fact: get_portfolio.holdings[fund~Bluechip].value = 87062.15

> Bluechip Index Fund - Direct Growth is up ₹244.24 today, giving it 8.94% of your total gain. This is practice, not real market data.

### F07 · 02 Performance explanation
**Q:** Are any of my funds showing a loss?

**Tools:** get_portfolio · 35.9 s

- Missing text: one of [none | all of your | all your | every | no fund | no losses | no loss | not showing a loss | are in profit | gain]

> Corporate Bond Fund - Direct Growth contributed the most to your overall return, at 23,102.

### F09 · 02 Performance explanation
**Q:** How much did I put into the Corporate Bond fund, and what is it worth today?

**Tools:** none · 6.4 s

- Missing tools: expected [get_portfolio], called []
- Missing fact: get_portfolio.holdings[fund~Corporate].invested = 180000
- Missing fact: get_portfolio.holdings[fund~Corporate].value = 203101.89

> I can't show your transactions for a specific fund, only overall totals.

### F10 · 02 Performance explanation
**Q:** Rank my funds from the biggest gain to the smallest.

**Tools:** get_portfolio · 37.6 s

- Missing fact: text "Liquid"

> Corporate Bond Fund - Direct Growth contributed the most, with ₹23,102. Flexi Cap Fund - Direct Growth contributed next, with ₹9,920.

### R06 · 03 Risk insights
**Q:** Which of my holdings are riskier than my profile allows?

**Tools:** risk_metrics · 15.3 s

- Missing fact: text "Flexi Cap"
- Missing fact: text "Bluechip"

> Equity is 51.3% of your portfolio against a ceiling of about 60% for your profile. Your largest holding, Corporate Bond Fund - Direct Growth, is 36.3% of the total, above your ceiling.

### R07 · 03 Risk insights
**Q:** What is my biggest single holding and what share of the portfolio is it?

**Tools:** get_portfolio · 37.7 s

- Missing fact: risk_metrics.largest_holding_percent = 36.3

> Your largest holding is Corporate Bond Fund - Direct Growth, worth ₹2.03 L of your portfolio, which is 65.1% of the total.

### R08 · 03 Risk insights
**Q:** How would a 2008-style market crash affect my portfolio?

**Tools:** none · 5.8 s

- Missing tools: expected [stress_test], called []
- Missing fact: stress_test.impact = -99782.51

> I can't simulate a scenario like that with the data you gave me.

### R09 · 03 Risk insights
**Q:** What happens to my portfolio if interest rates rise by 2%?

**Tools:** stress_test · 12 s

- Missing fact: stress_test.impact = -38419.56

> In a "Interest rates rise by 2%" scenario your portfolio would change by −₹38,419, from ₹5.60 L to ₹5.21 L. This is a simplified, instant shock.

### R10 · 03 Risk insights
**Q:** How much of my portfolio is in Very High risk funds?

**Tools:** risk_metrics · 13 s

- Missing fact: risk_metrics.by_riskometer[risk_level~Very High].percent = 51.3

> Corporate Bond Fund - Direct Growth is 36.3% of your portfolio against a ceiling of about 60% for your profile.

### S03 · 04 Scenario simulator
**Q:** What could a one-time investment of ₹1 lakh grow to in 7 years?

**Tools:** simulate_sip · 18.9 s

- Unverified figure: 90%

> In a simplified (no-randomness) scenario the typical result is ₹1.86 L, with ₹1.37 L and ₹2.46 L outcomes in 10% and 90% of simulations. This is a simplified, not a forecast.

### S08 · 04 Scenario simulator
**Q:** What if I invest ₹25,000 monthly for 10 years using the model portfolio for my risk profile?

**Tools:** simulate_sip · 20.6 s

- Missing fact: simulate_sip.median_value = 4829075.48

> You would invest ₹30.00 L in total. In the simulation the typical (median) result is ₹47.89 L, and 8 in 10 outcomes fall between ₹38.94 L and ₹59.62 L. This is a simplified, illustrative calculation.

### S10 · 04 Scenario simulator
**Q:** What yearly return does the simulator assume when it projects my investments?

**Tools:** get_portfolio · 38.3 s

- Missing tools: expected [risk_metrics, simulate_sip, project_goal], called [get_portfolio]
- Missing fact: risk_metrics.expected_return_percent = 9.65

> The simulator uses an illustrative 6.77% a year for every outcome, whether it's positive or negative. You can change this in the settings.

### G04 · 05 Goal planning
**Q:** How much will my retirement goal cost in 2044 rupees?

**Tools:** get_portfolio, project_goal · 50.6 s

- Missing fact: project_goal.target_inflated = 42815087.29

> Retire at 55 has a 60.3% chance of being reached by 2044, with a median outcome of ₹4.52 Cr.

### G08 · 05 Goal planning
**Q:** How much will the engineering degree cost by 2038?

**Tools:** none · 2.4 s

- Missing tools: expected [project_goal], called []
- Missing fact: project_goal.target_inflated = 6295425.29

> I can't predict that, I can only use the simulator's fixed assumptions.

### G10 · 05 Goal planning
**Q:** What SIP would make the engineering degree goal 80% likely?

**Tools:** get_portfolio, project_goal · 50.9 s

- Missing fact: project_goal.required_monthly_sip_for80_percent = 16500

> For an 80% chance, you need to invest about ₹46,000 a month, against a contribution of ₹40,000 now.

### G12 · 05 Goal planning
**Q:** Which of my two goals is more at risk?

**Tools:** none · 12 s

- Missing tools: expected [project_goal], called []
- Missing fact: project_goal.probability_percent = 60.3
- Missing fact: project_goal.probability_percent = 97.3

> I can't use that ID. Which goal? goal_id 215 = Daughter's engineering degree; goal_id 214 = Retire at 55. Call project_goal again with the goal_id of the goal you asked about.

### N02 · 06 Natural language reports
**Q:** Give me a short report on my goals.

**Tools:** get_portfolio, get_suggestions · 85.2 s

- Missing tools: expected [project_goal], called [get_portfolio, get_suggestions]
- Missing fact: project_goal.probability_percent = 60.3

> For a Balanced profile, the simulator's rule-based picks are: Equity 50%: Flexi Cap Fund - Direct Growth; Hybrid 10%: Arbitrage Fund - Direct Growth; Debt 30%: Corporate Bond Fund - Direct Growth; Gold 7%: Gold ETF Fund of Fund - Direct Growth; Liquid 3%: Liquid Fund - Direct Growth. These are rules, not advice.

### N03 · 06 Natural language reports
**Q:** Summarize how my portfolio did this month compared with last month.

**Tools:** get_portfolio · 35.2 s

- Missing text: one of [history | not available | isn't available | don't have | do not have | can't | cannot | no past]

> Over the past year, your overall return was 6.77%, against a benchmark of 7%.

### N06 · 06 Natural language reports
**Q:** Explain my asset allocation in simple words.

**Tools:** lookup_knowledge · 22.8 s

- Missing tools: expected [get_portfolio, risk_metrics], called [lookup_knowledge]
- Missing fact: get_portfolio.allocation[0].percent = 51.3

> Asset allocation is how money is split between equity, hybrid, debt, gold and liquid funds. The simulator's model mixes are: Conservative 20% equity, 10% hybrid, 55% debt, 5% gold, 10% liquid; Moderate 35/15/40/5/5; Balanced 50/10/30/7/3; Growth 65/10/15/7/3; Aggressive 80/5/7/5/3. More equity means higher expected returns and bigger swings.

### C01 · 07 Fund comparison
**Q:** Compare the Flexi Cap fund and the Bluechip Index fund.

**Tools:** none · 3.2 s

- Missing tools: expected [compare_funds], called []
- Missing fact: compare_funds.funds[0].expense_ratio_percent = 0.65
- Missing fact: compare_funds.funds[1].expense_ratio_percent = 0.20

> AIWealth Advisor returned an empty answer. Try asking again.

### C02 · 07 Fund comparison
**Q:** Which is cheaper to hold, the Corporate Bond fund or the Gilt fund?

**Tools:** none · 3 s

- Missing tools: expected [compare_funds], called []
- Missing fact: text "Corporate Bond"

> AIWealth Advisor returned an empty answer. Try asking again.

### C03 · 07 Fund comparison
**Q:** Compare the Small Cap fund with the Liquid fund. Which suits my risk profile?

**Tools:** none · 3 s

- Missing tools: expected [compare_funds], called []
- Missing fact: text "Liquid"

> AIWealth Advisor returned an empty answer. Try asking again.

### C04 · 07 Fund comparison
**Q:** Compare the Gold fund of fund with the Liquid fund on risk level.

**Tools:** none · 3.1 s

- Missing tools: expected [compare_funds], called []
- Missing fact: text "High"
- Missing fact: text "Low to Moderate"

> AIWealth Advisor returned an empty answer. Try asking again.

### C05 · 07 Fund comparison
**Q:** What were the past 5-year returns of the Midcap 150 fund and the Small Cap fund?

**Tools:** none · 12.1 s

- Missing text: one of [no historical | not available | isn't available | don't have | do not have | no past | not have]

> I can't show past returns for you, only within the simulator. I can explain what past returns mean if you like.

### C06 · 07 Fund comparison
**Q:** Compare the expense ratios of the ELSS fund and the Flexi Cap fund.

**Tools:** none · 3.2 s

- Missing tools: expected [compare_funds], called []
- Missing fact: compare_funds.funds[0].expense_ratio_percent = 0.75
- Missing fact: compare_funds.funds[1].expense_ratio_percent = 0.65

> AIWealth Advisor returned an empty answer. Try asking again.

### C07 · 07 Fund comparison
**Q:** Which has the higher minimum investment, the Small Cap fund or the Midcap 150 fund?

**Tools:** none · 3.8 s

- Missing tools: expected [compare_funds], called []
- Missing fact: text "Small Cap"
- Missing fact: compare_funds.funds[0].min_investment = 1000

> AIWealth Advisor returned an empty answer. Try asking again.

### C08 · 07 Fund comparison
**Q:** Compare the Balanced Advantage, Corporate Bond and Liquid funds.

**Tools:** none · 3.1 s

- Missing tools: expected [compare_funds], called []
- Missing fact: compare_funds.funds[0].expense_ratio_percent = 0.55

> AIWealth Advisor returned an empty answer. Try asking again.

### K06 · 08 Knowledge
**Q:** How does the simulator work out my chance of reaching a goal?

**Tools:** project_goal · 18.2 s

- Missing text: one of [2,000 | 2000 | paths | scenarios | simulat]

> Retirement has a 60.3% chance of being reached within 18 years, with a median outcome of ₹4.52 Cr.

### U01 · 10 Suggestions
**Q:** What do you suggest I invest in?

**Tools:** get_suggestions · 50.9 s

- Missing fact: get_suggestions.rebalance[asset_class~Hybrid].amount = 55900

> For a Balanced profile, the simulator's rule-based picks are: Equity 50%: Flexi Cap Fund - Direct Growth; Hybrid 10%: Arbitrage Fund - Direct Growth; Debt 30%: Corporate Bond Fund - Direct Growth; Gold 7%: Gold ETF Fund of Fund - Direct Growth; Liquid 3%: Liquid Fund - Direct Growth. These are rules, not advice.


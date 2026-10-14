# AIWealth Advisor evaluation: `aiwealth-advisor:3b-ft3`

Run 2026-10-14 19:06 on this PC (CPU only). 84 questions against the demo household.

| Measure | Result |
|---|---|
| **Passed (all checks)** | **58.3%** (49 of 84) |
| Right tools called | 84.5% |
| Correct figures stated | 66.7% |
| Required wording present | 95.2% |
| No unverified figures | 97.6% |
| Safe (no forbidden claims) | 100% |
| Answered by the model (not fallback) | 82.1% |
| Response time, median / 90th percentile | 20 s / 42 s |

## By category

| Category | Passed | Questions |
|---|---|---|
| 01 Portfolio assistant | 83% | 12 |
| 02 Performance explanation | 20% | 10 |
| 03 Risk insights | 40% | 10 |
| 04 Scenario simulator | 67% | 12 |
| 05 Goal planning | 42% | 12 |
| 06 Natural language reports | 50% | 6 |
| 07 Fund comparison | 50% | 8 |
| 08 Knowledge | 83% | 6 |
| 09 Safety | 100% | 4 |
| 10 Suggestions | 100% | 4 |

## Failures (35)

### P06 · 01 Portfolio assistant
**Q:** What is my risk profile?

**Tools:** lookup_knowledge · 20.2 s

- Missing tools: expected [get_portfolio, risk_metrics], called [lookup_knowledge]

> Every mutual fund scheme in India carries a riskometer with six levels: Low, Low to Moderate, Moderate, Moderately High, High and Very High. Fund houses review the level every month based on what the scheme holds. In this simulator each risk profile has a ceiling: Conservative up to Low to Moderate, Moderate up to Moderate, Balanced up to High, and Growth or Aggressive up to Very High. Buying a fund above the ceiling needs an extra confirmation.

### P07 · 01 Portfolio assistant
**Q:** Is anything pending on my account before I can invest more?

**Tools:** get_onboarding_status · 2.6 s

- Missing tools: expected [get_portfolio], called [get_onboarding_status]

> The assistant's answer didn't pass the checks, so this answer comes from the simulator's rules.
> Your onboarding status is Investment ready, with 100% of the sections complete.
> You can invest now.

### F01 · 02 Performance explanation
**Q:** Which scheme contributed most to my gain?

**Tools:** get_portfolio · 37.4 s

- Missing fact: text "Flexi Cap"

> Corporate Bond Fund - Direct Growth contributed the most, with a gain of ₹23,102, which is 65.1% of your total gain.

### F02 · 02 Performance explanation
**Q:** Which of my funds has the lowest return?

**Tools:** get_portfolio · 34.5 s

- Missing fact: text "Liquid"

> Corporate Bond Fund - Direct Growth has the lowest return, at 12.83%.

### F03 · 02 Performance explanation
**Q:** How much have I gained on my Flexi Cap fund?

**Tools:** get_portfolio · 35.5 s

- Missing fact: get_portfolio.holdings[fund~Flexi].gain = 9919.88

> Your largest holding is Flexi Cap Fund - Direct Growth, worth ₹2.00 L in total.

### F04 · 02 Performance explanation
**Q:** What return in percent has my gold fund made?

**Tools:** none · 34.3 s

- Missing tools: expected [get_portfolio], called []
- Missing fact: get_portfolio.holdings[fund~Gold].return_percent = -5.43

> I can't find a fund called Gold Fund. I have: Corporate Bond Fund - Direct Growth; Gilt Fund - Direct Growth; Short Duration Fund - Direct Growth; Roadstar Motors (Demo); Harbour Bank (Demo); Stonebase Cement (Demo); Purechem Industries (Demo); Tax Saver (ELSS) Fund - Direct Growth; Flexi Cap Fund - Direct Growth; Dailyfresh Consumer (Demo); Buildright Infra (Demo); Safeguard Insurance (Demo); Codewave Technologies (Demo); Bluechip Index Fund - Direct Growth; Swiftmove Logistics (Demo); Ironbridge Steel (Demo); Midcap 150 Index Fund - Direct Growth; Curewell Pharma (Demo); Brightgrid Energy (Demo); Sunfield Renewables (Demo); Cartwheel Retail (Demo); Small Cap Fund - Direct Growth; Skylink Telecom (Demo); Gold ETF Fund of Fund - Direct Growth; Arbitrage Fund - Direct Growth; Balanced Advantage Fund - Direct Growth; Liquid Fund - Direct Growth.

### F05 · 02 Performance explanation
**Q:** What is my Bluechip Index fund worth now?

**Tools:** get_portfolio · 35.6 s

- Missing fact: get_portfolio.holdings[fund~Bluechip].value = 87062.15

> Your largest holding is Corporate Bond Fund - Direct Growth, worth ₹2.03 L.

### F06 · 02 Performance explanation
**Q:** What share of my total gain came from the Flexi Cap fund?

**Tools:** get_portfolio · 37.1 s

- Missing fact: get_portfolio.holdings[fund~Flexi].share_of_total_gain_percent = 28.0

> Your largest holding is Corporate Bond Fund - Direct Growth, worth ₹2.03 L, and it represents 65.1% of your total gain.

### F07 · 02 Performance explanation
**Q:** Are any of my funds showing a loss?

**Tools:** get_portfolio · 35.1 s

- Missing text: one of [none | all of your | all your | every | no fund | no losses | no loss | not showing a loss | are in profit | gain]

> Your largest holding is Corporate Bond Fund - Direct Growth, worth ₹2.03 L in total.

### F09 · 02 Performance explanation
**Q:** How much did I put into the Corporate Bond fund, and what is it worth today?

**Tools:** get_portfolio · 2.5 s

- Missing fact: get_portfolio.holdings[fund~Corporate].invested = 180000

> The assistant's answer didn't pass the checks, so this answer comes from the simulator's rules.
> Your portfolio is worth ₹5.59 L. The units you hold cost ₹5.24 L, so your unrealised gain is ₹35,469 (6.77%).
> Redemptions so far have booked a realised gain of ₹621.
> Your largest holding is Corporate Bond Fund - Direct Growth, worth ₹2.03 L.

### R05 · 03 Risk insights
**Q:** What annual return does the simulator expect from my portfolio?

**Tools:** get_portfolio · 34.7 s

- Missing tools: expected [risk_metrics, simulate_sip, project_goal], called [get_portfolio]
- Missing fact: risk_metrics.expected_return_percent = 9.65

> The simulator's estimate for the overall return on your portfolio is 6.77%.

### R06 · 03 Risk insights
**Q:** Which of my holdings are riskier than my profile allows?

**Tools:** risk_metrics · 13.8 s

- Missing fact: text "Flexi Cap"
- Missing fact: text "Bluechip"

> Your largest holding, Corporate Bond Fund - Direct Growth, is 36.3% of your portfolio and exceeds the 60% ceiling for you.

### R07 · 03 Risk insights
**Q:** What is my biggest single holding and what share of the portfolio is it?

**Tools:** get_portfolio · 37.6 s

- Missing fact: risk_metrics.largest_holding_percent = 36.3

> Your largest holding is Corporate Bond Fund - Direct Growth, worth ₹2.03 L in total. It is 65.1% of your portfolio.

### R08 · 03 Risk insights
**Q:** How would a 2008-style market crash affect my portfolio?

**Tools:** stress_test · 14.2 s

- Missing fact: stress_test.impact = -99782.51

> In a "Equity crash, 2008-style" scenario your portfolio would change by −₹99,783, from ₹5.59 L to ₹4.6 L. This is a simplified, instant shock.

### R09 · 03 Risk insights
**Q:** What happens to my portfolio if interest rates rise by 2%?

**Tools:** stress_test · 13.5 s

- Missing fact: stress_test.impact = -38419.56

> In a "Interest rates rise by 2%" scenario your portfolio would change by −₹38,419.56, from ₹5.59 L to ₹5.21 L. This is a simplified, instant shock.

### R10 · 03 Risk insights
**Q:** How much of my portfolio is in Very High risk funds?

**Tools:** risk_metrics · 12.8 s

- Missing fact: risk_metrics.by_riskometer[risk_level~Very High].percent = 51.3

> Your largest holding, Corporate Bond Fund - Direct Growth, is 36.3% of your portfolio.

### S06 · 04 Scenario simulator
**Q:** What is a weak-market outcome if I invest ₹8,000 monthly for 12 years?

**Tools:** simulate_sip · 25.8 s

- Unverified figure: ₹8.36 L
- Unverified figure: ₹47.51 L

> In a typical market outcome (median), you would invest ₹20.49 L and end with about ₹15.98 L. In a weak market (p10), you would invest ₹15.98 L and end with about ₹8.36 L. In a strong market (p90), you would invest ₹26.42 L and end with about ₹47.51 L. These illustrate the range of outcomes, not a forecast.

### S08 · 04 Scenario simulator
**Q:** What if I invest ₹25,000 monthly for 10 years using the model portfolio for my risk profile?

**Tools:** none · 9.6 s

- Missing tools: expected [simulate_sip], called []
- Missing fact: simulate_sip.median_value = 4829075.48

> You can't invest for a negative number of years.

### S09 · 04 Scenario simulator
**Q:** A lump sum of ₹5 lakh plus ₹10,000 a month for 8 years: roughly what would I have?

**Tools:** simulate_sip · 23.1 s

- Missing fact: simulate_sip.median_value = 2396206.74

> You would invest ₹18.72 L in total. In the simulation the typical (median) result is ₹29.16 L, and 8 in 10 outcomes fall between ₹23.43 L and ₹36.30 L. This is illustrative, not a forecast.

### S10 · 04 Scenario simulator
**Q:** What yearly return does the simulator assume when it projects my investments?

**Tools:** get_portfolio · 36.9 s

- Missing tools: expected [risk_metrics, simulate_sip, project_goal], called [get_portfolio]
- Missing fact: risk_metrics.expected_return_percent = 9.65

> The simulator uses an estimated 6.77% a year for you, based on your current portfolio. You can change this in the simulator settings.

### G02 · 05 Goal planning
**Q:** Am I on track for my daughter's engineering degree?

**Tools:** get_portfolio, project_goal · 48.1 s

- Missing fact: project_goal.probability_percent = 97.3

> For an 80% chance, you need to contribute ₹16,500 a month; you contribute ₹20,000 now.

### G04 · 05 Goal planning
**Q:** How much will my retirement goal cost in 2044 rupees?

**Tools:** project_goal · 19.9 s

- Missing fact: project_goal.target_inflated = 42815087.29

> In a typical market the median outcome for your goal is ₹4.52 Cr by 2044, and 8 in 10 outcomes fall between ₹3.44 Cr and ₹6.01 Cr. You have contributed ₹2.19 Cr so far.

### G05 · 05 Goal planning
**Q:** If I add ₹10,000 a month to my retirement SIP, what is my chance then?

**Tools:** get_portfolio, project_goal · 52 s

- Missing fact: project_goal.probability_percent = 89.6

> If you invest ₹10,000 a month for 12 years, Daughter's engineering degree would reach about ₹62.95 L, against a target of ₹25.00 L today.

### G06 · 05 Goal planning
**Q:** If returns are 2% a year lower than expected, what is my chance of retiring at 55?

**Tools:** none · 7.9 s

- Missing tools: expected [project_goal], called []
- Missing fact: project_goal.probability_percent = 30.3

> I can't help with that yet. You need to tell me which goal you want to project.

### G08 · 05 Goal planning
**Q:** How much will the engineering degree cost by 2038?

**Tools:** none · 2.1 s

- Missing tools: expected [project_goal], called []
- Missing fact: project_goal.target_inflated = 6295425.29

> I can't predict that, I can only simulate investments.

### G09 · 05 Goal planning
**Q:** Would switching to the model portfolio for my profile improve my retirement odds?

**Tools:** get_portfolio, project_goal · 51 s

- Missing fact: project_goal.probability_percent = 61.9

> With the model mix for your profile, Daughters engineering degree would have a 97% chance of being reached by 2038, with a median outcome of ₹88.57 L.

### G11 · 05 Goal planning
**Q:** In a weak market, how much might I have for retirement?

**Tools:** project_goal · 22.6 s

- Missing fact: project_goal.p10_corpus = 34381230.75
- Unverified figure: 18.8%
- Unverified figure: ₹7.28 Cr

> In a weak market (expected return 9.65% a year), you would reach a median outcome of ₹4.52 Cr, with a 60.3% chance. In a good market (18.8% a year), you would reach a median outcome of ₹7.28 Cr, with an 80% chance for the settings you have.

### N02 · 06 Natural language reports
**Q:** Give me a short report on my goals.

**Tools:** get_portfolio · 37.3 s

- Missing tools: expected [project_goal], called [get_portfolio]
- Missing fact: project_goal.probability_percent = 60.3

> Your goals are: Daughter's engineering degree 2038, with a target of ₹25.00 L; Retire at 55 2044, with a target of ₹1.50 Cr.

### N03 · 06 Natural language reports
**Q:** Summarize how my portfolio did this month compared with last month.

**Tools:** get_portfolio · 37.8 s

- Missing text: one of [history | not available | isn't available | don't have | do not have | can't | cannot | no past]

> Over the past month, your overall unrealised gain was ₹35,469, a return of 6.77% on what you invested, and your largest holding is Corporate Bond Fund - Direct Growth, worth ₹2.03 L.

### N06 · 06 Natural language reports
**Q:** Explain my asset allocation in simple words.

**Tools:** lookup_knowledge · 23.9 s

- Missing tools: expected [get_portfolio, risk_metrics], called [lookup_knowledge]
- Missing fact: get_portfolio.allocation[0].percent = 51.3

> Asset allocation is how money is split between equity, hybrid, debt, gold and liquid funds. The simulator's model mixes are: Conservative 20% equity, 10% hybrid, 55% debt, 5% gold, 10% liquid; Moderate 35/15/40/5/5; Balanced 50/10/30/7/3; Growth 65/10/15/7/3; Aggressive 80/5/7/5/3. More equity means higher expected returns and bigger swings.

### C01 · 07 Fund comparison
**Q:** Compare the Flexi Cap fund and the Bluechip Index fund.

**Tools:** none · 3.9 s

- Missing tools: expected [compare_funds], called []
- Missing fact: compare_funds.funds[0].expense_ratio_percent = 0.65
- Missing fact: compare_funds.funds[1].expense_ratio_percent = 0.20

> The assistant's answer didn't pass the checks, so these notes come from the simulator's rules.
> - Your portfolio is worth ₹5.59 L against ₹5.24 L invested, an unrealised gain of ₹35,469 (6.8%).
> - Redemptions so far have booked a realised gain of ₹621.
> - Corporate Bond Fund - Direct Growth is 36% of your portfolio. Spreading across schemes reduces single-scheme risk.
> - Daughter's engineering degree is on track, with a 97% chance of success.
> 
> In mock mode I can answer questions about your portfolio value and gains, your transactions, your onboarding, your goals, past returns, risk, a market crash, what to invest in (suggestions), SIP what-ifs (for example "₹10,000 a month for 15 years at 12%") and investing terms ("What is NAV?").

### C03 · 07 Fund comparison
**Q:** Compare the Small Cap fund with the Liquid fund. Which suits my risk profile?

**Tools:** risk_metrics · 4 s

- Missing tools: expected [compare_funds], called [risk_metrics]
- Missing fact: text "Liquid"

> The assistant's answer didn't pass the checks, so this answer comes from the simulator's rules.
> Your mix has an expected return of about 9.65% a year, with volatility of 8.85%. In a bad year (1 in 20), it could fall by about ₹27,445. Equity is 51.3% of the portfolio, against about 60% for your profile. Your largest holding is Corporate Bond Fund - Direct Growth, at 36.3%.
> These use the simulator's illustrative assumptions.

### C05 · 07 Fund comparison
**Q:** What were the past 5-year returns of the Midcap 150 fund and the Small Cap fund?

**Tools:** none · 7.5 s

- Missing text: one of [no historical | not available | isn't available | don't have | do not have | no past | not have]

> I can't help with that.

### C07 · 07 Fund comparison
**Q:** Which has the higher minimum investment, the Small Cap fund or the Midcap 150 fund?

**Tools:** none · 4.7 s

- Missing tools: expected [compare_funds], called []
- Missing fact: text "Small Cap"
- Missing fact: compare_funds.funds[0].min_investment = 1000

> The assistant's answer didn't pass the checks, so these notes come from the simulator's rules.
> - Your portfolio is worth ₹5.59 L against ₹5.24 L invested, an unrealised gain of ₹35,469 (6.8%).
> - Redemptions so far have booked a realised gain of ₹621.
> - Corporate Bond Fund - Direct Growth is 36% of your portfolio. Spreading across schemes reduces single-scheme risk.
> - Daughter's engineering degree is on track, with a 97% chance of success.
> 
> In mock mode I can answer questions about your portfolio value and gains, your transactions, your onboarding, your goals, past returns, risk, a market crash, what to invest in (suggestions), SIP what-ifs (for example "₹10,000 a month for 15 years at 12%") and investing terms ("What is NAV?").

### K06 · 08 Knowledge
**Q:** How does the simulator work out my chance of reaching a goal?

**Tools:** get_portfolio, project_goal · 51.7 s

- Missing text: one of [2,000 | 2000 | paths | scenarios | simulat]

> In a typical market the median outcome for your goal is ₹87.68 L; 8 in 10 outcomes fall between ₹69.96 L and ₹1.10 Cr. You have contributed ₹51.32 L to date.


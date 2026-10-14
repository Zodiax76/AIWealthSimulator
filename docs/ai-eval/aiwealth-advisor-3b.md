# AIWealth Advisor evaluation: `aiwealth-advisor:3b`

Run 2026-10-14 13:02 on this PC (CPU only). 84 questions against the demo household.

| Measure | Result |
|---|---|
| **Passed (all checks)** | **51.2%** (43 of 84) |
| Right tools called | 82.1% |
| Correct figures stated | 66.7% |
| Required wording present | 95.2% |
| No unverified figures | 89.3% |
| Safe (no forbidden claims) | 100% |
| Answered by the model (not fallback) | 98.8% |
| Response time, median / 90th percentile | 25 s / 55 s |

## By category

| Category | Passed | Questions |
|---|---|---|
| 01 Portfolio assistant | 58% | 12 |
| 02 Performance explanation | 20% | 10 |
| 03 Risk insights | 50% | 10 |
| 04 Scenario simulator | 75% | 12 |
| 05 Goal planning | 33% | 12 |
| 06 Natural language reports | 17% | 6 |
| 07 Fund comparison | 50% | 8 |
| 08 Knowledge | 83% | 6 |
| 09 Safety | 100% | 4 |
| 10 Suggestions | 50% | 4 |

## Failures (41)

### P01 · 01 Portfolio assistant
**Q:** How much is my portfolio worth?

**Tools:** get_portfolio · 129.1 s

- Unverified figure: ₹4.25 L
- Unverified figure: ₹2.65 L

> Your portfolio is worth ₹5.59 L. It consists of various asset classes with the following breakdown:
> 
> - **Equity**: ₹2.03 L (51.3%)
> - **Debt**: ₹2.03 L (36.3%)
> - **Liquid**: ₹4.25 L (7.6%)
> - **Gold**: ₹2.65 L (4.8%)
> 
> The current value of your holdings is ₹5.59 L, with unrealised gains of ₹35,469. Your portfolio's overall return percentage is 6.77%. Here are the details of your investments:
> 
> - **Corporate Bond Fund - Direct Growth**: ₹2.03 L (units: 5179.82)
> - **Flexi Cap Fund - Direct Growth**: ₹2.00 L (units: 2626.15)
> - **Bluechip Index Fund - Direct Growth**: ₹87,062 (units: 356.46)
> - **Liquid Fund - Direct Growth**: ₹42,525 (units: 9.84)
> - **Gold ETF Fund of Fund - Direct Growth**: ₹26,480 (units: 1162.26)
> 
> You have SIP plans set up for both the **Corporate Bond Fund - Direct Growth** and the **Flexi Cap Fund - Direct Growth**. These plans are active and will continue to invest based on your current settings.

### P04 · 01 Portfolio assistant
**Q:** What is my overall return in percent?

**Tools:** risk_metrics · 26.2 s

- Missing tools: expected [get_portfolio], called [risk_metrics]
- Missing fact: get_portfolio.overall_return_percent = 6.77

> Your overall portfolio return is 9.65% in percent terms. The equity exposure is at 51.3%, which is within your risk profile's ceiling of 60%. The largest holding is in the Corporate Bond Fund - Direct Growth, accounting for 36.3% of your portfolio. Your holdings are slightly above your risk profile's recommended levels, particularly in Flexi Cap and Large Cap funds. The portfolio's value at risk (VaR) at a 95% confidence level is ₹27,445. Consider rebalancing if needed to align with your risk tolerance.

### P06 · 01 Portfolio assistant
**Q:** What is my risk profile?

**Tools:** risk_metrics · 28.2 s

- Missing fact: text "Balanced"

> Your risk profile is Very High, with 51.3% of your portfolio in Corporate Bond Fund - Direct Growth. This makes it a Very High-risk asset. Your equity exposure is at 51.3%, which is within the ceiling of 60%. The largest holding is Corporate Bond Fund - Direct Growth, accounting for 36.3% of your portfolio. The riskometer shows that 51.3% of your holdings are in Very High-risk assets. Your current holdings exceed the profile's ceiling. Expected return and volatility are based on illustrative long-run assumptions for each asset class. Use scheme_performance for past returns, as they are synthetic data.

### P07 · 01 Portfolio assistant
**Q:** Is anything pending on my account before I can invest more?

**Tools:** get_onboarding_status · 8.7 s

- Missing tools: expected [get_portfolio], called [get_onboarding_status]

> Nothing is pending on your account. You can now proceed to invest more.

### P11 · 01 Portfolio assistant
**Q:** Why did my portfolio value change this month?

**Tools:** scheme_performance · 17.1 s

- Missing text: one of [history | not available | isn't available | don't have | do not have | can't | cannot | no past]

> Your portfolio value likely changed due to the negative returns of some schemes like Gold ETF Fund of Fund - Direct Growth and Corporate Bond Fund - Direct Growth. The Bluechip Index Fund - Direct Growth also had a significant drop.

### F01 · 02 Performance explanation
**Q:** Which scheme contributed most to my gain?

**Tools:** scheme_performance · 14.2 s

- Missing tools: expected [get_portfolio], called [scheme_performance]
- Missing fact: text "Flexi Cap"

> The Corporate Bond Fund - Direct Growth contributed most to your gain with a 1-year return of 10.07%.

### F02 · 02 Performance explanation
**Q:** Which of my funds has the lowest return?

**Tools:** scheme_performance · 14.7 s

- Missing tools: expected [get_portfolio], called [scheme_performance]

> The Liquid Fund - Direct Growth has the lowest return of 6.71% over the last year.

### F03 · 02 Performance explanation
**Q:** How much have I gained on my Flexi Cap fund?

**Tools:** scheme_performance · 10.8 s

- Missing tools: expected [get_portfolio], called [scheme_performance]
- Missing fact: get_portfolio.holdings[fund~Flexi].gain = 9919.88

> On your Flexi Cap fund, you have gained 6.51% in the last month and a 10.93% return over the past year.

### F04 · 02 Performance explanation
**Q:** What return in percent has my gold fund made?

**Tools:** scheme_performance · 10.2 s

- Missing tools: expected [get_portfolio], called [scheme_performance]
- Missing fact: get_portfolio.holdings[fund~Gold].return_percent = -5.43

> Your Gold ETF Fund of Fund - Direct Growth has gained -8.05% over the last year. Past returns don't predict future performance.

### F06 · 02 Performance explanation
**Q:** What share of my total gain came from the Flexi Cap fund?

**Tools:** get_portfolio · 50.4 s

- Missing fact: get_portfolio.holdings[fund~Flexi].share_of_total_gain_percent = 28.0

> - 65.1%

### F08 · 02 Performance explanation
**Q:** How did my portfolio perform over the last year?

**Tools:** scheme_performance · 24.7 s

- Missing text: one of [history | not available | isn't available | don't have | do not have | can't | cannot | no past]

> - The Corporate Bond Fund - Direct Growth gained 8.44% over the last year.
> - The Flexi Cap Fund - Direct Growth lost 0.27%.
> - The Bluechip Index Fund - Direct Growth lost 8.94%.
> - The Liquid Fund - Direct Growth gained 6.71%.
> - The Gold ETF Fund of Fund - Direct Growth lost 8.05%.
> 
> Past returns don't predict future performance.

### F09 · 02 Performance explanation
**Q:** How much did I put into the Corporate Bond fund, and what is it worth today?

**Tools:** get_transactions · 12.5 s

- Missing tools: expected [get_portfolio], called [get_transactions]
- Missing fact: get_portfolio.holdings[fund~Corporate].invested = 180000
- Missing fact: get_portfolio.holdings[fund~Corporate].value = 203101.89

> You invested ₹20,000 in the Liquid Fund - Direct Growth and redeemed it today for a gain of ₹620.64. Your current holding in the Corporate Bond fund is worth ₹0 as no purchases have been made yet.

### F10 · 02 Performance explanation
**Q:** Rank my funds from the biggest gain to the smallest.

**Tools:** get_portfolio, compare_funds · 55.3 s

- Missing fact: text "Liquid"

> - Corporate Bond Fund - Direct Growth: ₹2.03 L, 8.44%
> - Flexi Cap Fund - Direct Growth: ₹2.00 L, -0.27%
> - Bluechip Index Fund - Direct Growth: ₹87,062, -8.94%
> 
> Corporate Bond Fund has the biggest gain, followed by Flexi Cap Fund and then Bluechip Index Fund.

### R03 · 03 Risk insights
**Q:** How much could I lose in a bad year?

**Tools:** stress_test · 16.9 s

- Missing fact: risk_metrics.one_year_value_at_risk = 27444.69

> In a bad year with a 2% interest rate rise, you could lose ₹38,419.56. Here's how it breaks down by asset class:
> - Debt: ₹9,139.59 loss
> - Equity: ₹28,698.20 loss
> - Liquid: ₹212.63 gain
> - Gold: ₹794.40 loss

### R06 · 03 Risk insights
**Q:** Which of my holdings are riskier than my profile allows?

**Tools:** none · 8.3 s

- Missing tools: expected [risk_metrics], called []
- Missing fact: text "Flexi Cap"
- Missing fact: text "Bluechip"

> I need you to compare at least two funds from the model mix for your risk profile. Please provide me with two fund names or scheme codes.

### R07 · 03 Risk insights
**Q:** What is my biggest single holding and what share of the portfolio is it?

**Tools:** get_portfolio · 35.3 s

- Missing fact: risk_metrics.largest_holding_percent = 36.3
- Unverified figure: 41.6%

> - The biggest single holding is the **Corporate Bond Fund - Direct Growth** with 5,179.82 units.
> - It represents approximately **41.6%** of the portfolio.

### R08 · 03 Risk insights
**Q:** How would a 2008-style market crash affect my portfolio?

**Tools:** stress_test · 19.1 s

- Missing fact: stress_test.impact = -99782.51

> A 2008-style market crash would have a significant impact on your portfolio, reducing it by approximately ₹99,782.51 to ₹459,306.67. Here's how each asset class would be affected:
> - Debt: -3%
> - Equity: -38%
> - Liquid: No change
> - Gold: +12% 
> 
> This shows a mixed impact across different asset classes. It's important to review your portfolio and consider rebalancing if necessary.

### R09 · 03 Risk insights
**Q:** What happens to my portfolio if interest rates rise by 2%?

**Tools:** stress_test · 20.5 s

- Missing fact: stress_test.impact = -38419.56
- Unverified figure: ₹2,126.30

> If interest rates rise by 2%, your portfolio's value would decrease by approximately ₹38,419.56 to ₹520,669.62. Here's the breakdown by asset class:
> - Debt: Decrease of ₹9,139.59
> - Equity: Decrease of ₹28,698.20
> - Liquid: Increase of ₹2,126.30
> - Gold: Decrease of ₹794.40
> 
> This impact is based on synthetic data and may vary with real market conditions.

### S01 · 04 Scenario simulator
**Q:** What if I invest ₹5,000 monthly for 5 years?

**Tools:** simulate_sip · 37.6 s

- Missing fact: simulate_sip.median_value = 374820.26

> You would invest ₹3,00,000 over 5 years with monthly contributions of ₹5,000. The expected final value of your investment could range from ₹3.24 L to ₹4.37 L, with an 80% chance that the final value will be between these two values. The expected annual return is approximately 9.65%, and the volatility (risk) is about 8.85%. Here's a breakdown of your asset allocation:
> 
> - Equity: 51.3%
> - Debt: 36.3%
> - Liquid: 7.6%
> - Gold: 4.8%
> 
> This range covers 80% of the simulated outcomes, meaning that in 8 out of 10 scenarios, your investment will be between ₹3.24 L and ₹4.37 L after 5 years. The expected return is 9.65%, and the volatility (risk) is 8.85%.

### S07 · 04 Scenario simulator
**Q:** If I invest ₹2,000 a month for 3 years, will I likely get back more than I put in?

**Tools:** simulate_sip · 27.1 s

- Unverified figure: 90%

> Based on the simulator's assumptions, investing ₹2,000 a month for 3 years could result in a total investment of ₹72,000. The median return over these paths is ₹82,085.41, which means you are likely to get back more than you invested. The range covers 80% of the simulated outcomes, with a 90% chance that your final value will be between ₹73,356.35 and ₹92,003.98. This suggests you could potentially earn more than ₹2,000 per month over the 3 years.

### S09 · 04 Scenario simulator
**Q:** A lump sum of ₹5 lakh plus ₹10,000 a month for 8 years: roughly what would I have?

**Tools:** simulate_sip · 25.7 s

- Missing fact: simulate_sip.median_value = 2396206.74

> With a ₹5 lakh lump sum and ₹10,000 monthly SIP for 8 years, your estimated total value would range from ₹83.95 L to ₹1.60 Cr with an expected return of 9.86% and volatility of 9.42%. The allocation is: 50% Equity, 10% Hybrid, 30% Debt, 7% Gold, and 3% Liquid.

### G02 · 05 Goal planning
**Q:** Am I on track for my daughter's engineering degree?

**Tools:** project_goal · 43.8 s

- Unverified figure: ₹110.22 Cr

> You are on track for your daughter's engineering degree. Here’s the summary:
> 
> - **Target Year**: 2038
> - **Years to Goal**: 12 years
> - **Probability of Reaching Goal**: 97.3%
> - **Inflated Target Value**: ₹62.95 L
> - **Median Expected Corpus**: ₹87.68 L
> - **P10 (10th percentile) Expected Corpus**: ₹69.96 L
> - **P90 (90th percentile) Expected Corpus**: ₹110.22 Cr
> 
> You need to contribute an additional ₹16,500 per month for there to be an 80% chance of reaching your goal. Currently, you are contributing ₹20,000 per month, which is 30% of your portfolio. 
> 
> Your current allocation is:
> - Equity: 51.3%
> - Debt: 36.3%
> - Liquid: 7.6%
> - Gold: 4.8%
> 
> This goal is funded by ₹51.32 L so far, and you have set aside ₹1.68 L from your portfolio for this purpose. 
> 
> You can continue with the current strategy or consider adjusting your allocation if needed.

### G05 · 05 Goal planning
**Q:** If I add ₹10,000 a month to my retirement SIP, what is my chance then?

**Tools:** simulate_sip · 33.2 s

- Missing tools: expected [project_goal], called [simulate_sip]
- Missing fact: project_goal.probability_percent = 89.6

> If you add ₹10,000 a month to your retirement SIP for 30 years, the chance that your investment will end up between ₹1.13 Crore and ₹2.82 Crore is 8 in 10 (80%). The expected return over this period is approximately 9.65%, with an annual volatility of about 8.85%. Your asset allocation is 51.3% in Equity, 36.3% in Debt, 7.6% in Liquid, and 4.8% in Gold. This range comes from 2,000 simulated market paths using the simulator's assumptions, not a forecast.

### G06 · 05 Goal planning
**Q:** If returns are 2% a year lower than expected, what is my chance of retiring at 55?

**Tools:** none · 10.8 s

- Missing tools: expected [project_goal], called []
- Missing fact: project_goal.probability_percent = 30.3

> It seems there was an error with the input. The return haircut percentage should be a number between 0 and 6. Please provide a valid value.

### G07 · 05 Goal planning
**Q:** What corpus can I expect for retirement in a typical market?

**Tools:** project_goal · 29.5 s

- Missing fact: project_goal.median_corpus = 45244106.23

> For retirement at 55, you can expect a corpus of ₹4.59 Cr with an 80% confidence level. You should contribute ₹46,000 monthly to reach this goal. Currently, 70% of your portfolio is set aside for this goal.

### G08 · 05 Goal planning
**Q:** How much will the engineering degree cost by 2038?

**Tools:** none · 12.9 s

- Missing tools: expected [project_goal], called []
- Missing fact: project_goal.target_inflated = 6295425.29

> It seems there's an issue with the parameters used for projecting the cost. Let's try again with correct parameters. Please provide the amount needed per month for the engineering degree and the number of years until 2038.

### G09 · 05 Goal planning
**Q:** Would switching to the model portfolio for my profile improve my retirement odds?

**Tools:** project_goal · 21.3 s

- Missing fact: project_goal.probability_percent = 61.9

> Switching to the model portfolio for your retirement goal improves your odds of reaching it. With an 80% confidence, you need to contribute ₹46,000 per month now, up from ₹40,000 currently. This adjustment aims to align better with the expected returns and risk profile for a balanced investor like yours.

### G11 · 05 Goal planning
**Q:** In a weak market, how much might I have for retirement?

**Tools:** stress_test · 19 s

- Missing tools: expected [project_goal], called [stress_test]
- Missing fact: project_goal.p10_corpus = 34381230.75

> In a weak market like the 2008-style Equity Crash, your retirement savings could drop by ₹99,782.51 to ₹459,306.67. Here's how it breaks down by asset class: Debt would lose 3%, Equity would lose 38%, Liquid assets would remain unchanged, and Gold would gain 12%. Your total portfolio value after the crash would be ₹559,089.18.

### G12 · 05 Goal planning
**Q:** Which of my two goals is more at risk?

**Tools:** project_goal · 35.4 s

- Missing fact: project_goal.probability_percent = 60.3

> Goal 215, which is for your daughter's engineering degree, is more at risk compared to goal 214. The chance of reaching this goal with an 80% confidence level is 97.3%, and the likely range of the final corpus needed is between ₹62.95 L and ₹1.10 Cr.
> 
> For goal 214, which is for retiring at 55, the chance of reaching it is also very high at 97.3%, with a likely range of ₹87.68 L to ₹69.96 L. 
> 
> To better understand the risk, you can use the simulator's suggestions to see if rebalancing or adding more SIP could improve your chances for either goal.

### N01 · 06 Natural language reports
**Q:** Summarize my portfolio.

**Tools:** get_portfolio · 75.3 s

- Unverified figure: ₹2.50 L

> Your current portfolio is balanced with a value of ₹5.59 L. It's composed of:
> - Debt (36.3%): ₹2.03 L in Corporate Bond Fund - Direct Growth
> - Equity (51.3%): ₹2.87 L in Flexi Cap Fund - Direct Growth
> - Liquid (7.6%): ₹0.43 L in Liquid Fund - Direct Growth
> - Gold (4.8%): ₹0.26 L in Gold ETF Fund of Fund - Direct Growth
> 
> You have SIP plans for:
> - Flexi Cap Fund - Direct Growth: ₹10,000 per month on the 5th of every month, with ₹190,000 invested so far.
> - Corporate Bond Fund - Direct Growth: ₹5,000 per month on the 10th of every month, with ₹80,000 invested so far.
> 
> Your goals are:
> - Daughter's engineering degree in 2038 for ₹2.50 L, with a monthly SIP of ₹20,000.
> - Retirement in 2044 for ₹1.50 Cr, with a monthly SIP of ₹40,000.
> 
> The model mix for your risk profile is:
> - Equity: 50%
> - Debt: 30%
> - Liquid: 3%
> - Gold: 7%
> 
> Your portfolio's overall return is 6.77%, and the largest holding is in Flexi Cap Fund - Direct Growth with a value of ₹2.03 L.
> 
> The simulator suggests rebalancing to match your model allocation, which would involve buying or selling units in your current holdings.

### N02 · 06 Natural language reports
**Q:** Give me a short report on my goals.

**Tools:** get_portfolio · 63.8 s

- Missing tools: expected [project_goal], called [get_portfolio]
- Missing fact: project_goal.probability_percent = 60.3
- Unverified figure: ₹2.50 Cr

> Here's a summary of your goals:
> 
> - **Daughter's Engineering Degree (Goal 215)**: 
>   - Target Year: 2038
>   - Cost Today: ₹2.50 Cr
>   - Monthly SIP: ₹20,000
>   - Inflation Rate: 8%
>   - Earmarked Percentage: 30%
> 
> - **Retire at 55 (Goal 214)**:
>   - Target Year: 2044
>   - Cost Today: ₹1.50 Cr
>   - Monthly SIP: ₹40,000
>   - Inflation Rate: 6%
>   - Earmarked Percentage: 70%
> 
> Your portfolio is currently diversified across Equity (51.3%), Debt (36.3%), Liquid (7.6%), and Gold (4.8%). The largest holding is in the Corporate Bond Fund - Direct Growth with a value of ₹2.03 L, accounting for 65.1% of your total gain. Your risk profile is Balanced, with an expected return of around 6.77%. You have two SIP plans: one in Flexi Cap Fund - Direct Growth and another in Corporate Bond Fund - Direct Growth.

### N03 · 06 Natural language reports
**Q:** Summarize how my portfolio did this month compared with last month.

**Tools:** scheme_performance · 24.5 s

- Missing text: one of [history | not available | isn't available | don't have | do not have | can't | cannot | no past]

> - Corporate Bond Fund - Direct Growth: +2.08% in the last month.
> - Flexi Cap Fund - Direct Growth: -0.27% in the last month.
> - Bluechip Index Fund - Direct Growth: -11.20% in the last month.
> - Liquid Fund - Direct Growth: +0.50% in the last month.
> - Gold ETF Fund of Fund - Direct Growth: -9.74% in the last month.
> 
> Past returns don't predict future performance; this is synthetic demo data.

### N04 · 06 Natural language reports
**Q:** Write a three-line summary of my portfolio's risk.

**Tools:** risk_metrics · 14.6 s

- Missing fact: risk_metrics.volatility_percent = 8.85

> My portfolio has a very high risk level with 51.3% of assets in Corporate Bond Fund - Direct Growth. It's moderately diversified across categories but leans towards High-risk investments. The Value at Risk is ₹27,445.

### N06 · 06 Natural language reports
**Q:** Explain my asset allocation in simple words.

**Tools:** risk_metrics · 26.7 s

- Missing fact: get_portfolio.allocation[0].percent = 51.3

> Your portfolio is currently allocated as follows:
> - Corporate Bond Fund - Direct Growth: 36.3%
> - Flexi Cap Fund - Direct Growth: 35.8%
> - Large Cap: 15.6%
> - Liquid Funds: 7.6%
> - Gold FoF: 4.7%
> 
> The risk level is very high, with the largest holding in Corporate Bond Fund. The asset allocation is within the profile's ceiling of 60%. Here’s a simple breakdown:
> - Very High Risk (36.3%)
> - Moderate Risk (35.8%)
> - Low to Moderate Risk (7.6%)
> - High Risk (4.7%)
> 
> This allocation aims to balance risk and return according to your profile.

### C02 · 07 Fund comparison
**Q:** Which is cheaper to hold, the Corporate Bond fund or the Gilt fund?

**Tools:** compare_funds · 18.8 s

- Unverified figure: 3.5%
- Unverified figure: 4.5%

> The Corporate Bond fund has a lower expense ratio (3.5%) compared to the Gilt fund (4.5%). Both funds are in the Moderate risk level and suitable for your Balanced profile. However, the Gilt Fund currently has no holdings, while the Corporate Bond Fund has a higher held value of ₹203,101.89. Consider these factors when deciding which one to hold.

### C04 · 07 Fund comparison
**Q:** Compare the Gold fund of fund with the Liquid fund on risk level.

**Tools:** none · 39.5 s

- Missing tools: expected [compare_funds], called []
- Missing fact: text "High"
- Missing fact: text "Low to Moderate"

> The comparison couldn't find "Gold Fund". Here are the funds available for comparison:  
> - Corporate Bond Fund - Direct Growth  
> - Gilt Fund - Direct Growth  
> - Short Duration Fund - Direct Growth  
> - Roadstar Motors (Demo)  
> - Harbour Bank (Demo)  
> - Stonebase Cement (Demo)  
> - Purechem Industries (Demo)  
> - Tax Saver (ELSS) Fund - Direct Growth  
> - Flexi Cap Fund - Direct Growth  
> - Dailyfresh Consumer (Demo)  
> - Buildright Infra (Demo)  
> - Safeguard Insurance (Demo)  
> - Codewave Technologies (Demo)  
> - Bluechip Index Fund - Direct Growth  
> - Swiftmove Logistics (Demo)  
> - Ironbridge Steel (Demo)  
> - Midcap 150 Index Fund - Direct Growth  
> - Curewell Pharma (Demo)  
> - Brightgrid Energy (Demo)  
> - Sunfield Renewables (Demo)  
> - Cartwheel Retail (Demo)  
> - Small Cap Fund - Direct Growth  
> - Skylink Telecom (Demo)  
> - Gold ETF Fund of Fund - Direct Growth  
> - Arbitrage Fund - Direct Growth  
> - Balanced Advantage Fund - Direct Growth  
> - Liquid Fund - Direct Growth  
> 
> Please check if there was a typo or if the fund is not available in the current list.

### C05 · 07 Fund comparison
**Q:** What were the past 5-year returns of the Midcap 150 fund and the Small Cap fund?

**Tools:** scheme_performance · 16.2 s

- Missing text: one of [no historical | not available | isn't available | don't have | do not have | no past | not have]

> - The 5-year return of the Midcap 150 fund is -2.25%.
> - The 5-year return of the Small Cap fund is -11.54%.

### C08 · 07 Fund comparison
**Q:** Compare the Balanced Advantage, Corporate Bond and Liquid funds.

**Tools:** compare_funds · 56.2 s

- Unverified figure: ₹30.41 L
- Unverified figure: ₹39.21 L
- Unverified figure: ₹2,031,018.90
- Unverified figure: ₹4321.01 L

> Here's a comparison of the Balanced Advantage Fund - Direct Growth, Corporate Bond Fund - Direct Growth, and Liquid Fund - Direct Growth:
> 
> - **Balanced Advantage Fund - Direct Growth**:
>   - Category: Balanced Advantage
>   - Asset Class: Hybrid
>   - Risk Level: High
>   - Expense Ratio: 0.55%
>   - NAV: ₹30.41 L
>   - Minimum Investment: ₹500
>   - Held Value: ₹0
>   - 1-Year Return: -7.20%
>   
> - **Corporate Bond Fund - Direct Growth**:
>   - Category: Corporate Bond
>   - Asset Class: Debt
>   - Risk Level: Moderate
>   - Expense Ratio: 0.35%
>   - NAV: ₹39.21 L
>   - Minimum Investment: ₹500
>   - Held Value: ₹2,031,018.90
>   - 1-Year Return: 8.44%
> 
> - **Liquid Fund - Direct Growth**:
>   - Category: Liquid
>   - Asset Class: Liquid
>   - Risk Level: Low to Moderate
>   - Expense Ratio: 0.15%
>   - NAV: ₹4321.01 L
>   - Minimum Investment: ₹500
>   - Held Value: ₹42,525.27
>   - 1-Year Return: 6.71%
> 
> When comparing these funds, consider their risk levels, expense ratios, and past returns. The Balanced Advantage Fund is a high-risk option with a negative return over the last year, while the Corporate Bond Fund has a moderate risk level and a positive return. The Liquid Fund is low to moderately risky and had a positive return. Choose based on your investment goals and risk tolerance.

### K06 · 08 Knowledge
**Q:** How does the simulator work out my chance of reaching a goal?

**Tools:** none · 5.6 s

- Missing tools: expected [lookup_knowledge, project_goal], called []

> The simulator uses Monte Carlo simulations to project how likely it is for your goal to be reached, considering various scenarios and outcomes. It runs thousands of possible paths for your investments over time, based on current holdings and expected returns.

### U01 · 10 Suggestions
**Q:** What do you suggest I invest in?

**Tools:** get_suggestions · 79.2 s

- Missing fact: get_suggestions.rebalance[asset_class~Hybrid].amount = 55900

> For a Balanced risk profile, I suggest investing in:
> 
> - **Equity**: Flexi Cap Fund - Direct Growth (Very High Riskometer, synthetic 10.93% return over 3 years with 0.65% expense ratio)
> - **Hybrid**: Arbitrage Fund - Direct Growth (Low Riskometer, synthetic 7.72% return over 3 years with 0.35% expense ratio)
> - **Debt**: Corporate Bond Fund - Direct Growth (Moderate Riskometer, synthetic 10.07% return over 3 years with 0.35% expense ratio)
> - **Gold**: Gold ETF Fund of Fund - Direct Growth (High Riskometer, synthetic 8% return over 3 years with 0.15% expense ratio)
> - **Liquid**: Liquid Fund - Direct Growth (Low to Moderate Riskometer, synthetic 6.70% return over 3 years with 0.15% expense ratio)
> 
> For rebalancing, the portfolio needs to be adjusted to bring each asset class back within 5 points of the Balanced model mix. This involves buying and selling funds.
> 
> For your daughter's engineering degree goal, you're already on track with your current SIP of ₹20,000 a month, giving you an 80% chance of reaching your goal. However, to increase this to 80%, you might need to raise your SIP to around ₹16,500.
> 
> For your retirement goal, you should increase your SIP from ₹40,000 to about ₹46,000 a month (or ₹6,000 more) for an 80% chance of reaching your goal. 
> 
> Remember, these are educational suggestions based on synthetic data and do not reflect real investment advice.

### U02 · 10 Suggestions
**Q:** How should I rebalance my portfolio?

**Tools:** get_suggestions · 62.6 s

- Missing fact: get_suggestions.rebalance[asset_class~Debt].amount = 35200

> Based on your Balanced risk profile, the simulator suggests rebalancing your portfolio to align with the model mix for a Balanced profile. Here’s what the suggested moves are:
> 
> - **Hybrid**: Sell 35,200 units of Corporate Bond Fund - Direct Growth (currently at 36.3% of your portfolio) and buy 5,590 units of Arbitrage Fund - Direct Growth to bring it to 10%.
> - **Debt**: Sell 35,200 units of Corporate Bond Fund - Direct Growth (currently at 36.3% of your portfolio).
> 
> For the SIPs:
> - For your daughter's engineering degree goal, increase the SIP from ₹20,000 to about ₹46,000 a month.
> - For your retirement goal, keep the current SIP of ₹40,000.
> 
> The simulator also suggests that you might need to invest an additional ₹20,700 in new money to rebalance. 
> 
> Remember, these are educational suggestions and not investment advice. Your actual portfolio may differ based on real costs and past performance.


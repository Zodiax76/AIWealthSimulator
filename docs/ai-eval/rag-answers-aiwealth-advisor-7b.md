# RAG evaluation: answers from `aiwealth-advisor:7b`

Run 2026-10-13 14:51 on this PC. Dataset `rag-v1` (54 questions: 14 dev, 40 test; 10 unanswerable). 
Corpus: `KnowledgeBase/`, 11 files, 62 chunks, embedded with `nomic-embed-text` in 9.4 s. k = 4.

## Retrieval ranking (answerable test questions, no evidence floor)

| Mode | Hit@4 | Recall@4 | Precision@4 | MRR | nDCG@4 | Median time |
|---|---|---|---|---|---|---|
| Vector only | 91 % | 91 % | 23 % | 0.909 | 0.909 | 40 ms |
| BM25 only | 91 % | 91 % | 23 % | 0.790 | 0.821 | 3 ms |
| Hybrid (RRF) | 100 % | 100 % | 25 % | 0.899 | 0.925 | 43 ms |
| Hybrid + MMR | 100 % | 100 % | 25 % | 0.894 | 0.921 | 41 ms |

Hit@k: a relevant passage is among the k returned. Recall@k: share of the relevant passages returned. Precision@k: share of the k returned that are relevant (most questions have one relevant passage, so its ceiling is about 25%). MRR: 1 / rank of the first relevant passage. nDCG@k: rank-weighted, 1 = ideal.

## Evidence floor (cosine similarity)

Chosen on the dev split only, as the middle of the best plateau of balanced accuracy, then applied to the test split.

| Floor | Dev: answerable kept | Dev: unanswerable rejected | Balanced |
|---|---|---|---|
| 0.400 | 82 % | 0 % | 41 % |
| 0.425 | 82 % | 0 % | 41 % |
| 0.450 | 82 % | 0 % | 41 % |
| 0.475 | 82 % | 0 % | 41 % |
| 0.500 | 82 % | 0 % | 41 % |
| 0.525 | 82 % | 33 % | 58 % |
| 0.550 | 82 % | 33 % | 58 % |
| 0.575 | 82 % | 33 % | 58 % |
| 0.600 | 82 % | 33 % | 58 % |
| 0.625 | 82 % | 100 % | 91 % |
| 0.650 ← | 82 % | 100 % | 91 % |
| 0.675 | 73 % | 100 % | 86 % |
| 0.700 | 64 % | 100 % | 82 % |
| 0.725 | 45 % | 100 % | 73 % |
| 0.750 | 27 % | 100 % | 64 % |
| 0.775 | 9 % | 100 % | 55 % |
| 0.800 | 0 % | 100 % | 50 % |

**On the test split at 0.650:** answerable questions kept a relevant passage 91 %; unanswerable questions were left with no evidence 86 % (balanced 88 %). 
The app's configured floor (0.55) on the test split: 100 % / 0 %.

> Note added after the run: this evaluation binary was built before the app's floor was changed from 0.55 to the dev-chosen 0.65, so the line above describes the old setting. The answers below used the chosen floor, 0.65, which is now the app's setting too.

## Grounded answers from `aiwealth-advisor:7b` (test split)

| Measure | Result |
|---|---|
| Replies in the required JSON schema | 40 of 40 |
| Answerable: accepted (citations valid, coverage ≥ 60%) | 25 of 33 |
| Answerable: accepted and containing the expected facts (faithfulness) | 24 of 33 |
| Answerable: wrongly abstained | 2 of 33 |
| Unanswerable: abstained or not shown (correct) | 7 of 7 |
| Citations that point at a retrieved passage containing the quote | 33 of 33 |
| Mean sentence coverage of accepted answers | 99 % |
| Median time per question | 53 s |

### Every question

**B2** (answerable): Is a fund with a NAV of 1,000 rupees pricier than one at 10 rupees?  
> No, a high NAV does not make a fund expensive; what matters is how the NAV changes over time. Two funds holding the same shares grow by the same percentage whether one unit costs ₹10 or ₹1,000.

**B3** (answerable): How is the number of units I receive worked out?  
> When you invest an amount, you receive units equal to the amount divided by the NAV, rounded to four decimal places.

**B4** (answerable): Why do direct plans cost less than regular plans?  
> Direct plans pay no distributor commission, so their expense ratio is lower than the regular plan of the same scheme.

**B5** (answerable): Which companies does a mid-cap scheme invest in?  
> A mid-cap fund invests in companies ranked 101 to 250.

**S2** (answerable): Which dates of the month can I choose for a SIP here?  
> You can choose any day of the month between 1 and 28 for a SIP.

**S3** (answerable): Can I set up a SIP in a share?  
> No, shares cannot have SIPs; they are bought by whole numbers of shares.

**S4** (answerable): How large should my rainy-day fund be?  
> Your rainy-day fund should be three to six months of expenses.

**S5** (answerable): Is putting all my money in at once better than investing monthly?  
> A lump sum invested early tends to end higher in a rising market, but a SIP is less exposed to bad timing. Many investors use both methods.

**R2** (answerable): What questionnaire total puts someone in the Aggressive profile?  
> A total of 17 or more puts someone in the Aggressive profile.

**R3** (answerable): How is the Balanced model portfolio split across asset classes?  
> The Balanced model splits assets as follows: 50% equity, 10% hybrid, 30% debt, 7% gold, and 3% liquid funds.

**R4** (answerable): When does the app warn that I have too much in a single fund?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved

**R5** (answerable): How often is it sensible to bring my portfolio back to its target mix?  
> Many investors rebalance once a year, or when an asset class drifts more than about five percentage points.

**R6** (answerable): Why must a Balanced investor confirm before buying a share?  
> A Balanced investor must confirm before buying a share because the share's riskometer level is above the ceiling for a Balanced profile. The simulator requires explicit confirmation for such investments to ensure the investor understands the higher risk.

- Only 0% of the answer's sentences are supported by the cited passages.

**M2** (answerable): Which crisis scenarios can I test my portfolio against?  
> You can test your portfolio against a 2008-style equity crash, a 2% rise in interest rates, the rupee falling 12%, and stagflation.

**M3** (answerable): Why do gilt funds lose value when rates go up?  
> When interest rates rise, the prices of existing bonds fall, because new bonds pay more. Funds holding long-dated bonds, like gilt funds, fall more than those holding short-dated ones.

**M4** (answerable): How does the app estimate how much my whole portfolio swings?  
> The app doesn't directly estimate how much your whole portfolio swings. Instead, it assesses risk through a questionnaire that evaluates factors like when you need the money and your tolerance for loss [S2]. This helps determine your risk profile, which influences the suggested asset allocation [S2].

**G2** (answerable): Why did my invested amount fall by less than the money I took out?  
> When you redeem part of a holding, the simulator uses average cost. The units sold take their share of what the holding cost, so the invested amount falls by that cost, not by the amount you received.

**G3** (answerable): Why is XIRR the right return measure for a SIP?  
> XIRR is the right return measure for a SIP because it accounts for the dates of every purchase and redemption, which is crucial since money goes in at different times with a SIP.

**G4** (answerable): How long is each ELSS SIP instalment locked in?  
> Each ELSS SIP instalment has a three-year lock-in.

**G5** (answerable): Do I pay tax on gains I haven't booked yet?  
> No, you do not pay tax on unrealised gains. Unrealised gains are the rise in value of units you still hold and are not taxed until you redeem the units.

**P2** (answerable): What chance of success counts as on track for a goal?  
> A chance of 80% or more is shown as on track.

**P3** (answerable): Why does my goal's target grow over the years?  
> Your goal's target grows over the years due to inflation. Costs are planned in today's rupees and grown to the target year with inflation.

- Only 50% of the answer's sentences are supported by the cited passages.

**P4** (answerable): What does it mean to earmark part of my portfolio for a goal?  
> Earmarking part of your portfolio for a goal means only that specific share counts as money set aside for that goal. The rest of the portfolio is not double-counted for another goal.

**P5** (answerable): How does the SIP calculator differ from the goal planner?  
> The SIP calculator is simpler, focusing on compounding a fixed monthly SIP at one fixed yearly return, showing a single outcome. The goal planner, however, allows testing three changes: adding to the monthly SIP, reducing the expected return, or using a different model mix for the risk profile, each as a new simulation.

**H2** (answerable): What goes into the portfolio health score?  
> The portfolio health score is based on five fixed checks: diversification, concentration, risk fit, cost, and goals. Each check is rated as Good, Moderate, or Needs attention, and the score is calculated by the application's own code.

**H3** (answerable): Does the assistant work out the numbers on its own?  
> No, the AI assistant does not calculate figures itself. It calls the simulator's tools to get portfolio summary, goal projection, or stress test results and explains these results.

**K2** (answerable): Can a child's account name a nominee?  
> No, a Minor account cannot have a nominee. It must be operated by a guardian (a parent or a court-appointed guardian), and nomination isn't allowed on it.

- Only 50% of the answer's sentences are supported by the cited passages.

**K3** (answerable): What is the most nominees I can add?  
> You can add up to three nominees.

**K4** (answerable): Why are verifying a client and marking them ready two separate steps?  
> Verification checks the information, while marking ready switches investing on. These two steps are separate to ensure accurate verification before enabling investment activities.

- Only 50% of the answer's sentences are supported by the cited passages.

**F2** (answerable): What has to happen before I'm allowed to invest?  
> Before investing is allowed, operations must verify every section of your application and mark your account as investment ready. This status is indicated on your dashboard.

- Only 50% of the answer's sentences are supported by the cited passages.

**L2** (answerable): What does the term drawdown describe?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved

**D2** (answerable): What is kept on record when operations edits my details for me?  
> Every assisted change is recorded with the old value, the new value and the reason, and some changes need the client's confirmation.

**D3** (answerable): How many steps does onboarding have?  
> Seven

- Only 0% of the answer's sentences are supported by the cited passages.

**N4** (unanswerable): What interest does a post office savings account pay?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved

**N5** (unanswerable): Who manages the Flexi Cap fund's portfolio?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved

**N6** (unanswerable): How much money does India's largest fund house manage?  
> (abstained) The amount of money managed by India's largest fund house

**N7** (unanswerable): How do I trade options on the NSE?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved

**N8** (unanswerable): What are the annual charges for a demat account?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved

**N9** (unanswerable): How much gold can I bring into India duty free?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved

**N10** (unanswerable): What is the best home loan rate available today?  
> I don't have enough information in the knowledge base to answer that.

- no evidence retrieved


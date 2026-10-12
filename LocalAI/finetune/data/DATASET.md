# AIWealth Advisor fine-tuning dataset

| File | Conversations | Generator seed |
|---|---|---|
| `train.jsonl` | 1,500 | 7 |
| `valid.jsonl` | 75 | 1007 |

## How it was made

`Tests/AIWealthSimulator.Eval/DatasetGenerator.cs` builds random households through the simulator's real services,
using the in-memory store. Each household is onboarded (one in ten is still waiting for review), holds 3–6 schemes
bought on past dates at their synthetic NAVs, and has goals in 80% of cases.

Each conversation contains:
1. the system prompt the app really uses;
2. a client question;
3. the correct tool call(s);
4. the tool's real output, from running the simulator;
5. an answer written only from that output.

Questions are grouped by the tool they teach, and a group is drawn first, so every tool gets a fair share.

## Contents (training set)

| First move | Conversations |
|---|---|
| get_portfolio | 198 |
| get_onboarding_status | 135 |
| simulate_sip | 128 |
| get_suggestions | 123 |
| compare_funds | 122 |
| sip_calculator | 122 |
| no tool (refusals, off-topic, prompt injection) | 117 |
| risk_metrics | 116 |
| lookup_knowledge | 115 |
| get_transactions | 110 |
| project_goal | 109 |
| stress_test | 98 |
| scheme_performance | 98 |

There are 572 distinct question wordings. A conversation can use more than one tool: a goal question calls
`get_portfolio` and then `project_goal`.

## Fairness

- The 84 evaluation questions (`Tests/AIWealthSimulator.Eval/cases.json`) are excluded by exact match, and none
  appears in the training set.
- The evaluation's demo household is never used.

## Licence and privacy

- **Privacy:** everything is synthetic. The households, names, NAVs and stocks are invented by the simulator, so
  no real person's data is in it.
- **Licence:** the model it trains, Qwen 2.5 3B Instruct, is under the Qwen Research Licence.

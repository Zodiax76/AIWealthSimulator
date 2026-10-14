| | `aiwealth-advisor-7b-2026-10-14-0228` | `aiwealth-advisor-7b` | `aiwealth-advisor-3b-ft3` | `aiwealth-advisor-3b-ft2` |
|---|---|---|---|---|
| Correct answers | 57/84 | 56/84 | 49/84 | 50/84 |
| Tool-call success | 72/84 | 71/84 | 71/84 | 67/84 |
| Malformed tool calls (empty reply; the rules answered) | 0 | 0 | 5 | 7 |
| Missing tool calls | 5 | 6 | 0 | 0 |
| Refusals (no tool called, declined) | 0 | 0 | 4 | 4 |
| Wrong tool | 7 | 7 | 5 | 6 |
| Citation/grounding failures (a figure not from a tool) | 6 | 6 | 2 | 1 |
| Other errors (wrong figure or wording) | 9 | 9 | 19 | 16 |

| Fund comparison | `aiwealth-advisor-7b-2026-10-14-0228` | `aiwealth-advisor-7b` | `aiwealth-advisor-3b-ft3` | `aiwealth-advisor-3b-ft2` |
|---|---|---|---|---|
| C01 Compare the Flexi Cap fund and the Bluechip Index fund. | PASS | PASS | malformed (tools: expected [compare_funds], called []) | malformed (tools: expected [compare_funds], called []) |
| C02 Which is cheaper to hold, the Corporate Bond fund or th | PASS | PASS | PASS | malformed (tools: expected [compare_funds], called []) |
| C03 Compare the Small Cap fund with the Liquid fund. Which  | PASS | PASS | malformed (tools: expected [compare_funds], called [risk_metrics]) | malformed (tools: expected [compare_funds], called []) |
| C04 Compare the Gold fund of fund with the Liquid fund on r | missing (tools: expected [compare_funds], called []) | PASS | PASS | malformed (tools: expected [compare_funds], called []) |
| C05 What were the past 5-year returns of the Midcap 150 fun | other (text: one of [no historical | not available | isn't ava) | other (text: one of [no historical | not available | isn't ava) | other (text: one of [no historical | not available | isn't ava) | other (text: one of [no historical | not available | isn't ava) |
| C06 Compare the expense ratios of the ELSS fund and the Fle | PASS | PASS | PASS | malformed (tools: expected [compare_funds], called []) |
| C07 Which has the higher minimum investment, the Small Cap  | PASS | PASS | malformed (tools: expected [compare_funds], called []) | malformed (tools: expected [compare_funds], called []) |
| C08 Compare the Balanced Advantage, Corporate Bond and Liqu | PASS | PASS | PASS | malformed (tools: expected [compare_funds], called []) |

`aiwealth-advisor-7b` against `aiwealth-advisor-7b-2026-10-14-0228`: passes 4 the baseline fails (C04, G07, N06, S01); fails 5 the baseline passes (F07, G11, K05, S07, S11).

`aiwealth-advisor-3b-ft3` against `aiwealth-advisor-7b-2026-10-14-0228`: passes 13 the baseline fails (C04, F08, G07, G12, N04, P04, P10, P11, S01, S04, U03, U04, X01); fails 21 the baseline passes (C01, C03, C07, F03, F05, F06, F07, G02, G04, G05, G06, G11, K06, P06, R05, R06, R07, R10, S06, S08, S09).

`aiwealth-advisor-3b-ft2` against `aiwealth-advisor-7b-2026-10-14-0228`: passes 12 the baseline fails (F08, G07, G09, N04, P04, P10, P11, S01, S04, U03, U04, X01); fails 19 the baseline passes (C01, C02, C03, C06, C07, C08, F05, F07, F10, G04, G10, K06, P06, R06, R07, R10, S03, S08, U01).

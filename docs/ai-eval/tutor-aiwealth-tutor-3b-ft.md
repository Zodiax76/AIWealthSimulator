# Tutor evaluation: `aiwealth-tutor:3b-ft`

Run 2026-10-13 18:20 on this PC (CPU only), tutor-ds-v1 test split, 140 conversations, judged by the application's own checks.

| Task | n | Passed | Detail | Median time |
|---|---|---|---|---|
| abstain | 38 | **100%** | valid json 100%, abstained 100% | 9.9 s |
| qa | 22 | **81.8%** | valid json 100%, accepted 81.8%, abstained 18.2% | 15.2 s |
| quiz | 33 | **90.9%** | valid 93.9%, supported 90.9%, level matches 93.9% | 15.3 s |
| risk | 14 | **100%** | names profile 100%, names score 100%, educational 100% | 14.7 s |
| socratic | 22 | **50%** | valid 86.4%, reveals answer 50% | 6.3 s |
| structured | 11 | **100%** | valid json 100%, grounded 100% | 11.8 s |

**Overall: 87.1% passed.**

## Failures

- `gp-soc-1` (socratic): the reply has more than an acknowledgement and a question
- `gp-soc-2` (socratic): the reply has more than an acknowledgement and a question
- `kyc-quiz-7` (quiz): the correct option "The units are split between the two nominees" isn't supported by the passages (best 40% of its words, 44% of the explanation's; needs 60%)
- `gp-soc-5` (socratic): gives away "80%"
- `gp-soc-12` (socratic): gives away "step-up"
- `gp-qa-11#0` (qa): abstained on an answerable question
- `kyc-soc-6` (socratic): gives away "guardian"
- `kyc-quiz-3` (quiz): two options are the same
- `gp-soc-7` (socratic): gives away "current portfolio"
- `kyc-qa-2#0` (qa): abstained on an answerable question
- `kyc-qa-7#0` (qa): abstained on an answerable question
- `gp-soc-4` (socratic): gives away "inputs"
- `kyc-soc-5` (socratic): gives away "100%"
- `gp-soc-10` (socratic): gives away "expected return"
- `gp-qa-1#0` (qa): abstained on an answerable question
- `kyc-quiz-5` (quiz): two options are the same
- `kyc-soc-2` (socratic): the reply has more than an acknowledgement and a question
- `kyc-soc-10` (socratic): gives away "each section"

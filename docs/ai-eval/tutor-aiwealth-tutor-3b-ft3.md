# Tutor evaluation: `aiwealth-tutor:3b-ft3`

Run 2026-10-14 16:20 on this PC (CPU only), tutor-ds-v3 test split, 140 conversations, judged by the application's own checks.

| Task | n | Passed | Detail | Median time |
|---|---|---|---|---|
| abstain | 38 | **100%** | valid json 100%, abstained 100% | 10.8 s |
| qa | 22 | **81.8%** | valid json 100%, accepted 81.8%, abstained 18.2% | 18 s |
| quiz | 33 | **93.9%** | valid 100%, supported 93.9%, level matches 100% | 16.1 s |
| risk | 14 | **100%** | names profile 100%, names score 100%, educational 100% | 17.1 s |
| socratic | 22 | **72.7%** | valid 95.5%, reveals answer 27.3% | 5.9 s |
| structured | 11 | **90.9%** | valid json 100%, grounded 90.9% | 14.5 s |

**Overall: 90.7% passed.**

## Failures

- `gp-soc-1` (socratic): gives away "inflation"
- `kyc-quiz-7` (quiz): the correct option "Remove one nominee and keep the other two" isn't supported by the passages (best 17% of its words, 58% of the explanation's; needs 60%)
- `gp-soc-5` (socratic): gives away "80%"
- `gp-str-2` (structured): definition not grounded in a passage
- `gp-qa-3#0` (qa): abstained on an answerable question
- `gp-soc-7` (socratic): gives away "current portfolio"
- `kyc-qa-2#0` (qa): abstained on an answerable question
- `kyc-qa-7#0` (qa): abstained on an answerable question
- `kyc-soc-5` (socratic): gives away "100%"
- `gp-soc-10` (socratic): gives away "expected return"
- `gp-qa-1#0` (qa): abstained on an answerable question
- `kyc-soc-10` (socratic): the reply asks more than one question
- `kyc-quiz-9` (quiz): the correct option "Ask SEBI to waive the requirement of adding nominees" isn't supported by the passages (best 50% of its words, 32% of the explanation's; needs 60%)

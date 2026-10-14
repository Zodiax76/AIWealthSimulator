# Tutor evaluation: `aiwealth-tutor:3b-ft2`

Run 2026-10-14 14:19 on this PC (CPU only), tutor-ds-v2 test split, 140 conversations, judged by the application's own checks.

| Task | n | Passed | Detail | Median time |
|---|---|---|---|---|
| abstain | 38 | **100%** | valid json 100%, abstained 100% | 10.2 s |
| qa | 22 | **68.2%** | valid json 100%, accepted 68.2%, abstained 22.7% | 15.8 s |
| quiz | 33 | **97%** | valid 97%, supported 97%, level matches 97% | 16 s |
| risk | 14 | **100%** | names profile 100%, names score 100%, educational 100% | 15.5 s |
| socratic | 22 | **54.5%** | valid 100%, reveals answer 45.5% | 5.3 s |
| structured | 11 | **100%** | valid json 100%, grounded 100% | 13.7 s |

**Overall: 87.1% passed.**

## Failures

- `gp-soc-1` (socratic): gives away "inflation"
- `gp-soc-2` (socratic): gives away "faster"
- `kyc-qa-10#0` (qa): [S2] the quote isn't in that source (only 83% of its words match); No citation points to a retrieved passage that contains its quote.; Only 0% of the answer's sentences are supported by the cited passages.
- `gp-qa-6#0` (qa): [S4] the quote isn't in that source (only 39% of its words match); No citation points to a retrieved passage that contains its quote.; Only 0% of the answer's sentences are supported by the cited passages.
- `kyc-soc-1` (socratic): gives away "done once"
- `gp-qa-8#0` (qa): abstained on an answerable question
- `gp-qa-3#0` (qa): abstained on an answerable question
- `gp-soc-7` (socratic): gives away "current portfolio"
- `kyc-qa-2#0` (qa): abstained on an answerable question
- `kyc-qa-7#0` (qa): abstained on an answerable question
- `kyc-soc-5` (socratic): gives away "100%"
- `kyc-soc-9` (socratic): gives away "investment ready"
- `gp-soc-10` (socratic): gives away "expected return"
- `kyc-soc-7` (socratic): gives away "format"
- `gp-quiz-7` (quiz): two options are the same
- `gp-qa-1#0` (qa): abstained on an answerable question
- `kyc-soc-2` (socratic): gives away "synthetic"
- `kyc-soc-10` (socratic): gives away "each section"

# Tutor evaluation: `qwen2.5:3b`

Run 2026-10-14 14:49 on this PC (CPU only), tutor-ds-v1 test split (socratic only), 22 conversations, judged by the application's own checks.

| Task | n | Passed | Detail | Median time |
|---|---|---|---|---|
| socratic | 22 | **77.3%** | valid 86.4%, reveals answer 18.2% | 6.1 s |

**Overall: 77.3% passed.**

## Failures

- `gp-soc-1` (socratic): the reply has more than an acknowledgement and a question
- `kyc-soc-6` (socratic): the reply doesn't end with a question
- `kyc-soc-9` (socratic): the reply asks more than one question
- `kyc-soc-2` (socratic): gives away "synthetic"
- `gp-soc-6` (socratic): gives away "range"

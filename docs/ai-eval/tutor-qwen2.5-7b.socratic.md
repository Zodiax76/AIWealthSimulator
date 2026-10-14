# Tutor evaluation: `qwen2.5:7b`

Run 2026-10-14 14:56 on this PC (CPU only), tutor-ds-v1 test split (socratic only), 22 conversations, judged by the application's own checks.

| Task | n | Passed | Detail | Median time |
|---|---|---|---|---|
| socratic | 22 | **63.6%** | valid 95.5%, reveals answer 31.8% | 9.9 s |

**Overall: 63.6% passed.**

## Failures

- `gp-soc-1` (socratic): gives away "inflation"
- `gp-soc-12` (socratic): gives away "lump sum"
- `kyc-soc-5` (socratic): gives away "100%"
- `kyc-soc-9` (socratic): the reply has more than an acknowledgement and a question
- `gp-soc-10` (socratic): gives away "expected return"
- `kyc-soc-3` (socratic): gives away "three"
- `kyc-soc-2` (socratic): gives away "synthetic"
- `gp-soc-6` (socratic): gives away "range"

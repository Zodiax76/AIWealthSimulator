# Tutor evaluation: `qwen2.5:3b`

Run 2026-10-13 17:39 on this PC (CPU only), tutor-ds-v1 test split, 140 conversations, judged by the application's own checks.

| Task | n | Passed | Detail | Median time |
|---|---|---|---|---|
| abstain | 38 | **60.5%** | valid json 100%, abstained 60.5% | 18.9 s |
| qa | 22 | **54.5%** | valid json 100%, accepted 54.5%, abstained 0% | 21.6 s |
| quiz | 33 | **57.6%** | valid 100%, supported 57.6%, level matches 100% | 20.5 s |
| risk | 14 | **0%** | names profile 100%, names score 71.4%, educational 7.1% | 12.6 s |
| socratic | 22 | **72.7%** | valid 90.9%, reveals answer 22.7% | 6.5 s |
| structured | 11 | **9.1%** | valid json 81.8%, grounded 9.1% | 17.3 s |

**Overall: 50.7% passed.**

## Failures

- `gp-qa-9#nc` (abstain): answered a question the sources don't cover
- `gp-qa-5#0` (qa): Only 0% of the answer's sentences are supported by the cited passages.
- `kyc-str-3` (structured): definition not grounded in a passage
- `gp-qa-5#nc` (abstain): answered a question the sources don't cover
- `gp-soc-1` (socratic): the reply has more than an acknowledgement and a question
- `risk-34221` (risk): no educational note
- `kyc-quiz-7` (quiz): the correct option "Adding a parent as a nominee, as they are the legal guardian and can manage the account on behalf of the child." isn't supported by the passages (best 40% of its words, 38% of the explanation's; needs 60%)
- `gp-qa-6#0` (qa): [S3] the quote isn't in that source (only 36% of its words match); No citation points to a retrieved passage that contains its quote.; Only 0% of the answer's sentences are supported by the cited passages.
- `kyc-quiz-2` (quiz): the correct option "To verify the investor's identity and financial status for regulatory compliance" isn't supported by the passages (best 14% of its words, 36% of the explanation's; needs 60%)
- `gp-str-4` (structured): definition not grounded in a passage
- `gp-soc-5` (socratic): the reply doesn't end with a question
- `gp-quiz-11` (quiz): the correct option "Earmarking only affects the allocation of the current portfolio, not future contributions." isn't supported by the passages (best 50% of its words, 50% of the explanation's; needs 60%)
- `kyc-qa-5#0` (qa): Only 50% of the answer's sentences are supported by the cited passages.
- `gp-qa-12#nc` (abstain): answered a question the sources don't cover
- `gp-str-5` (structured): definition not grounded in a passage
- `kyc-str-2` (structured): not the four-key JSON
- `gp-str-2` (structured): definition not grounded in a passage
- `abs-62` (abstain): answered a question the sources don't cover
- `kyc-qa-4#0` (qa): [S3] the quote isn't in that source (only 69% of its words match); No citation points to a retrieved passage that contains its quote.; Only 0% of the answer's sentences are supported by the cited passages.
- `kyc-soc-6` (socratic): gives away "guardian"
- `kyc-quiz-3` (quiz): the correct option "Analyze the benefits and drawbacks of using synthetic data for KYC, such as the need for real government verification and the potential for privacy concerns." isn't supported by the passages (best 27% of its words, 17% of the explanation's; needs 60%)
- `risk-42124` (risk): score not stated; no educational note
- `gp-qa-7#nc` (abstain): answered a question the sources don't cover
- `gp-qa-8#0` (qa): Only 50% of the answer's sentences are supported by the cited passages.
- `gp-quiz-18` (quiz): the correct option "It simplifies the process by not accounting for the randomness of market fluctuations and the impact of different investment strategies, focusing on a single outcome." isn't supported by the passages (best 23% of its words, 19% of the explanation's; needs 60%)
- `gp-qa-3#0` (qa): Only 50% of the answer's sentences are supported by the cited passages.
- `gp-quiz-10` (quiz): the correct option "Allocate a portion of the portfolio to a specific goal, keeping the rest for other goals" isn't supported by the passages (best 38% of its words, 40% of the explanation's; needs 60%)
- `gp-qa-1#nc` (abstain): answered a question the sources don't cover
- `gp-str-1` (structured): definition not grounded in a passage
- `gp-qa-6#nc` (abstain): answered a question the sources don't cover
- `kyc-qa-9#0` (qa): Only 50% of the answer's sentences are supported by the cited passages.
- `risk-21224` (risk): score not stated; no educational note
- `gp-quiz-15` (quiz): the correct option "Adjusting the risk profile by changing the mix of investments to better match the risk tolerance of a client's retirement goal." isn't supported by the passages (best 25% of its words, 22% of the explanation's; needs 60%)
- `risk-43343` (risk): no educational note
- `gp-quiz-2` (quiz): the correct option "₹2.20" isn't supported by the passages (best 0% of its words, 42% of the explanation's; needs 60%)
- `kyc-str-5` (structured): definition not grounded in a passage
- `gp-qa-11#nc` (abstain): answered a question the sources don't cover
- `risk-33111` (risk): no educational note
- `gp-str-3` (structured): not the four-key JSON
- `risk-12222` (risk): no educational note
- `kyc-soc-9` (socratic): gives away "marking ready"
- `kyc-qa-9#nc` (abstain): answered a question the sources don't cover
- `gp-qa-10#0` (qa): Only 50% of the answer's sentences are supported by the cited passages.
- `risk-12123` (risk): no educational note
- `gp-qa-3#nc` (abstain): answered a question the sources don't cover
- `gp-quiz-6` (quiz): the correct option "Run the Monte Carlo simulation with 2,000 market paths" isn't supported by the passages (best 50% of its words, 38% of the explanation's; needs 60%)
- `risk-14233` (risk): score not stated
- `kyc-qa-6#0` (qa): Only 0% of the answer's sentences are supported by the cited passages.
- `kyc-qa-5#nc` (abstain): answered a question the sources don't cover
- `gp-qa-4#nc` (abstain): answered a question the sources don't cover
- `gp-str-6` (structured): definition not grounded in a passage
- `risk-22341` (risk): no educational note
- `risk-44443` (risk): no educational note
- `risk-22414` (risk): score not stated; no educational note
- `gp-qa-10#nc` (abstain): answered a question the sources don't cover
- `gp-qa-1#0` (qa): Only 0% of the answer's sentences are supported by the cited passages.
- `kyc-qa-8#nc` (abstain): answered a question the sources don't cover
- `kyc-soc-2` (socratic): gives away "synthetic"
- `risk-41143` (risk): no educational note
- `kyc-str-4` (structured): definition not grounded in a passage

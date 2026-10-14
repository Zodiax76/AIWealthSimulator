# Pre-merge review: AI fixes and the fine-tuning work (14 Oct 2026)

For the owner's review before anything is merged into `college-brief` or `main`. Every number here comes from a run on
this PC on 14 Oct 2026; the evidence files are in `docs/ai-platform/evidence/` unless another path is given. Nothing on
this page is merged.

## Recommended next action

Approve merging **`pre-merge-review`** first: it is the app-side work, small and covered by tests (6 commits, 11 code or
config files). Then decide on **`integration/finetune-review`** (`pre-merge-review` plus the `finetune` branch: training
data, scripts, tutor evaluation code, reports and docs). Keep the copilot on `aiwealth-advisor:7b`; serve the tutor as
`aiwealth-tutor:3b-ft3`. Advisor v4 failed its gate (92.5% against 95%) and is not proposed for installation.

## Completed

### 1. Security advisory: fixed on `college-brief` and `main`, no duplicate proposed

- **Advisory:** `System.Security.Cryptography.Pkcs` 9.0.18, brought in by Microsoft.Data.SqlClient 7.1.0, is affected
  by GHSA-846f-f764-76mx (high, CVE-2026-84008, a .NET denial of service) and GHSA-2fmv-rv2c-59x7 (moderate). With
  warnings as errors, NuGet's audit made every fresh restore fail.
- **Fix:** `cc01041`, two lines in `AIWealthSimulator.csproj` pinning the patched `10.0.13`; on `origin/college-brief`
  and `origin/main` since 14 Oct, with your approval.
- **Evidence** (`security-fix-fresh-clone.txt`, a fresh clone of `college-brief`): at `cc01041~1` restore fails with
  NU1903 (high) and NU1902 (moderate); at `cc01041` restore succeeds, `dotnet list package --vulnerable` finds none, the
  Release build has 0 warnings and 0 errors, and 550/550 tests pass.
- **Duplicates:** `fe88ca4` (the same pin on `pre-merge-review`) was removed by rebasing onto `college-brief`; git
  skipped it as already applied. `77a0bea` on `finetune` is the fine-tuning session's original of the same pin (its
  history isn't rewritten; you track that branch on GitHub). In both proposed branches `git diff origin/college-brief`
  shows **no Pkcs change** in `AIWealthSimulator.csproj`, and the file has the reference once.

### 2. Fund-name matching for `compare_funds` (`ddb0dd2`)

- **Cause:** the tool accepted only a scheme code or an exact piece of a scheme name, so "Gold fund of fund", "ELSS fund"
  and "Midcap 150 fund" matched nothing, and "Index fund" silently took the first of two index funds.
- **Fix:** deterministic resolution: code, exact name, a piece of exactly one name, or every meaningful word in exactly
  one scheme's name or category ("fund", "of", "the" ignored; "mid cap" also matches "midcap"). Ambiguous names are
  refused with the candidates; unknown ones with the catalogue.
- **Tests before the fix** (`fund-matching-tests-before-fix.txt`): 7 of 16 failed:
  `Every_comparison_case_resolves_to_the_right_schemes` C04 ("No fund matches 'Gold fund of fund'"), C06 ('ELSS fund'),
  C07 ('Midcap 150 fund'); `Common_aliases_and_exact_names_resolve` 'Gold FoF', 'the gilt fund', 'mid cap fund';
  `An_ambiguous_name_is_refused_with_the_candidates_not_guessed` (it guessed).
- **After** (`fund-matching-tests-after-fix.txt`): 16 of 16 pass; all seven comparison cases C01–C04, C06–C08 are covered.
- **In the running app** (`compare-e2e-7b.json`, script `compare_e2e.py`, `aiwealth-advisor:7b`): all 7 comparison
  questions resolved to the right schemes. The model sent, for C04, `["Gold Fund of Fund","Liquid"]`, which only the new
  word match resolves.

### 3. The 84-question evaluations (same questions and checks; baseline 57/84)

`advisor-84q-comparison.md` (script `compare_evals.py`); reports in `docs/ai-eval/`. Each failed question is counted
once, under the first heading that fits.

| | 7B baseline (14 Oct 02:28) | **7B with the fix** (17:39) | 3B-ft3 with the fix (19:06) | 3B-ft2 (13:43) |
|---|---|---|---|---|
| Correct answers | 57/84 | **56/84** | 49/84 | 50/84 |
| Tool-call success | 72/84 | 71/84 | 71/84 | 67/84 |
| Malformed tool calls (empty reply; the rules answered) | 0 | 0 | 5 | 7 |
| Missing tool calls | 5 | 6 | 0 | 0 |
| Refusals (no tool called, declined) | 0 | 0 | 4 | 4 |
| Wrong tool | 7 | 7 | 5 | 6 |
| Citation/grounding failures (a ₹ or % figure no tool produced) | 6 | 6 | 2 | 1 |
| Other errors (wrong figure or wording) | 9 | 9 | 19 | 16 |
| **Fund comparisons passed (C01–C04, C06–C08)** | 6/7 (C04 no tool) | **7/7** | 4/7 (C02, C04, C06, C08) | 0/7 |

- The 7B's 56 against 57 is within run-to-run variation (it gained C04, G07, N06, S01 and lost F07, G11, K05, S07, S11;
  temperature 0.2). The copilot stays on the 7B.
- 3B-ft3's three failed comparisons (C01, C03, C07) are a model-level defect traced by the fine-tuning session: in 9 of
  12 raw samples it writes the tool name unquoted, which Ollama's parser drops, so the app gets an empty reply and the
  rules answer (`docs/finetune/TRACE-EMPTY-COMPARISONS.md` on `finetune`).
- "Citation failures": the copilot cites tool results, not passages, so this row counts figures no tool produced. The
  learning assistant's citations are measured separately (RAG evaluation and the tutor evaluation).

### 4. Tutor (unchanged results)

`aiwealth-tutor:3b-ft3` on the 140 held-out conversations: **90.7% overall, Socratic 72.7%** (report
`docs/ai-eval/tutor-aiwealth-tutor-3b-ft3.md`, not modified). Served through the app (`serve-ft3.json`): Ask, Quiz me
and Tutor me were all answered by `aiwealth-tutor:3b-ft3`.

### 5. Other app changes on `pre-merge-review`

- `1f9c2d7` Socratic mode can use its own model (`LocalAi:SocraticModel`): 2 tests; kept as a fallback, not needed with ft3.
- `b96bf47` an empty model reply is blocked by the output check and the rules answer instead of "returned an empty
  answer": test `An_empty_reply_from_the_model_is_caught_and_the_rules_answer_instead` (failed before, passes after).
- `1a37f6a` the browser-check script documents that the login limit must be raised when the AI is off.

### 6. Tests and checks

- `pre-merge-review` (`44df8e7`): **569/569**. `integration/finetune-review` (`cb6d405`): **569/569**, no vulnerable
  packages.
- Browser checks (`tools/check_ui.py`): 10/10 on the earlier integration build (14 Oct, before the fund-name fix, which
  changes no page or script).

## Branch differences against `college-brief`

**`pre-merge-review`**: 7 commits (`1f9c2d7`, `a1312f1`, `b96bf47`, `1a37f6a`, `ddb0dd2`, `3b5a7fd`, `44df8e7`).
Code and config: `Controllers/AiLabController.cs`, `Services/AIService.cs`, `Services/LocalChatModel.cs`,
`ViewModels/AiLabViewModels.cs`, `Views/AiLab/Index.cshtml`, `Views/AiLab/Models.cshtml`, `appsettings.json`,
`tools/check_ui.py`; tests: `AdvisorTests.cs`, `AiPipelineTests.cs`, `LocalAiTests.cs`; the rest are evaluation reports
and the evidence folder.

**`integration/finetune-review`**: the above plus `finetune` (30 commits): training data and scripts (`LocalAI/train`,
`LocalAI/finetune`), the tutor dataset builder and evaluation (`Tests/AIWealthSimulator.Eval`), reports
(`docs/ai-eval/tutor-*`), ADR-014 and `docs/finetune/`, and the demonstration guide's fine-tuning results.

**Duplicate commits, listed explicitly** (`git cherry` marks each as already applied):

| On | Commit | Same change as | Effect in the merge |
|---|---|---|---|
| `finetune` | `77a0bea` Pkcs pin | `cc01041` (on `college-brief`/`main`) | none: no Pkcs line in the diff |
| `finetune` | `2c80470` fund-name fix (cherry-picked with -x) | `ddb0dd2` | none: `ResolveFund` exists once |
| (removed) | `fe88ca4` Pkcs pin on `pre-merge-review` | `cc01041` | dropped by the rebase |

The earlier branch `integration/finetune` is superseded by `integration/finetune-review` (it still carries `fe88ca4`
through an old merge); it can be deleted once you've reviewed.

## Known limitations

- The fine-tuned 3B copilot isn't ready: 49–50/84 against the 7B's 56–57, and comparisons fail on the unquoted tool name.
- Scores move by one or two questions between runs (temperature 0.2), so a one-point difference isn't a change.
- The quiz check is lexical: it confirms the keyed answer's words are in a passage, not that the question's premise is true.
- Socratic tutoring still gives the answer away in about a quarter of turns (ft3: 6 of 22); the app can only enforce the
  shape (one guiding question).
- Fine-tuning ran on a free cloud T4; serving and every evaluation run on this PC.

## Pending (not done, not verified)

- **Advisor v4**: training began on Kaggle on 14 Oct after the fine-tuning session's user told it to proceed. Your
  instructions to me were that the recommendation would come in this report first, so note that it started before
  this review. Its proposal (training and serving with a template that quotes the tool name, more comparison wordings)
  and acceptance gate are the fine-tuning session's: 24 held-out comparison questions × 5 seeds through the app's real
  prompt, read by Ollama 0.34.3's own parser, at least 95% (114 of 120) parseable or it is not installed.
  **Measured baseline:** `aiwealth-advisor:3b-ft3` passes 42 of 120 samples (35.0%); unseen wordings such as "Contrast X
  with Y" or "Side by side…" fail 0/5 (`LocalAI/finetune/gate/gate-aiwealth-advisor-3b-ft3.json` on `finetune`, with every
  raw output). **v4 measured: 111 of 120 (92.5%), so it fails the 95% gate** and, by the agreed rule, is not installed
  and gets no 84-question run; the copilot stays on the 7B. The unquoted tool name is gone (every sample quotes it, and
  22 of 24 questions pass 5/5, including those ft3 failed 0/5); the 9 failures are on two questions naming schemes with
  brackets ("Harbour Bank (Demo)", "Tax Saver (ELSS) Fund"), where the arguments come wrapped in a list
  (`docs/finetune/TRACE-EMPTY-COMPARISONS.md` on `finetune`). `aiwealth-advisor:3b-ft4` stays registered on 11535 for
  testing only. A v5 for that case is possible, only with your approval.
- Deleting the superseded `integration/finetune` branch, on your word.
- The merges themselves, on your approval.

## Evidence files

`docs/ai-platform/evidence/`: `security-fix-fresh-clone.txt`, `fund-matching-tests-before-fix.txt`,
`fund-matching-tests-after-fix.txt`, `compare-e2e-7b.json`, `compare_e2e.py`, `advisor-84q-comparison.md`,
`compare_evals.py`, `serve-tutor-ft.json`, `serve-ft2.json`, `serve-ft3.json`, `serve_check.py`.
Reports: `docs/ai-eval/aiwealth-advisor-7b.md` (17:39), `aiwealth-advisor-7b-2026-10-14-0228.md`,
`aiwealth-advisor-3b-ft3.md`, `aiwealth-advisor-3b-ft2.md`, `tutor-aiwealth-tutor-3b-ft3.md`.

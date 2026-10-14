# Tutor fine-tuning results (Requirement C)

**Model:** `aiwealth-tutor:3b-ft`, QLoRA of Qwen2.5-3B-Instruct (see [ADR-014](../decisions/ADR-014-tutor-fine-tuning-and-serving.md)).

**Compared with:** the stock `qwen2.5:3b` (same Q4_K_M quantisation, same Qwen2.5 template), on AIWealth Advisor's
Ollama on this PC (CPU only).

**Test set:** the 140 held-out conversations of tutor-ds-v1. They are from the two documents never trained on,
goal-planning and accounts-and-kyc, plus held-out abstention and risk cases.

**How replies are judged:** by the application's own checks (`Tests/AIWealthSimulator.Eval --tutor-eval`):
- `GroundedAnswers.Validate` for cited answers;
- `Tutoring.CheckQuizAnswer` for quizzes;
- `Tutoring.CheckSocratic` for Socratic turns.

A pass means the app would accept the reply. Full reports: [tutor-qwen2.5-3b](../ai-eval/tutor-qwen2.5-3b.md) and
[tutor-aiwealth-tutor-3b-ft](../ai-eval/tutor-aiwealth-tutor-3b-ft.md).

| Task | Test items | qwen2.5:3b (base) | aiwealth-tutor:3b-ft | What is checked |
|---|---|---|---|---|
| Grounded QA | 22 | 54.5% | **81.8%** | GroundedAnswers.Validate accepts the answer (valid sources, quotes found, ≥60% sentence coverage) and it doesn't abstain |
| Abstention | 38 | 60.5% | **100%** | Says the sources don't cover it, instead of answering |
| Bloom quiz | 33 | 57.6% | **90.9%** | Tutoring's shape and grounding checks, and the level asked for |
| Socratic tutoring | 22 | **72.7%** | 50.0% | Tutoring's shape check (one question, ≤2 sentences) and none of the item's give-away words |
| Structured concept | 11 | 9.1% | **100%** | Four-key JSON, and the definition grounded in a passage |
| Risk explanation | 14 | 0% | **100%** | Names the profile and score, says it's educational, ≤120 words, no figure absent from the facts |
| **Overall** | **140** | **50.7%** | **87.1%** | |
| Median time per reply | | 18.1 s | 11.6 s | CPU, Q4_K_M |

## What improved, and what didn't

- **Grounding and abstention improved most.**
  - The base model answered 15 of 38 questions the sources don't cover; the fine-tuned model abstained on all 38.
  - The base model's cited answers often failed sentence coverage (50% or 0% of sentences supported).
- **Structured and risk replies went from almost never acceptable to always.** The base model's risk explanations left out the
  educational note (10 of 14) and sometimes the score. Its concept definitions weren't grounded in the passage.
- **Quizzes:** 90.9% pass. Of the 3 failures, 2 had two identical options and 1 keyed option wasn't supported by a passage.
- **Socratic tutoring got worse: 72.7% → 50.0%.**
  - The fine-tuned model gives the answer away in half of its turns (base 22.7%). It also sometimes adds a third sentence.
  - The likely cause: Socratic tutoring was the smallest task in training (80 of 924 conversations), and the answer-style
    tasks dominate.
  - The fix is more, and more varied, Socratic data. It is reported here as a measured weakness, not hidden.
- **Some over-abstention:** 4 of 22 answerable questions were answered with an abstention (18.2%; the base never did).
  That's the cost of the strong abstention behaviour. A balance of answerable and unanswerable training examples
  closer to the test mix should reduce it.

## Fixing the Socratic regression (14 Oct 2026): ft2, then ft3

Both retrains use the same settings and the same 140 test conversations: v1's test file, byte for byte.
`LocalAI/train/compose_tutor_ds.py` builds each dataset as v1 plus 160 new Socratic turns, so the comparison isolates
the new data. Scores are the app's own checks (`docs/ai-eval/tutor-*.json`).

| Task | qwen2.5:3b | 3b-ft (v1) | 3b-ft2 (v2) | **3b-ft3 (v3)** |
|---|---|---|---|---|
| qa | 54.5% | 81.8% | 68.2% | **81.8%** |
| abstain | 60.5% | 100% | 100% | **100%** |
| quiz | 57.6% | 90.9% | 97.0% | **93.9%** |
| Socratic | 72.7% | 50.0% | 54.5% | **72.7%** |
| structured | 9.1% | 100% | 100% | **90.9%** |
| risk | 0% | 100% | 100% | **100%** |
| **Overall** | 50.7% | 87.1% | 87.1% | **90.7%** |

- **v2: more Socratic data (80 → 240 turns).** Every new turn is an acknowledgement plus one question, with no reveal word,
  and the app's CheckSocratic now runs in the validator.
  - The reply shape became always valid (86.4% → 100%), but the score barely moved (54.5%): 10 of 22 replies still gave
    the answer away.
  - Cause: 49 of the 160 new turns asked yes/no questions ("Does the passage say X?"). These taught the model to put the
    claim, often the answer, inside its question.
  - qa fell to 68.2%: 3 items, within the noise of one run of 22 items at temperature 0.2.
- **v3: the same 160 turns, with 42 rewritten as open what/how/why/which questions.**
  - Socratic is back to the base model's 72.7%, and give-aways fell from 50% to 27%.
  - qa is back to 81.8%, and overall is the best yet at 90.7%.
  - One structured item and one quiz item that v2 passed now fail.
- **In both runs the validation loss was lowest at step 60 of 136**, so a single epoch may do as well. It is the next
  experiment if the second epoch's over-training matters.

## The training run

| | |
|---|---|
| Run | `qlora-tutor-3b-20261013-1117` (run.json and metrics.jsonl under `..\AIWealthSimulator-env\ai-platform\runs\`) |
| Where | Kaggle, Tesla T4, Unsloth 2026.10.4, transformers 5.16.1, trl 1.15.0, peft 0.20.0, torch 2.11.0+cu128 |
| Data | tutor-ds-v1: 924 train, 74 valid conversations |
| Settings | QLoRA, 4-bit base, LoRA r 16 / alpha 16 on the attention and MLP projections (29.9M trainable parameters), 2 epochs, 116 steps, lr 2e-4, batch 4 × 4, max length 1,280 |
| Time | 28.6 minutes |
| Training loss | 0.76 at step 20, 0.37 at step 80 (answer tokens only) |
| Validation loss | 4.28 before training, 3.59 at step 20, then 3.65-3.73 |
| Artifact | `aiwealth-tutor-3b-ft.Q4_K_M.gguf`, 1.93 GB, SHA-256 9683f8a2…; adapter and export.json under `..\AIWealthSimulator-env\` |

**About the validation loss.** It is about 4× the training loss throughout, and 4 is the gradient-accumulation factor.
That suggests an evaluation-loss scaling quirk rather than a real gap, but it isn't verified, so it isn't relied on.

There's also a caveat on what it measures. The validation document (gains-returns-and-tax) is held out, so this loss
also measures new content, not only format. The held-out evaluation above is the measure of the model.

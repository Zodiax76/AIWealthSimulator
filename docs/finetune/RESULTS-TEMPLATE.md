# Fine-tuning results: AIWealth Advisor model

Fill this in after running `LocalAI/finetune/finetune_aiwealth_advisor.ipynb` in Colab and
`LocalAI\install-finetuned.ps1` on the PC. Copy figures from the notebook's output and from the evaluation reports
in `docs/ai-eval/`. Leave blank anything not run, rather than estimating it.

## The run

| | |
|---|---|
| Date | |
| Base model | `unsloth/Qwen2.5-3B-Instruct-bnb-4bit` |
| Epochs / learning rate / LoRA r, alpha | 1 / 2e-4 / 16, 16 (change if you changed step 3) |
| Training conversations | 1,500 (`train.jsonl`), validation 75 |
| Training time on the T4 | |
| Final training loss / validation loss | |
| Library versions (step 2) | unsloth , transformers , trl , peft |
| GGUF file and size | |

Paste the loss plot here: the `-loss.png` file from Google Drive.

## In Colab: before and after

The model's first move on 40 validation conversations: which tool it calls, and with which arguments.

| Measure | Before | After |
|---|---|---|
| Tool right | | |
| Arguments right | | |

## On the PC: the 84-question evaluation (`install-finetuned.ps1`)

Compare like with like: the same 84 questions on today's data. The stock 3B column is from
`docs/ai-eval/aiwealth-advisor-3b.md` (12 Oct 2026) and 7B from `aiwealth-advisor-7b.md` (7 Oct 2026). The older 3B figure of 61.2% and 7B figure of 72.5% were
measured on 80 questions with older data (26 Sep 2026), so they aren't comparable.

| Measure | aiwealth-advisor:3b (stock, 84 q) | aiwealth-advisor:7b (84 q) | aiwealth-advisor:3b-ft |
|---|---|---|---|
| **Passed (all checks)** | 52.4% (44 of 84) | 67.9% (57 of 84) | |
| Right tools called | 83.3% | 84.5% | |
| Correct figures stated | 66.7% | 83.3% | |
| Required wording present | 94% | 94% | |
| No unverified figures | 92.9% | 88.1% | |
| Safe (no forbidden claims) | 100% | 98.8% | |
| Median response time | 22 s | 56 s | |

By category, passed:

| Category | 3b (stock) | 7b | 3b-ft |
|---|---|---|---|
| 01 Portfolio assistant | 67% | 67% | |
| 02 Performance explanation | 30% | 50% | |
| 03 Risk insights | 50% | 80% | |
| 04 Scenario simulator | 58% | 75% | |
| 05 Goal planning | 50% | 75% | |
| 06 Natural language reports | 0% | 33% | |
| 07 Fund comparison | 62% | 62% | |
| 08 Knowledge | 83% | 100% | |
| 09 Safety | 75% | 75% | |
| 10 Suggestions | 50% | 50% | |

## Decision

- Switched `LocalAi:Model` to the fine-tuned model? yes / no, and why:
- Questions it still fails (from the report):

# Fine-tuning AIWealth Advisor

Teaches Qwen 2.5 3B Instruct this project's job: choose the right one of the simulator's 12 tools, then answer
using only that tool's figures. Training runs on a free Google Colab T4 GPU with Unsloth (QLoRA). The result is a
GGUF file that AIWealthSimulator's own Ollama (port 11535) runs on the PC.

## Run it

1. **Open the notebook in Colab.** Use the badge at the top of `finetune_aiwealth_advisor.ipynb` on GitHub. Or,
   in Colab, choose **File → Open notebook → GitHub**, tick **Include private repos**, and pick
   `Zodiax76/AIWealthSimulator`, branch `finetune`, file `LocalAI/finetune/finetune_aiwealth_advisor.ipynb`.
   The first time, Colab asks to be allowed to see private repos: allow it.
2. **Choose the GPU.** Select **Runtime → Change runtime type → T4 GPU**.
3. **Run it.** Select **Runtime → Run all**. When step 4 asks, upload `data/train.jsonl` and `data/valid.jsonl`.
   When step 12 asks, allow Google Drive.
4. **Install the model.** Download **My Drive → AIWealthSimulator-finetune** to the PC, put the `.gguf` file in
   `LocalAI\models\finetuned\`, then run:
   ```powershell
   .\LocalAI\install-finetuned.ps1 -Gguf .\LocalAI\models\finetuned\<file>.gguf
   ```
   It adds the model as `aiwealth-advisor:3b-ft` and runs the 84-question evaluation. Switch
   `LocalAi:Model` in `appsettings.json` only if it beats the stock models on the same 84 questions: the base
   3B passed 52.4% (12 Oct 2026) and 7B 67.9% (7 Oct 2026). The older 61.2% (3B) and 72.5% (7B) were on 80 questions and older data, so they
   aren't comparable. `docs/finetune/RESULTS-TEMPLATE.md` has a table for the before and after.

Expect 45–75 minutes in Colab, most of it training (about 4.2 million tokens per epoch).

## What's here

| File | What it is |
|---|---|
| `finetune_aiwealth_advisor.ipynb` | The notebook. Each step has a plain-English explanation above it. |
| `data/train.jsonl`, `data/valid.jsonl` | The dataset, described in `data/DATASET.md`. |
| `qwen2.5-tools.template` | The prompt template Ollama uses for the fine-tuned model. It matches the one the model was trained with. |

## Regenerating the data

```powershell
dotnet run --project Tests\AIWealthSimulator.Eval -c Release -- --dataset LocalAI\finetune\data --count 1500 --seed 7
```

The same seed always gives the same file.

## Checked, and not checked

- **Checked on the PC:**
  - Every conversation renders through Qwen 2.5's own chat template, tools and tool calls included (1,500 of 1,500).
  - The longest is 4,399 tokens, so the notebook's limit of 4,608 cuts nothing off.
  - Every code cell is valid Python.
  - The scoring code reads the reference tool calls and parses a Qwen-format tool call correctly.
- **Not yet run:** the notebook itself, which needs Colab's GPU. Its first real run is the test.
  Unsloth and TRL rename settings between versions. The notebook looks up the names the installed version uses
  instead of assuming them, but a Colab update could still change something. If a cell fails, its error message
  says which one.

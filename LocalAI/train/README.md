# The tutor model: dataset, training, export and evaluation

Requirement C of the brief. Why it's done this way is in
[ADR-014](../../docs/decisions/ADR-014-tutor-fine-tuning-and-serving.md).

**Folders.** Everything large lives beside the repository in `..\AIWealthSimulator-env\`, never in git:
- datasets in `ai-platform\datasets\`;
- runs in `ai-platform\runs\`;
- models in `ai-platform\models\` and `models\`;
- the converter in `llama.cpp\`.

## The steps

| Step | Command | What it does |
|---|---|---|
| 1. Passages | `dotnet run --project Tests/AIWealthSimulator.Eval -- --tutor-chunks LocalAI/train/content/kb-chunks.jsonl` | Runs the app's own `DocumentIngestion` over `KnowledgeBase/` and writes the 62 chunks to write content against |
| 2. Check the content | `python LocalAI/train/content/validate_content.py` | The hand-written items in `content/` against the real chunks ([AUTHORING.md](content/AUTHORING.md)); must report 0 problems |
| 3. Build the dataset | `dotnet run --project Tests/AIWealthSimulator.Eval -- --tutor-dataset ..\AIWealthSimulator-env\ai-platform\datasets\tutor-ds-v1` | Renders every conversation with the app's own prompts and keeps only targets the app's checks accept: `GroundedAnswers.Validate`, `Tutoring.CheckQuizAnswer`, `Tutoring.CheckSocratic`. Writes train/valid/test.jsonl and manifest.json (seed 42) |
| 4. Check the dataset | `..\AIWealthSimulator-env\train-venv\Scripts\python.exe LocalAI/train/check_dataset.py <dataset dir> ..\AIWealthSimulator-env\models\Qwen2.5-0.5B-Instruct --max-len 1280` | Every conversation's length in Qwen tokens and every target's format; must report 0 problems |
| 5. Train | `aiwealth_tutor_qlora.ipynb` on a T4 (Kaggle or Colab), written by `make_tutor_notebook.py` | QLoRA of Qwen2.5-3B-Instruct, answer-only loss. Writes the adapter, a Q4_K_M GGUF, the Modelfile, the loss chart, and run.json + metrics.jsonl |
| 6. Install | `..\AIWealthSimulator-env\train-venv\Scripts\python.exe LocalAI/train/export_model.py --base Qwen/Qwen2.5-3B-Instruct --adapter <downloaded adapter> --gguf <downloaded .gguf> --quantize none --name aiwealth-tutor:3b-ft --built-by "unsloth <version> on Kaggle"` | `ollama create` on AIWealth Advisor's Ollama (port 11535) with the stock Qwen2.5 template, plus export.json for the AI Laboratory |
| 7. Evaluate | `dotnet run --project Tests/AIWealthSimulator.Eval -- --tutor-eval --model qwen2.5:3b --data <dataset dir>`, then the same with `--model aiwealth-tutor:3b-ft` | The 140 held-out conversations through the app's `OllamaChatModel`, judged by the app's own checks. Writes docs/ai-eval/tutor-*.json and .md |
| 8. Switch it on | `"LocalAi": { "TutorModel": "aiwealth-tutor:3b-ft" }` in appsettings.json | Only if step 7 shows it is better. Without it, the main model answers |

Copy the run folder from step 5 into `..\AIWealthSimulator-env\ai-platform\runs\` so the AI Laboratory shows its loss
curves.

## Local CPU training (the measured alternative)

`train_lora.py` trains LoRA on the CPU with the same dataset and answer-only masking. It writes the same run.json and
metrics.jsonl. `export_model.py` without `--gguf` then merges the adapter, converts it with llama.cpp and quantises it.

The Stage 2 pilot measured about 45-50 s per optimiser step for Qwen2.5-0.5B on this PC's i7-7700K, about 3-4 hours per
epoch. That cost is why the tutor is trained on a GPU (ADR-014).

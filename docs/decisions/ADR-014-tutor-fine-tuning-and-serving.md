# ADR-014: The tutor is a QLoRA fine-tune of Qwen2.5-3B, trained on a free cloud GPU and served locally by Ollama

## Status
Accepted.

## Date
2026-10-13

## Context
Requirement C of the professor's brief asks for genuine fine-tuning with LoRA or QLoRA of an open-weight model:
- versioned datasets for Bloom quizzes, Socratic tutoring, structured responses, grounded question answering, safe risk
  explanations and abstention;
- train/validation/test separation with leakage prevention and label masking;
- real training metrics;
- a base-versus-fine-tuned comparison on the same held-out set;
- serving through Ollama/GGUF, with the artifacts kept apart.

The brief also says to inspect the hardware first, and to report the real limitation if it falls short.

**The hardware.** The PC's GPU is a GeForce GT 710 (Kepler, compute 3.5), which current PyTorch CUDA builds don't support.
- QLoRA needs CUDA, so it can't run here at all.
- A timed CPU pilot (Stage 2) measured LoRA on Qwen2.5-0.5B at about 45-50 s per optimiser step: about 3-4 hours per epoch.
- 1.5B is about 3× slower, and 3B would take days.

## Decision
- **Model and method:**
  - QLoRA (4-bit base via bitsandbytes, LoRA r 16 on the attention and MLP projections) on **Qwen2.5-3B-Instruct**
    (Apache-2.0).
  - Trained with Unsloth on a **free cloud T4** (Kaggle): `LocalAI/train/aiwealth_tutor_qlora.ipynb`, written by
    `make_tutor_notebook.py`.
  - The owner chose this over a CPU LoRA of a 0.5B model:
    - the brief names QLoRA, which needs a GPU;
    - a 3B tutor matches the advisor's size;
    - a single cloud run takes about an hour and leaves the PC free.
- **Dataset tutor-ds-v1** (`Tests/AIWealthSimulator.Eval --tutor-dataset`; manifest in `LocalAI/train/tutor-ds-v1.manifest.json`):
  - **Passages.** Chunks come from the real `DocumentIngestion` of `KnowledgeBase/`.
  - **Prompts.** Every prompt is the application's own: `GroundedAnswers` for grounded answers and abstention,
    `Services/Tutor/TutorPrompts` for quizzes, Socratic turns, structured concepts and risk explanations.
  - **Targets.** Every target passed the application's own checks, or the build stops or the item is left out:
    `GroundedAnswers.Validate`, `Tutoring.CheckQuizAnswer` and `Tutoring.CheckSocratic`.
  - **Content.** 543 hand-written items against the 62 real chunks (`LocalAI/train/content`, checked by
    `validate_content.py`). Risk explanations come from `RiskProfiler` and the model mixes. Openly licensed Wikipedia
    passages (CC BY-SA, attributed) are added in the training split only.
  - **Split by document.** goal-planning and accounts-and-kyc are the test documents; gains-returns-and-tax is the
    validation document. Training contexts never contain a held-out document, and no RAG evaluation question is trained on.
  - **Size and checks.** Train 924, valid 74, test 140. The longest conversation is 1,189 tokens, so nothing is cut at
    1,280. There are no carriage returns: the prompts are LF, exactly as served.
- **Training:**
  - loss only on the assistant's reply, checked on both the training and validation sets;
  - validation loss logged before training and every 20 steps;
  - `run.json` and `metrics.jsonl` written in the shape the AI Laboratory imports.
- **Serving:**
  - a Q4_K_M GGUF imported with `LocalAI/train/export_model.py --gguf` as `aiwealth-tutor:3b-ft` on AIWealth Advisor's own
    Ollama (port 11535);
  - prompted with the project's stock Qwen2.5 template;
  - `LocalAi:TutorModel` selects it, falling back to the main model when it isn't installed;
  - `export.json` records the base, adapter, GGUF (bytes, SHA-256, type, builder) and Ollama model, and the AI
    Laboratory imports them as a chain of model versions.
- **Evaluation:**
  - `Tests/AIWealthSimulator.Eval --tutor-eval` sends the 140 held-out conversations to `qwen2.5:3b` (the stock base,
    Q4_K_M, same template) and to `aiwealth-tutor:3b-ft` through the application's `OllamaChatModel`, with the same
    structured output;
  - every reply is judged by the application's own checks, so a score means "what the app would accept";
  - reports go to `docs/ai-eval/tutor-*.json`. No improvement is claimed unless these numbers show it.

## Alternatives considered
- **LoRA of Qwen2.5-0.5B on the CPU** (the Stage 2 plan): genuinely on this PC, but about 2.5-4 hours of full CPU per
  epoch, and a 0.5B tutor is a step down in quality from the 3B and 7B models the app already uses. Kept as the measured
  reason for the decision. The pilot and `train_lora.py` show the local pipeline works.
- **Prompting only.** The brief excludes it explicitly ("do not silently substitute prompting for training").
- **A larger model (7B)** on the free T4: possible with QLoRA, but slower to train and to serve on this CPU, and the
  tutor's tasks are short and structured.

## Consequences
- Training is not on the project PC, and the report says so plainly. The model, its weights and all inference stay
  local, and no cloud model is used at serving time.
- The training data, prompts and checks are shared with the application. A change to a prompt or a check means
  rebuilding tutor-ds-v1 and retraining, and the manifest's version records which one a model was trained on.
- Quizzes the application's check rejects (7 of 129 training items) aren't trained on. Socratic tutoring is trained and
  served single-turn only.

## Update, 14 Oct 2026: the Socratic regression and the current candidate

- **The current tutor candidate is `aiwealth-tutor:3b-ft3`.** It was trained on `tutor-ds-v3`: v1 plus 160 Socratic
  turns, each asking an open question.
- **Scores on the same 140 held-out conversations (v1's test file, byte for byte):**
  - Socratic 72.7%: the base model's level, up from 50.0% for 3b-ft.
  - Overall 90.7% (3b-ft 87.1%, base 50.7%).
- **The intermediate `tutor-ds-v2` (3b-ft2) didn't fix it.** Many of its new turns asked yes/no questions, which taught
  the model to put the answer in the question.
- **Datasets after v1 are composed, not rebuilt** (`LocalAI/train/compose_tutor_ds.py`). The valid and test splits
  stay identical, so each comparison isolates the new data.
- **Serving:** 3b-ft3 is served through the app's own client (Ask, Quiz and Tutor verified by netsentry-df's
  serve_check). The Socratic mode can still be routed to qwen2.5:3b through the per-mode model setting; they score
  the same.
- **Details:** `docs/finetune/TUTOR-RESULTS.md`.

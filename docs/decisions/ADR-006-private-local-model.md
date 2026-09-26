# ADR-006: Replace Claude with a private local model (AIWealth Advisor)

## Status
Accepted. Supersedes the provider choice in ADR-002; ADR-002's grounding design still stands.

## Date
2026-09-26

## Context
The project owner asked for the co-pilot to run on a local AI instead of Claude, trained for this app, and kept completely separate from another project's Ollama installation on the same PC. The PC has a 4-core CPU, 48 GB RAM and a GeForce GT 710 (2 GB). That GPU can't run or train modern models, so everything runs on the CPU.

## Decision
- **Runtime:** a private Ollama instance in `LocalAI/`, with its own CPU-only engine copy, port 11535, model folder and models. It is started and stopped by scripts that touch only that instance.
- **Models:** `aiwealth-advisor:3b` (default) and `aiwealth-advisor:7b`, built from Qwen 2.5 Instruct models, which support tool calling, with a low temperature and a stable default prompt.
- **Integration:** the app talks to Ollama's `/api/chat` through `IChatModel` / `OllamaChatModel` with plain `HttpClient`, and the Anthropic SDK is removed. The tool loop, history limits, rules fallback and audit trail from ADR-002 are kept.
- **"Training":**
  - Grounding: seven simulator tools, a tool guide in the prompt, `_text` and `_meaning` fields, and an approved knowledge base.
  - A grounding check that flags any ₹ or % figure no tool produced.
  - An 80-question evaluation that decides which model is the default.
  - A fine-tuning kit (generated dataset, Colab notebook, install script), used only if the evaluation shows the base model isn't good enough.

## Alternatives considered
- **Keep Claude.** It's the most capable option, but it was rejected by the requirement to use a local AI.
- **Reuse the existing local Ollama.** Simplest, but it belongs to another project. Shared models, settings and upgrades could break either project. Rejected.
- **Fine-tune on this PC.** Not practical: the GPU isn't supported for training, and CPU training of a 3B model would take days. It moves to a free cloud GPU notebook instead.
- **Train a model from scratch.** Needs GPU-cluster scale compute. Also unnecessary, because the simulator supplies the knowledge the answers depend on.
- **Other local runtimes (llama.cpp server, LM Studio).** Workable, but Ollama was already installed, supports tool calling for these models, and is easy to script.

## Consequences
- Portfolio data never leaves the PC, and there's no API cost or key to manage.
- Answers are slower (about 15–40 s on this CPU) and weaker at multi-step reasoning than Claude. The grounding check and the evaluation make those weaknesses visible instead of hidden.
- About 6.6 GB of model files live in `LocalAI/models/`, excluded from git.
- The 3B base model's licence (Qwen Research Licence) limits commercial use. The 7B model is Apache 2.0.

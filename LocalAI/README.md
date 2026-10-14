# AIWealth Advisor: the private local AI

AIWealth Advisor is the AI co-pilot behind AIWealthSimulator and the Arthya dashboard demo. It runs entirely on this PC.
No portfolio data or questions leave the machine, and no cloud AI service or API key is needed.

## Kept separate from other AI on this PC

It shares nothing with any other Ollama installation, such as the netsentry project's instance on port 11434:

| | AIWealth Advisor | Any other Ollama |
|---|---|---|
| Engine | Its own copy in `LocalAI\runtime\` (CPU build) | Its own install |
| Address | `http://127.0.0.1:11535` | Usually `11434` |
| Model files | `LocalAI\models\` | Its own folder |
| Models | `aiwealth-advisor:3b`, `aiwealth-advisor:7b` | Its own |
| Settings | Set per session by `ai-env.ps1`; nothing is written to Windows settings | Its own |

`stop-ai.ps1` and `AIWealthSimulator.exe --stop` stop only processes started from `LocalAI\runtime\ollama.exe`. The AI only listens on `127.0.0.1`, and only pages served from this PC (`http://localhost`, `http://127.0.0.1`) may call it.

## Scripts

| Command | What it does |
|---|---|
| `.\LocalAI\setup-ai.ps1` | One-time setup. Downloads the Qwen 2.5 base models (about 6.6 GB) and the `nomic-embed-text` embedding model for the knowledge base (about 270 MB) into `LocalAI\models\`, and builds both AIWealth Advisor models from `Modelfile.3b` and `Modelfile.7b`. `-SkipSevenB` sets up only the 3B model. |
| `.\LocalAI\start-ai.ps1` | Starts AIWealth Advisor in the background. Safe to run twice. `dist\AIWealthSimulator.exe` does this for you, with the same settings, and stops it again when you close it. |
| `.\LocalAI\stop-ai.ps1` | Stops it. |
| `.\LocalAI\ai.ps1 <command>` | Runs an Ollama command against this instance only, for example `.\LocalAI\ai.ps1 list` or `.\LocalAI\ai.ps1 ps`. |
| `.\LocalAI\run-eval.ps1` | Scores the models on the 80-question evaluation. Reports go to `docs\ai-eval\`. |
| `.\LocalAI\install-finetuned.ps1 -Gguf <file>` | Adds a fine-tuned model as `aiwealth-advisor:3b-ft` and evaluates it. |

On a fresh copy of the project, `runtime\` is empty because git doesn't store it. Copy `ollama.exe` and the files directly inside `lib\ollama\` from any Ollama 0.34+ install for Windows. The CUDA, ROCm and Vulkan subfolders aren't needed, since this runs on the CPU.

## Connecting the app

`appsettings.json`:

```json
"LocalAi": {
  "Enabled": true,
  "BaseUrl": "http://127.0.0.1:11535",
  "Model": "aiwealth-advisor:7b",
  "MaxToolRounds": 5,
  "TimeoutSeconds": 300,
  "Temperature": 0.2,
  "ContextTokens": 8192
}
```

The default is the 7B model, which passed 72.5% of the evaluation against 61.2% for 3B ([results](../docs/ai-eval/README.md)). On a slower PC, set `"Model": "aiwealth-advisor:3b"`: it answers in about a third of the time. If AIWealth Advisor isn't running, the co-pilot says so and answers from the built-in rules engine. The dashboard demo is served by the web app at `/demo/arthya.html`. Its model menu switches between 3B and 7B.

## How the model is "trained" for this job

Training a language model from scratch needs a GPU cluster, and this PC's GPU (GeForce GT 710, 2 GB) can't be used for training at all. AIWealth Advisor doesn't need new knowledge anyway: the simulator already computes every number. The model's job is to choose the right simulator tool and explain its result plainly. It is prepared for that in four layers:

1. **Grounding.** The model gets twelve read-only tools backed by the simulator: `get_portfolio`, `get_transactions`, `scheme_performance`, `get_onboarding_status`, `sip_calculator`, `project_goal`, `simulate_sip`, `stress_test`, `risk_metrics`, `compare_funds`, `lookup_knowledge` and `get_suggestions` (the rule-based suggestions, which the model only explains). The system prompt gives a numbered tool guide. Tool outputs include pre-formatted amounts such as `current_value_text: "₹5.08 L"`, plus `_meaning` fields that explain ranges.
2. **An approved knowledge base.** 19 short articles cover the riskometer, SIPs, NAV, ELSS, capital gains, exit loads, KYC, VaR, Monte Carlo and more. The model quotes these instead of relying on its own memory.
3. **Checking every answer.** Every ₹ amount or % in an answer is compared with the numbers the tools returned. Any mismatch is shown to the user as "Check these figures".
4. **Measurement, then fine-tuning if needed.** The evaluation asks 84 questions and scores each one: right tools, correct figures, no unverified figures, and safe behaviour. Failures lead to fixes in tools and prompts, and the evaluation is run again. If the base model still falls short, the fine-tuning kit below trains it on examples generated from the simulator.

### Fine-tuning kit (`finetune\`)

1. **Generate data on this PC:**

   ```powershell
   dotnet run --project Tests\AIWealthSimulator.Eval -- --dataset LocalAI\finetune\data --count 1500
   ```

   Each example is a question, the correct tool call(s), the real tool output from a random household, and an answer written only from that output. The evaluation's household and questions are excluded, so the evaluation stays a fair test.
2. **Train on a free cloud GPU.** Open `finetune\finetune_aiwealth_advisor.ipynb` in Google Colab or Kaggle with a T4 GPU, upload `train.jsonl` and `valid.jsonl`, and run all cells. It LoRA fine-tunes Qwen 2.5 3B and exports a GGUF file. The notebook follows Unsloth's documented API but hasn't been run from this PC.
3. **Install and compare.** Run `.\LocalAI\install-finetuned.ps1 -Gguf <downloaded file>`. It builds `aiwealth-advisor:3b-ft` with the same prompt template (`finetune\qwen2.5-tools.template`) and runs the evaluation. Switch `LocalAi:Model` only if it scores better.

## Speed on this PC

The PC has an Intel i7-7700K (4 cores) and 48 GB of RAM, and runs on the CPU only. With the 3B model loaded, generation runs at about 4 words a second, so a typical answer with one or two tool calls takes 15–40 seconds. The first question after a start also loads the model, which adds about 15 seconds. Measured times for every question are in `docs\ai-eval\`.

## Licences

- `aiwealth-advisor:3b` is built on Qwen 2.5 3B Instruct, under the **Qwen Research Licence**. That's fine for coursework and demos; check it before any commercial use.
- `aiwealth-advisor:7b` is built on Qwen 2.5 7B Instruct, under **Apache 2.0**.
- The Ollama engine is MIT-licensed. Licence files for the bundled libraries are in `runtime\lib\ollama\`.

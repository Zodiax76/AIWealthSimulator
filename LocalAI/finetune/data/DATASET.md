# AIWealth Advisor fine-tuning dataset

| File | Conversations | Generator seed |
|---|---|---|
| `train.jsonl` | 1,500 | 7 |
| `valid.jsonl` | 75 | 1007 |

## How it was made

`Tests/AIWealthSimulator.Eval/DatasetGenerator.cs` builds random households through the simulator's real services,
using the in-memory store. Each household is onboarded (one in ten is still waiting for review), holds 3–6 schemes
bought on past dates at their synthetic NAVs, and has goals in 80% of cases.

Each conversation contains:
1. the system prompt the app really uses;
2. a client question;
3. the correct tool call(s);
4. the tool's real output, from running the simulator;
5. an answer written only from that output.

Questions are grouped by the tool they teach, and a group is drawn first, so every tool gets a fair share.

## Contents (training set)

| First move | Conversations |
|---|---|
| get_portfolio | 198 |
| get_onboarding_status | 135 |
| simulate_sip | 128 |
| get_suggestions | 123 |
| compare_funds | 122 |
| sip_calculator | 122 |
| no tool (refusals, off-topic, prompt injection) | 117 |
| risk_metrics | 116 |
| lookup_knowledge | 115 |
| get_transactions | 110 |
| project_goal | 109 |
| stress_test | 98 |
| scheme_performance | 98 |

There are 572 distinct question wordings. A conversation can use more than one tool: a goal question calls
`get_portfolio` and then `project_goal`.

## Version 2 (14 Oct 2026): rendered as Ollama serves it

The first version was trained through Hugging Face's chat template, which lays out the tools differently from
Ollama's. The fine-tuned model then made no tool calls in Ollama (`docs/finetune/FINDING-TOOL-TEMPLATE-MISMATCH.md`).
Version 2 has the same 1,575 conversations, regenerated from an LF checkout with the same seeds. They are identical
to version 1 apart from `\r\n` becoming `\n` in the system prompt, as the app sends it. Each row also gains:

- `text`: the conversation rendered by Ollama's own template code (`LocalAI/finetune/ollama-render`, Ollama 0.34.3,
  `qwen2.5-tools.template`), ending with `<|im_end|>`. The notebook trains on this.
- `turns`: where each assistant reply starts in `text`. `text[:turns[i]]` is exactly the prompt Ollama renders for
  that reply.

To rebuild:

    dotnet run --project Tests/AIWealthSimulator.Eval -c Release -- --dataset <raw dir>
    python LocalAI/finetune/render_dataset.py --in <raw dir> --out LocalAI/finetune/data
    python LocalAI/finetune/render_dataset.py --check-live LocalAI/finetune/data --model qwen2.5:3b

Checks:
- **Live check: 5/5.** For each first move, Ollama's chat prompt and the rendered text have the same token count
  (1,956 to 1,960), and greedy decoding makes the same tool call with the same arguments. A one-space control
  changes the count each time.
- **Tokenizer:** Qwen's tokenizer counts the first prompt at the same 1,956 tokens. Every reply's prompt is a token
  prefix of its training text (75/75 validation conversations).
- **Length:** the longest conversation is 4,124 tokens, under the notebook's 4,608.

## Version 3 (14 Oct 2026): broader fund comparisons

aiwealth-advisor:3b-ft2 (trained on v2) answered every fund comparison of the 84-question evaluation with nothing.
It wrote the arguments as a bare list (`"arguments": ["Balanced Advantage", "Corporate Bond", "Liquid"]`), which
Ollama's tool-call parser can't read, so the app got no text and no call. All 122 comparison conversations in v1/v2
used two wordings, always two funds and always the catalogue name, so anything else fell outside what it had learnt.

Version 3 regenerates the data with `DatasetGenerator.CompareIntent` broadened:
- 2 or 3 schemes;
- names as clients write them ("Flexi Cap Fund", "Flexi Cap", "Flexi Cap fund"), passed to the tool as written;
- eleven wordings. The evaluation's own questions stay excluded by exact match.

Result: 138 comparison conversations (40 with three schemes, 36 with "fund" in lower case), and the real tool
resolved every name. Rendered and checked as in v2: the longest conversation is 4,195 tokens, and every reply's
prompt is a token prefix of its text (75/75). Because the generator draws from one random stream, every other
conversation was redrawn too: same generator, same seeds, different households.

## Version 4 (14 Oct 2026): the tool name quoted in the prompt as in the answers

Through the app's real prompt, ft3 wrote `"name": compare_funds` (unquoted) in 9 of 12 comparison samples, which
Ollama's parser can't read (`docs/finetune/TRACE-EMPTY-COMPARISONS.md`). Its training text always quoted the name,
but the prompt showed it unquoted twice: the template's instruction line `{"name": <function-name>, ...}` and Ollama's
tool list.

Version 4 makes three changes:
- **The template.** The data is rendered with `LocalAI/finetune/qwen2.5-tools-quoted.template`, whose instruction line
  is `{"name": "<function-name>", ...}`, and the model is served with the same template.
- **Comparison wordings.** Nine more: attribute questions and "is either too risky for me?" follow-ups, two- and
  three-scheme forms. The evaluation's sentences are still excluded.
- **The gate.** The 24 questions in `LocalAI/finetune/gate/comparisons.json` are excluded by exact match.

Checks: 142 comparisons (43 with three schemes), every name resolved by the real tool (with the deterministic
aliases, 9eb06d9), the quoted line in all 1,575 conversations, longest 4,195 tokens, token prefixes 75/75.

**Acceptance gate:** `LocalAI/finetune/gate/gate.py` runs the 24 held-out questions through the app's captured prompt,
5 seeds each at temperature 0.2, through Ollama 0.34.3's parser. At least 95% of the samples must be readable calls
before the model is installed.

## Version 5 (19 Oct 2026): sentence shapes the comparisons hadn't covered

aiwealth-advisor:3b-ft4 (v4) passed 22 of the 24 gate questions 5/5 but failed two, 9 samples in all. In each it wrapped
the arguments in a list (`"arguments": ["Harbour Bank (Demo)", ...]` or `[{"funds": [...]}]`), which Ollama's parser
can't read (`docs/finetune/TRACE-EMPTY-COMPARISONS.md`). The bracketed names weren't the cause: 120 of v4's 138
comparisons already named a "(Demo)" stock or "Tax Saver (ELSS)". The two questions had shapes v4 never used: a
singular "How does X ... ?" and a request starting "Tell me ...".

Version 5 changes only `DatasetGenerator.CompareIntent`, adding wordings in shapes v4 lacked:
- 13 two-scheme forms: singular "How does the X compare with the Y?", requests ("Explain how...", "Show me...",
  "Break down...", "Walk me through..."), "X versus Y", "Should I pick X or Y?" and others;
- 6 three-scheme forms of the same kinds.

The gate's own idioms ("stack up", "differences between", "contrast", "weigh up", "torn between", "what separates",
"next to each other") are kept out of the new wordings, so the gate still tests wordings the model hasn't seen.
Same seeds and count, so the share of each tool is unchanged and every household is redrawn.

Checks: 138 comparisons (40 with three schemes), every one with object arguments; no gate or evaluation question in
either file; the quoted instruction line in all 1,575 conversations; live check 5/5 (Ollama's prompt equals the
rendered text, through the quoted template).

**Result:** ft5 gives 100/120 readable gate samples (83.3%), below ft4, and fails the gate
(`docs/finetune/TRACE-EMPTY-COMPARISONS.md`, round 5).

## Fairness

- The 84 evaluation questions (`Tests/AIWealthSimulator.Eval/cases.json`) are excluded by exact match, and none
  appears in the training set.
- The evaluation's demo household is never used.

## Licence and privacy

- **Privacy:** everything is synthetic. The households, names, NAVs and stocks are invented by the simulator, so
  no real person's data is in it.
- **Licence:** the model it trains, Qwen 2.5 3B Instruct, is under the Qwen Research Licence.

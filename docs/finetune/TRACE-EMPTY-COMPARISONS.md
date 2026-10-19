# Trace: why aiwealth-advisor:3b-ft3 gives empty replies to fund comparisons

**Date:** 14 Oct 2026.
**Scope:** the four comparison cases that came back empty in the 84-question harness: C01, C02, C03 and C07.
**Code:** `pre-merge-review` at a09b40a, which includes the empty-reply fallback c7f3294.
**Model:** `aiwealth-advisor:3b-ft3` on AIWealth's Ollama 0.34.3 (11535).

**Evidence:**
- `docs/finetune/evidence/trace-empty-comparisons-requests.jsonl`: the four requests the app sent, and Ollama's replies.
- `docs/finetune/evidence/trace-empty-comparisons-3b-ft3.json`: the replays and the parser's output.

**Tools:** `LocalAI/finetune/trace/proxy.py` and `trace.py`, plus `LocalAI/finetune/ollama-render` (`.` renders, `parse/` parses).

## How it was traced

1. **The app's real request.** A logging pass-through on 11536 forwarded to 11535 and recorded each /api/chat
   request and reply. The eval harness ran the four cases with `--url http://127.0.0.1:11536`.
2. **What Ollama returned to the app.** The recorded reply.
3. **The model's raw text.** The recorded messages and tools were rendered by Ollama's own template package
   (`ollama-render`, built against `github.com/ollama/ollama v0.34.3`). The prompt was sent with `raw: true`, using
   the request's own options (temperature 0.2, num_ctx 8192). The app sends no seed, so seeds 1–3 were sampled.
4. **What Ollama's tool-call parser makes of that text.** `ollama-parse` runs Ollama 0.34.3's own `tools.Parser`,
   as `server/routes.go` does for /api/chat.
5. **What the app does with the reply.** Read from the code.

## What each stage showed

| Case | 1. App request | 2. Ollama's reply to the app | 3. Raw model text (3 samples) | 4. Parser on that text |
|---|---|---|---|---|
| C01 Flexi Cap vs Bluechip Index | system + user, 12 tools | content "", tool_calls none | 3/3 `{"name": compare_funds, "arguments": {"funds":["Flexi Cap","Bluechip Index"]}}` | no call, content "" |
| C02 Corporate Bond vs Gilt | same | content "", none | 1 × `"arguments": [{"Corporate Bond fund","Gilt fund"}]`; 2 × correct `{"name": "compare_funds", "arguments": {"funds":[…]}}` | none for the first; a correct call for the other two |
| C03 Small Cap vs Liquid | same | content "", none | 3/3 `{"name": compare_funds, …}` | no call, content "" |
| C07 Small Cap vs Midcap 150 | same | content "", none | 3/3 `{"name": compare_funds, …}` | no call, content "" |

- **The request is fine.** It has the expected system prompt (the same sha256 for all four), the question, the 12
  tools and the app's options. There are no earlier turns.
- **The arguments are now right.** 11 of 12 samples write `{"funds": [...]}` (ft2 wrote a bare list), with the
  scheme names as the client wrote them.
- **The model writes the tool name without quotes** in 9 of 12 samples (`"name": compare_funds`). That isn't JSON.
  Ollama's parser (`tools/tools.go`, `findArguments`) can't decode the enclosing object, so it finds no call. With the
  Qwen2.5 tag `<tool_call>`, `Parser.Content()` is "" at the end of the stream. The /api/chat reply therefore has
  neither content nor tool_calls, which is exactly what the app received (stage 2).
- **C02 is the same failure at a lower rate.** Two of three samples are valid. The recorded reply was empty because
  the app's single request (no seed) drew a malformed one.
- **The app's handling.**
  - `Services/AIService.cs`, `ToolLoopAsync`: a reply with no tool calls sets `c.Answer = reply.Content.Trim()`, an
    empty string.
  - `Services/Pipeline/Hooks.cs:293`, `OutputSchemaHook`: blocks it as "empty answer".
  - The fallback then answers from the rules (source `rules` in the harness report).
  - The client sees a rules answer, not a blank one, but the model's comparison is lost.

## Conclusions

- **This is a model-level problem.** The fine-tuned model writes the tool name unquoted for compare_funds.
  - The training text always quotes it: 138 of 138 compare_funds calls in advisor dataset v3, as Ollama renders them.
  - The prompt shows it unquoted twice: the template's instruction line (`{"name": <function-name>, ...}`) and
    Ollama's tool list (`{compare_funds Side-by-side …}`).
  - Serving the same weights with a template whose instruction line quotes the name also passed only 1 of 7
    comparisons. So that line alone isn't the cause, and the test model was removed.
- **App-side name aliases (C04 and C06's "Gold fund of fund" and "ELSS fund") don't help these four.** Ollama drops
  the call before the app sees it. The aliases are still needed for C04 and C06.
- **Other tools are unaffected in what was measured.** P01 (get_portfolio, no arguments) gives a valid call in 8/8
  samples at today's date.

## Recommendation

**Retraining:** a v4 retrain is justified only for this defect: the tool name left unquoted after a list argument.
Wait for df's alias fix and its re-evaluation first, so the two effects stay separate.

**Data:** if v4 goes ahead, a targeted change. Train on the evaluation's comparison wordings, generalised and never
copied, with the arguments as written, plus more three-scheme calls.

**Gate before installing:** a held-back set of comparison questions (never in training) goes through the real app
prompt with `trace.py`. The new model must give a call Ollama can parse in at least 95% of samples before it is
installed. ft3 manages 2 of 12 on these four.

**Serving until then:** the 7B advisor, as now.

## Advisor v4 and its acceptance gate (14 Oct 2026, evening)

**What changed in v4:**
- The data and the served template use the quoted instruction line `{"name": "<function-name>", ...}`.
- There are nine more comparison wordings.
- The 24 gate questions are held out of the data.

Details: `LocalAI/finetune/data/DATASET.md`, version 4.

**The gate** (`LocalAI/finetune/gate/gate.py`): 24 held-out comparison questions go through the app's captured prompt,
each served with the model's own template, at 5 seeds and temperature 0.2. Ollama 0.34.3's parser reads each output.
At least 95% of the samples must be readable.

| Model | Readable compare_funds calls | Gate (≥ 95%) |
|---|---|---|
| aiwealth-advisor:3b-ft3 (stock template) | 42/120 (35.0%) | fail |
| aiwealth-advisor:3b-ft4 (quoted template) | 111/120 (92.5%) | **fail** |
| aiwealth-advisor:3b-ft5 (dataset v5, 19 Oct) | 100/120 (83.3%) | **fail** |

- **The unquoted name is gone.** Every v4 sample quotes `"compare_funds"`, and 22 of the 24 questions are 5/5,
  including the wordings ft3 got 0/5 on ("Side by side…", "Contrast X with Y", "How different are…").
- **The 9 failures are a different, narrower defect.** On two questions, both naming a scheme with a bracketed part
  ("Harbour Bank (Demo)", "Tax Saver (ELSS) Fund"), the arguments are wrapped in a list:
  - `"arguments": ["Harbour Bank (Demo)", "Bluechip Index fund"]` (a bare list);
  - `"arguments": [{"funds": [...]}]` (the right object, but inside a list).
  
  Ollama's parser needs an object, so these drop.
- **Decision, by the rule agreed before training:** v4 fails the gate, so it is **not installed in the app**. It is
  registered on 11535 under `aiwealth-advisor:3b-ft4` for testing only. The app keeps the 7B advisor. There is no
  further retrain without the user's approval.
- **If a v5 is approved:**
  - add comparisons whose scheme names contain brackets (the "(Demo)" stocks and "Tax Saver (ELSS)"), in the wordings
    that failed;
  - keep the gate unchanged.
  
  Raw outputs: `LocalAI/finetune/gate/gate-aiwealth-advisor-3b-ft4.json`.

## Round 5 (19 Oct 2026): more sentence shapes didn't help

Dataset v5 (`LocalAI/finetune/data/DATASET.md`) added 19 comparison wordings in the shapes ft4 failed on, keeping the
gate's idioms out. Trained on Kaggle the same way (1 epoch, quoted template) and served with ft4's exact template and
settings, `aiwealth-advisor:3b-ft5` gives **100 of 120 readable samples (83.3%), below ft4's 92.5%**, so it fails the
gate and is not installed and gets no 84-question run.

- Each question is either 5/5 or 0/5: the defect is systematic, not sampling noise.
- G2-07 and G2-08 still fail. G2-12 ("How different are...") and G3-11 (two "(Demo)" stocks and a fund) now fail too,
  though ft4 passed them. Every failure is the same shape as ft4's, with the arguments wrapped in a list:
  `[{"funds": [...]}]`, `["A", "B"]`, `[{"A", "B"}]` or `[{"funds": "A,B"}]`.
- Regenerating the data redraws every household, so which questions fail moves between rounds. More wordings didn't
  remove the list habit.

**Conclusion:** two retrains (v4, v5) haven't reached 95%, and v5 went backwards, so another data-only round is
unlikely to converge. A repair in the app isn't a small change either. Run through Ollama 0.34.3's own parser
(`ollama-parse`), every failed sample comes back with content `""` and no tool call, so `/api/chat` hands the app
nothing to unwrap (`LocalChatModel.TryParseTextToolCall` already recovers calls written as text, but only when
Ollama passes the text on). Repairing these calls would mean the app rendering the prompt itself and calling
`/api/generate` raw for the advisor, with its own parser: a new model path, not a fix. **The copilot stays on the
7B**, which makes readable comparisons; the fine-tuned 3B advisor remains an experiment. The tutor (3b-ft3) is
unaffected and is in use.

Raw outputs: `LocalAI/finetune/gate/gate-aiwealth-advisor-3b-ft5.json`.

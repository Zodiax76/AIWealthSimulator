# Finding: the tool-calling fine-tune (aiwealth-advisor:3b-ft) is trained on a different prompt layout from the one Ollama serves

**Status:** found 13 Oct 2026. Root cause confirmed 14 Oct 2026 (below), and a fix is being built. The 84-question
evaluation of `aiwealth-advisor:3b-ft` is **void** until the fix is in: two attempts were stopped after about 20
questions, and no score is reported.

## Root cause (14 Oct 2026)

The cause was read in Ollama's own source at the version `LocalAI\runtime` runs (0.34.3). It was then reproduced
with that source's template package (`LocalAI/finetune/ollama-render`).

- **Ollama uses its Go template here.** The server log shows `template selection ... selected=go_template` for every
  Qwen2.5 model on 11535, `aiwealth-advisor:3b-ft` included. Ollama does not use the GGUF's own (Hugging Face)
  chat template.
- **The Go template doesn't write the tools as JSON.** Before rendering, Ollama 0.34.3 converts each tool to a
  template-only struct (`templateToolFunction`, in `template/template.go`) that has no `String()` method. So
  `{{ .Function }}` in the Qwen2.5 template is printed in Go's default struct format, and only the properties map
  is JSON. Hugging Face, for comparison, writes the whole tool as spaced JSON:
  - Ollama: `{"type": "function", "function": {get_portfolio The client's current value, ... {object <nil> <nil> [] {}}}}`
  - Hugging Face: `{"type": "function", "function": {"name": "get_portfolio", "description": "...", "parameters": {...}}}`
- **Tool calls already made are written differently too.** Ollama writes earlier calls' arguments as compact Go
  JSON with sorted keys (`{"funds":["Small Cap Fund","Roadstar Motors (Demo)"]}`).
- **The training data had `\r\n` in its system prompts.** It came from a CRLF checkout made before `.gitattributes`
  pinned `*.cs` to LF. The app now sends `\n`.

## The fix (in progress)

- `LocalAI/finetune/ollama-render` is a small Go program built against `github.com/ollama/ollama v0.34.3`. It renders
  every conversation with Ollama's own template code, so the training text is, by construction, the text Ollama
  sends. It also checks that the prompt for every reply is a prefix of the training text.
- `LocalAI/finetune/render_dataset.py` runs it over the dataset, refuses data containing `\r`, and records where
  each reply starts. With `--check-live`, it compares against a running Ollama. For a few conversations it sends
  the chat request, then the rendered text as a raw prompt. The server must reuse the whole first prompt from its
  cache, and give the same reply.
- The notebook trains on that text (`text`, `turns`) and no longer uses Hugging Face's template.

## What happened

- **The symptom.** In the 84-question evaluation, the fine-tuned tool-calling model failed almost every question with
  "called []". Ollama returned an empty reply and no tool call.
- **The weights are fine.** Given the prompt exactly as it was rendered in training (Qwen's Hugging Face chat
  template, sent raw), the same model writes a correct call, e.g. `<tool_call>{"name": "scheme_performance",
  "arguments": {}}</tool_call>`, where the expected tool is scheme_performance. The stock model picked risk_metrics.
- **The prompt differs.** For one question, Hugging Face's template renders 2,228 tokens and Ollama's Qwen2.5 template
  renders 1,956. The two templates describe the tools differently: Python's `tojson` with spaces in training, and
  Go's compact JSON with Ollama's own layout at serving.
  - The stock model copes with either.
  - The fine-tuned model learned the training layout. On Ollama's layout, what it writes isn't parsed into a tool call,
    and Ollama drops it.
- **Two other causes were found and fixed on the way, but weren't enough:**
  - the model's Ollama template had `\r\n` (from a CRLF checkout);
  - it lacked the stock advisor's parameters.

## What it affects

- **Only models trained for Ollama's `tools` field:** the old-design tool-calling dataset
  (`LocalAI/finetune/data/train.jsonl`) and `aiwealth-advisor:3b-ft`.
- **Not the tutor (aiwealth-tutor:3b-ft):** its prompts carry no tool definitions, so the Qwen2.5 template renders
  them identically. Its 87.1% stands, and it was measured through the app's own client.
- **Not NetSentry's Ask model or the Companion's model:** neither uses Ollama's `tools` field.

## The fix first proposed (13 Oct)

The 13 Oct proposal is now "The fix (in progress)" above. Rendering with Ollama's own template package replaces
both "capture the prompt Ollama builds" and "port its template to the builder". The live check is the guard it
asked for.

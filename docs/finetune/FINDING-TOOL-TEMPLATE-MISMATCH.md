# Finding: the tool-calling fine-tune (aiwealth-advisor:3b-ft) is trained on a different prompt layout from the one Ollama serves

**Status:** open, found 13 Oct 2026. The 84-question evaluation of `aiwealth-advisor:3b-ft` is **void** until this is fixed:
two attempts were stopped after about 20 questions, and no score is reported.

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

## The fix (proposed)

1. **Render the tool-calling training data exactly as Ollama renders it.** Either:
   - capture the prompt Ollama builds: a separate Ollama instance on a spare port with `OLLAMA_DEBUG=1` logs the
     rendered prompt;
   - or port its Qwen2.5 template and Go's JSON encoding to the dataset builder, checked against captured prompts
     token for token.
2. **Rebuild** the tool-calling dataset in that layout, **retrain** on Kaggle (about an hour), **re-register** with
   export_model.py (LF template, the stock advisor's parameters), and run the 84-question evaluation.
3. **Add a guard to the dataset check:** for a sample of conversations, the prompt Ollama renders must equal the
   prompt the training text was built from. This mismatch would then be caught before training.

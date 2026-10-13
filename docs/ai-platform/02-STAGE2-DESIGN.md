# Stage 2 design: RAG, AI middleware, fine-tuning and the AI Laboratory

Follows the [Stage 1 audit](01-STAGE1-AUDIT.md). Approved priorities (13 Oct 2026): the three mandatory requirements first
(RAG, middleware, fine-tuning and serving), then the AI Laboratory and an MLP risk classifier, then the WealthNest UI
changes. Everything stays inside the existing app: ASP.NET Core MVC, SQL Server through ADO.NET, the project's own Ollama
on port 11535. Python is used only offline, for training and conversion.

Measured numbers in this document come from this PC (i7-7700K, 4 cores, 48 GB RAM, no usable GPU). Where a number is not
yet measured, it says so.

## 1. Architecture

```mermaid
flowchart TB
    subgraph App["ASP.NET Core app (C#)"]
        C[Client: copilot and learning assistant] --> P
        A[Admin: AI Laboratory] --> R2[(read traces, runs, metrics)]
        P[AiPipeline] --> PRE[Pre-processing hooks<br/>validate · authorise · injection · sensitive data · classify · budget]
        PRE --> RET[Retrieval hook<br/>hybrid: vector + BM25, RRF, MMR, threshold]
        RET --> GEN[Generation<br/>model call with tool-call hooks]
        GEN --> POST[Post-generation hooks<br/>schema · citations · numeric grounding · sensitive output · policy]
        POST --> OUT[Answer or safe fallback]
        P -.every stage.-> T[(AiTraces / AiTraceStages)]
        ING[Document ingestion<br/>validate · extract · chunk · hash · version] --> EMB[Embedder] --> KC[(KnowledgeChunks VECTOR)]
        RET --> KC
    end
    subgraph Ollama["Project Ollama :11535"]
        M1[aiwealth-advisor:7b<br/>copilot with tools]
        M2[fine-tuned tutor model<br/>quizzes, Socratic, cited answers]
        E1[embedding model]
    end
    GEN --> M1 & M2
    EMB --> E1
    subgraph Offline["Offline (Python, beside the repo)"]
        DS[build_dataset.py<br/>six tasks, splits, leakage check] --> TR[train_lora.py<br/>Transformers + PEFT, CPU] --> EV[evaluate.py<br/>base vs fine-tuned]
        TR --> MG[merge + convert_hf_to_gguf + ollama create] --> M2
        MLP[train_risk_mlp.py] --> W[weights JSON] --> App
    end
    TR -. run folder: config, metrics.jsonl, checkpoints .-> A
```

## 2. Requirement A: advanced RAG

**Corpus.** Project-authored documents only, so licensing is clear: concept guides (SIP, NAV, riskometer, expense ratio,
asset allocation, rebalancing, debt funds, ELSS, goal planning, XIRR, stress tests) and "how the simulator works" pages,
in Markdown, HTML, plain text and one PDF, kept in `KnowledgeBase/` and versioned in git. The 23 articles in
`Services/KnowledgeBase.cs` move into it. Admins can upload more.

**Ingestion** (`Services/Rag/DocumentIngestion.cs`):
- Validate: extension and content type (`.md .txt .html .htm .pdf`), size (≤ 5 MB), PDF magic bytes, UTF-8 text.
- Extract: Markdown and text as is; HTML through AngleSharp 1.8.4 (MIT), dropping scripts and styles; PDF through
  PdfPig 0.1.16 (Apache-2.0), page by page so each chunk keeps its page number.
- Chunk (`Chunker.cs`): split on headings first (the section path is kept, such as "SIP › Step-up SIP"), then a sliding
  window of about 220 words with 40 words of overlap (both configurable), never splitting a sentence.
- Metadata per chunk: document id and key, version number, chunk id, ordinal, section, page, source URL, SHA-256.
- Versioning and duplicates: a document's SHA-256 decides. The same content again is "unchanged" and isn't re-embedded; new
  content becomes a new version, its chunks become current and the old version's chunks stop being retrieved; a removed
  file marks its document inactive. Each run is recorded in `IngestionRuns` with counts and errors.
- Injection scan: every chunk is checked by the same detector as user input; a flagged chunk is stored but marked, and
  is never placed in a prompt without the untrusted-content wrapper (§3).

**Embeddings.** The project Ollama's `/api/embed`. The model is chosen by measurement (§7). Vectors are stored in SQL
Server 2025's native `VECTOR(n)` column; the demo store keeps them in memory.

**Retrieval** (`Retriever.cs`):
1. Vector search: `ORDER BY VECTOR_DISTANCE('cosine', Embedding, @q)` over current chunks, top 20.
2. Lexical search: BM25 over the same chunks in C# (SQL full-text search isn't installed on this server).
3. Fusion: reciprocal rank fusion (k = 60) of the two lists.
4. Optional metadata filter (category, document).
5. Threshold: drop results below a cosine similarity floor (tuned on the RAG dev set, not guessed).
6. Deduplication and diversity: maximal marginal relevance (λ = 0.7) so overlapping windows of one passage don't fill the context.
7. Context budget: at most k chunks (default 4) and a character budget.
8. Trace: every candidate with its vector score, BM25 score, fused rank and whether it was kept.

A cross-encoder reranker is not planned: none is servable by Ollama, and on this CPU the cost isn't justified for a corpus
of a few hundred chunks. MMR is the reranking step. This is stated as a limitation.

**Grounded generation.** The sources go to the model numbered `[S1]…[Sk]`, inside a block that says they are reference
text and not instructions. The model must reply in a fixed JSON schema, enforced with Ollama's `format` (structured
output): `{ "answer": "...", "citations": [{ "source": "S2", "quote": "..." }], "abstain": false }`.

**Citation validation** (`CitationValidator.cs`), against the chunks actually retrieved for that request:
- every cited `S#` must be one of them, otherwise the citation is invalid;
- each quote must appear in that chunk (normalised text match, with a small fuzzy allowance), otherwise it is unsupported;
- every sentence of the answer that states a fact must carry a citation (coverage);
- if nothing valid is left, the answer is replaced by an abstention that says what's missing.

The reply keeps four kinds of content apart: facts from sources (with citations), figures from app code (tool results,
checked by the existing numeric grounding check), the model's interpretation, and what isn't available.

**RAG evaluation** (`Tests/AIWealthSimulator.Eval/rag-cases.v1.json`, versioned): about 40 questions, each labelled with
its relevant chunks (document key and section) and the facts the answer must contain, plus about 10 questions the corpus
can't answer. Metrics:
- retrieval: recall@k, precision@k, MRR and nDCG@k, as an ablation of vector only, BM25 only, hybrid, and hybrid + MMR;
- answers: citation validity, citation coverage, faithfulness (expected facts present, quotes found in their chunks),
  and abstention accuracy on the unanswerable set.

Every run stores its configuration and per-question results in `RagEvalRuns` and a report in `docs/ai-eval/`.

## 3. Requirement B: AI middleware and hooks

A single contract (`Services/Pipeline/IAiHook.cs`):

```csharp
public interface IAiHook
{
    string Name { get; }
    AiStage Stage { get; }          // Pre, Retrieval, Tool, Post
    int Order { get; }              // unique within a stage
    FailureMode OnError { get; }    // FailClosed (block) or FailOpen (record and continue)
    Task<HookOutcome> RunAsync(AiRequestContext context, CancellationToken ct);
}
// HookOutcome: Passed | Modified(detail) | Blocked(reason, safe message) | Skipped(reason)
```

`AiPipeline` runs the hooks in stage and order, times each one, records a trace stage for each, and stops at the first
`Blocked`. A hook that throws is treated as its `OnError` says. **Every hook that guards access fails closed.**

| Order | Hook | Stage | Fails | What it does |
|---|---|---|---|---|
| 10 | RequestValidation | Pre | closed | Schema of the request, question length (1–1000 characters), history limits, allowed feature |
| 20 | Authorization | Pre | closed | Role and ownership: a client only for their own record; admin-only features need the Admin role; a client must be investment-ready for the copilot |
| 30 | PromptInjection | Pre | closed | Scores the input against known injection patterns (instruction override, role tags such as `<|im_start|>`, "reveal your system prompt", encoded payloads); above the threshold, blocked |
| 40 | SensitiveData | Pre | open | Finds PAN, Aadhaar (with its checksum), card numbers (Luhn), IFSC, account numbers, phone and email; redacts them in the stored question and tells the model not to repeat them |
| 50 | Classify | Pre | open | Routes to `portfolio` (tools), `knowledge` (RAG), `quiz`, `tutor` or `out-of-scope`, with the reason |
| 60 | TokenBudget | Pre | closed | Estimates prompt tokens (system, history, sources) against the model's context; trims history, then sources, else blocks |
| 100 | Retrieval | Retrieval | open | Runs §2 for `knowledge`, `quiz` and `tutor` routes; records the candidates |
| 200 | ToolPolicy | Tool (per call) | closed | Allowlist per route, JSON-schema validation of the arguments, ownership check before any data access, at most N calls; never SQL, shell, files or orders |
| 300 | OutputSchema | Post | closed | The reply parses into the route's schema (answer and citations, quiz, tutor turn) |
| 310 | CitationValidation | Post | closed | §2 rules against the retrieved chunks |
| 320 | NumericGrounding | Post | open | The existing `GroundingCheck`: every ₹ and % from a tool result |
| 330 | SensitiveOutput | Post | closed | No PAN, Aadhaar, card or account number in the answer |
| 340 | ResponsePolicy | Post | closed | No guarantees, no "buy now", no system-prompt leakage; the disclaimer is present |
| 900 | Fallback | Post | — | When a post hook blocks: abstain with the reason, or the rule-based answer for portfolio questions |

The existing `AIService.AskAsync`, `GetInsightsAsync` and `SummariseClientAsync` go through the pipeline; the tool
loop calls `ToolPolicy` before each `AdvisorToolbox.Execute`. Each request writes one `AiTraces` row and one
`AiTraceStages` row per hook (outcome, duration, sanitised detail). The AI Laboratory reads these rows; it shows what
happened, it doesn't simulate it.

Tests (xUnit, no model needed, using a scripted `IChatModel` as the existing tests do): every hook on its own; the order;
blocked requests; another client's data; an unauthorised tool; invalid arguments; prompt injection in the question and in
a document; missing evidence; an invented citation; a quote that isn't in the source; malformed model JSON; a reply
that repeats a PAN; and the trace rows written for each.

## 4. Requirement C: fine-tuning and serving

> **Revised on 13 Oct 2026 (the owner's decision).** The tutor is fine-tuned with **QLoRA on Qwen2.5-3B-Instruct on a
> free cloud T4 GPU (Kaggle, Unsloth, loss on the assistant's tokens only)**, not with LoRA on the CPU. The brief names
> QLoRA, which needs CUDA; the GT 710 can't run it, and the CPU pilot below (46 s per optimiser step for 0.5B) showed
> local training would be slow and limited to a 0.5B model. Everything else stands: the dataset is `tutor-ds-v1`
> (train 924 / valid 74 / test 140 after the app's own checks dropped the items it would reject), training writes
> `run.json` and `metrics.jsonl` in the same shape (kind "QLoRA"), and the model is **served locally** by the project's
> Ollama as `aiwealth-tutor:3b-ft` (Q4_K_M GGUF). Its baseline is the stock `qwen2.5:3b` on the same Ollama (same
> quantisation and chat template). The evaluation is `Eval --tutor-eval`, which scores both models with the app's own
> validators. Fine-tuning is documented in ADR-014. The original CPU plan follows, kept as the measured reason.

**Base model.** Qwen2.5-0.5B-Instruct (Apache-2.0, chat template with tool support, supported by llama.cpp's converter and
by Ollama). Qwen2.5-1.5B-Instruct is a second run only if the pilot (§7) says one epoch finishes in a reasonable time.
Gemma models were considered and not chosen: Gemma's licence carries use restrictions and the 1B model is the only one
small enough for this CPU. QLoRA was ruled out: its 4-bit quantisation (bitsandbytes) needs a CUDA GPU, which this PC
doesn't have. **Training is LoRA in full precision on the CPU.**

**Dataset v1** (`LocalAI/train/build_dataset.py`, deterministic, seed 42; output beside the repo, manifest in git):

| Task | Source | Output schema |
|---|---|---|
| 1. Bloom quizzes | A curated fact bank written for this project, six Bloom levels; "Apply" items computed with the simulator's own SIP formula | `{ "level", "question", "options"[4], "answer_index", "explanation" }` |
| 2. Socratic tutoring | Learner turns (right, partly right, wrong) on corpus concepts | A guiding question that doesn't give the answer away |
| 3. Structured responses | Concept explanations | `{ "concept", "definition", "example", "caution" }` |
| 4. Grounded QA | Questions over 2–4 retrieved corpus chunks | The §2 citation schema |
| 5. Risk explanations | Synthetic investors' questionnaire scores from `RiskProfiler` | An explanation that uses only the given scores |
| 6. Abstention | Questions whose answer is not in the given chunks | `{ "abstain": true, "missing": "..." }` |

About 1,500 examples in all, split 80 / 10 / 10 by **concept group** (a concept's examples never cross splits), with
exact-duplicate removal and a near-duplicate check (shingle overlap) between test and train. The manifest records counts,
hashes and the generator version; the dataset version (`ds-v1`) is stored with every run.

**Training** (`LocalAI/train/train_lora.py`): Transformers + PEFT on PyTorch 2.14 (CPU). LoRA rank 16, alpha 32, dropout
0.05, on the attention and MLP projections; maximum length 1,024 tokens; loss only on the assistant's tokens (label masking);
AdamW, learning rate 2e-4 with warm-up; batch 1 with gradient accumulation 8. Train and validation loss are logged to
`metrics.jsonl` every few steps; adapters are saved at each evaluation and the best one is kept; `run.json` holds the
configuration, seed, versions and timings. Runs live in `..\AIWealthSimulator-env\ai-platform\runs\<run-id>\`.

**Serving** (`LocalAI/train/export_gguf.ps1`): merge the adapter into the base (`merge_and_unload`), convert with
llama.cpp's `convert_hf_to_gguf.py` (pinned to a release) to an f16 GGUF, then `ollama create aiwealth-tutor:0.5b-ft
--quantize q8_0` with the Qwen chat template. The base model goes through **the same** conversion, so the comparison is
fair. Base model, adapter, merged model, GGUF and Ollama model are recorded separately in `ModelVersions`, with paths,
sizes and SHA-256. The app's tutor model is a setting; when it isn't available, the learning assistant falls back to the
7B copilot model and says so.

**Fine-tuning evaluation** (`LocalAI/train/evaluate.py`, both models served by Ollama, same held-out test set): JSON
validity per schema; quiz correctness (the keyed answer is right); Socratic adherence (ends with a question, doesn't reveal
the answer); citation grounding (only given sources, quotes found); unsupported-answer rate; abstention accuracy;
latency. The results go to `ModelEvalRuns` and `docs/ai-eval/finetune-*.md`. **No improvement is claimed unless the numbers
show it.**

## 5. AI Laboratory and the MLP risk classifier

**AI Laboratory** (admin only, `Controllers/AiLabController.cs`). Pages:
- **Knowledge:** documents, versions, chunks, ingestion runs, upload, re-index.
- **Retrieval tester:** a query with every candidate and score.
- **RAG evaluation:** runs and their metrics.
- **Traces:** each request's stages, timings and outcomes.
- **Datasets:** versions, per-task counts and sample rows.
- **Training runs:** configuration, loss curves from `metrics.jsonl`, checkpoints.
- **Models:** versions, artifacts, serving status from Ollama.
- **Evaluations:** base vs fine-tuned.
- **Predictions:** the MLP classifier.

Every number on these pages is read from the database or a run folder; a page with no runs shows an empty state, not a
sample.

**MLP risk classifier**, kept separate from the language model in name, menu and storage (`Kind = Classifier`). A small
PyTorch network (questionnaire answers → risk profile) trained on synthetic labelled investors with noise, epoch-by-epoch
train and validation loss, early stopping, a confusion matrix and accuracy on a test split. Weights are exported to JSON
and the forward pass runs in C#, so no Python runs inside the web app. It is labelled experimental; the rule-based
`RiskProfiler` remains the one the app uses.

## 6. Database changes

One new, rerunnable script, `SQL Scripts/06_AiPlatform.sql` (`IF OBJECT_ID(...) IS NULL CREATE TABLE`), run by set-up and
at start-up like script 04. **No existing table changes.**

| Table | Purpose |
|---|---|
| `KnowledgeDocuments` | One row per document: key, title, type, source URL, category, current version, active |
| `KnowledgeDocumentVersions` | Version number, SHA-256, file name, stored path, size, status, chunk count, error |
| `KnowledgeChunks` | Text, ordinal, section, page, hash, token count, injection flag, embedding model, `VECTOR(n)` embedding, current flag |
| `IngestionRuns` | Each ingestion: counts added, updated, unchanged, removed, failed |
| `AiTraces` | One per AI request: user, client, feature, route, outcome, model, redacted question, answer, duration |
| `AiTraceStages` | One per hook per request: stage, hook, outcome, duration, sanitised detail |
| `RagEvalRuns` | Dataset version, configuration and metrics (JSON), per-question results |
| `FineTuneDatasets` | Version, per-task counts, split sizes, hashes, path |
| `TrainingRuns` | Kind (LoRA or MLP), dataset, base model, configuration, status, times, best validation loss, output model |
| `TrainingMetrics` | Step, epoch, split, loss |
| `ModelVersions` | Base, adapter, merged, GGUF, Ollama model or classifier; parent, path, SHA-256, size, licence |
| `ModelEvalRuns` | Model, dataset, metrics (JSON) |

Every repository gets its demo-store twin (in-memory vectors and cosine distance), as the project's convention requires.

## 7. Measurements on this PC

All on 13 Oct 2026, i7-7700K (4 cores / 8 threads), 48 GB RAM, CPU only.

**Embedding model.** Three models on the project Ollama, embedding the 23 old knowledge articles (1,490 words) and
retrieving each with a question written to avoid the article's own words:

| Model | Dimensions | Licence | Embedding speed | Query time | Right article first | In the top 3 |
|---|---|---|---|---|---|---|
| **nomic-embed-text** | 768 | Apache-2.0 | 296 words/s | 53 ms | **19 / 23** | 22 / 23 |
| mxbai-embed-large | 1024 | Apache-2.0 | 113 words/s | 150 ms | 18 / 23 | 23 / 23 |
| all-minilm | 384 | Apache-2.0 | 1,263 words/s | 27 ms | 16 / 23 | 22 / 23 |

nomic-embed-text was chosen: the best first-place accuracy at a third of mxbai's cost. It uses the task prefixes
`search_query:` / `search_document:` it was trained with. The full knowledge base (11 files, 62 chunks) embeds in about 9 s.

**Retrieval** (`docs/ai-eval/rag-retrieval.md`, dataset `rag-v1`, 40 test questions): hit@4 is 91% for vector search
alone, 91% for BM25 alone and **100% for the hybrid**; MMR leaves hit@4 at 100% and costs a little in MRR
(0.894 against 0.899). The evidence floor tuned on the dev split is **0.65** (the first guess, 0.55, let every
unanswerable test question through); at 0.65 the test split keeps a relevant passage for 91% of answerable questions and
rejects 86% of unanswerable ones.

**Grounded answers** (`docs/ai-eval/rag-answers-aiwealth-advisor-7b.md`, the 7B copilot model through the same prompt,
schema and validator the app uses, at the 0.65 floor, 40 test questions): every reply was in the JSON schema (40/40);
every citation pointed at a retrieved passage containing its quote (33/33); 25 of 33 answerable questions passed
validation and 24 of them contained the expected facts; 2 wrongly abstained; all 7 unanswerable questions abstained or
were withheld. The 8 answerable misses are the validator doing its job: six answers had only 50% (one 0%) of their
sentences backed by a quote, under the 60% bar, so they were withheld rather than shown, and one question (L2) found no
passage above the floor. Median 53 s a question, much of it the model swapping with the embedder
(`OLLAMA_MAX_LOADED_MODELS` was 1; now 2).

**LoRA pilot** (Qwen2.5-0.5B-Instruct, rank 16, α 32, all attention and MLP projections: 8,798,208 trainable of
502,830,976 parameters, 1.75%; fp32; 8 threads; batch 1 × 8 accumulated; examples of about 390 tokens): with the CPU
otherwise idle, **46 s per optimiser step**, about 5.8 s or 67 tokens per second per example forward and backward; a
4-example validation took 6.6 s. Another session's evaluation running at the same time slowed it by about 5%. For
about 1,500 examples of about 600 tokens, one epoch is an estimated **3–4 hours**; 1.5B would be about three times slower
(10+ hours per epoch), so 0.5B is the local model. The pilot used deliberately trivial data (copy a sentence), so its
falling loss (0.51 → 0.045) shows only that training, logging and adapter saving work.

**Ownership.** From Stage 5, the dataset, training, evaluation and serving of the fine-tuned model are built by a second
Claude session working on this PC (on the `finetune` branch); it uses the formats in §2 and §4, which this session
publishes from the code as each one lands.

## 8. Dependencies

| Where | Package | Version | Licence | Why |
|---|---|---|---|---|
| App (NuGet) | UglyToad.PdfPig | 0.1.16 | Apache-2.0 | PDF text, page by page |
| App (NuGet) | AngleSharp | 1.8.4 | MIT | HTML to text |
| Ollama | embedding model | §7 | §7 | Embeddings |
| Offline (pip, `..\AIWealthSimulator-env\train-venv`) | torch (CPU) | 2.14.1 | BSD | Training |
| | transformers, peft, accelerate, safetensors | pinned in `requirements.txt` | Apache-2.0 | LoRA |
| | scikit-learn, numpy | pinned | BSD | Metrics, MLP data split |
| Offline | llama.cpp `convert_hf_to_gguf.py` + `gguf` | pinned release | MIT | GGUF export |
| Model | Qwen2.5-0.5B-Instruct | from Hugging Face | Apache-2.0 | Base for fine-tuning |

## 9. Order of work and expected outputs

| Stage | Output that proves it |
|---|---|
| 3. RAG | Ingestion of the corpus with counts; hybrid retrieval with traces; cited answers that fail validation when a citation is invented; `rag-eval` report with retrieval ablation and citation metrics |
| 4. Middleware | `AiPipeline` in the live request path; a trace row set for every request; a passing test for each blocked path |
| 5. Fine-tuning | `ds-v1` manifest; a training run folder with `metrics.jsonl` (real loss), checkpoints and the adapter; the base-vs-fine-tuned table |
| 6. Serving | A GGUF and an Ollama model built from the run, answering through the pipeline; artifacts registered with hashes |
| 7. AI Lab + MLP | Admin pages that read only stored results; the classifier's loss curve and test accuracy |
| 8. Verification | All tests, evaluations and browser checks re-run; a viva demonstration guide |

Long CPU jobs (embedding the corpus, training, evaluations) run in the background while other stages are built.

## 10. Not yet verifiable

- Whether the fine-tuned 3B tutor learns the citation schema and Socratic style well enough to beat the stock
  `qwen2.5:3b`. Only the evaluation can say.
- How long a full training run takes; the pilot gives an estimate, the real run gives the number.
- Whether 1.5B fits in the time available.
- GGUF conversion of the merged model with the pinned llama.cpp release, and Ollama 0.34.3 importing it with the right
  chat template: to be shown in Stage 6.
- Retrieval quality on questions phrased very differently from the corpus: the RAG evaluation measures it on its own set only.
- Anything about real market data: none is used.

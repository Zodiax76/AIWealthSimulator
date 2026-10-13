# Stage 1 audit: AI engineering upgrade

Audit of the AIWealthSimulator repository against the "FINAL MASTER PROMPT" added to
`Road map to built for the AiWealthSimulator.docx` (page 29 onwards) on 13 Oct 2026. It describes what exists, measured
on this PC and in this code, and proposes the smallest plan that meets the professor's three mandatory requirements.
**No application file was changed for this audit.**

Checked at commit `1be22a4` (branch `college-brief`). Every statement below was found in the code or measured on this PC;
where something was not checked, it says so.

## 1. Existing architecture

| Layer | What is there |
|---|---|
| App | One ASP.NET Core MVC app on .NET 10 (`AIWealthSimulator.csproj`), C#, Razor views, Bootstrap 5.3, Chart.js. CSP `script-src 'self'`. |
| Data | SQL Server 2025 Express (`.\SQLEXPRESS`, version 17.0.1000.7), database `AIWealthSimulatorDB`, 21 tables (`SQL Scripts/02_CreateTables.sql`), stored procedures (`04_StoredProcedures.sql`), plain ADO.NET through `Data/Db.cs` (ADR-008). No Entity Framework. |
| Second store | `Data/DemoDataStore.cs`: the same repository interfaces in memory, used when SQL Server is absent. `WorkflowContractTests` run on both. |
| Auth | Cookie authentication, roles `Admin` and `Client`, separate login pages, lockout, a login rate limit, antiforgery on every form. |
| Portals | Client: dashboard, holdings, explore funds and stocks, compare, trade, SIPs, goals, calculator, stress test, risk profile, transactions, reports, AI insights, AI suggestions. Admin: dashboard, client list and record, section-by-section verification, assisted edits, activity log, reports. |
| Business logic | `Services/`: onboarding status machine, readiness, simulation (Monte Carlo, seeded), portfolio analytics (XIRR), health score, suggestion rules, NAV generator. All deterministic and unit-tested. |
| Tests | 447 xUnit tests (unit, contract on both stores, SQL seed, web tests through `WebApplicationFactory`), all passing on 7 Oct 2026; two Playwright browser checks (`tools/check_ui.py`, `tools/check_contrast.py`). |
| Packaging | `build-exe.ps1`: a Windows launcher exe and two macOS packages. |

## 2. Existing AI capabilities

| Capability | Where | What it really is |
|---|---|---|
| Local LLM serving | `LocalAI/` (own Ollama runtime on port 11535, models in `LocalAI/models`) | `aiwealth-advisor:3b` and `:7b` are **Modelfiles over the stock `qwen2.5:3b` / `qwen2.5:7b`** (system prompt and temperature only). **They are not fine-tuned.** |
| Tool calling | `Services/AIService.cs` (`AdvisorToolbox`, 12 typed tools) | The model calls allowlisted tools (`get_portfolio`, `project_goal`, `stress_test`, `get_suggestions`, …) that wrap the deterministic C# services. Tools only see the signed-in client's own portfolio, which is loaded on the server. |
| Grounding check | `Services/GroundingCheck.cs` | After generation, every ₹ amount and % in the answer is compared with the numbers in that request's tool outputs; unmatched figures are flagged and counted in the log. **Numbers only: no citations, no text claims.** |
| "Knowledge base" | `Services/KnowledgeBase.cs` | **23 hand-written articles in C#**, found by keyword scoring (`lookup_knowledge`). No documents, ingestion, chunking, embeddings, vector search or citations. |
| Degraded mode | `Services/RulesAssistant.cs` | A rule-based "mock mode" that answers through the same tools when the model is not running. |
| Logging | `dbo.AIAnalysisLogs` | One row per answer: question, answer, tools used, unverified-figure count, duration. No stage-by-stage trace. |
| Evaluation | `Tests/AIWealthSimulator.Eval`, `docs/ai-eval/` | 84 questions with expected facts resolved from the real tools. 7B: 57 of 84 (67.9%) on 7 Oct 2026. Measures tool use, figures, wording and safety; does not measure retrieval or citations. |
| Fine-tuning | `LocalAI/finetune/finetune_aiwealth_advisor.ipynb`, `LocalAI/install-finetuned.ps1`, `Tests/AIWealthSimulator.Eval --dataset` | A **Google Colab** notebook (Unsloth, Qwen2.5-3B, LoRA) that has **never been run** (no outputs saved), and a script to install a GGUF if one is produced. `--dataset` writes tool-calling conversations from synthetic households. |
| Fine-tuning work in progress | `..\AIWealthSimulator-env\finetune-upload\` (13 Oct 10:28), `ft-check` venv and `hf-cache` (12 Oct) | 1,500 training and 75 validation conversations (tool calling) were generated today, and the configuration and tokenizer files (not the weights) of Qwen2.5-3B, Llama-3.2-3B and Gemma-3-4B were downloaded. **No training has run.** This looks like the work of another Claude session on this PC; check with it before Stage 5 so the two don't clash. |
| ML (non-LLM) | — | **No machine-learning model is trained anywhere in the app.** Risk profiling is a scored questionnaire; suggestions are rules. |

## 3. Reusable components

- **Tool layer** (`AdvisorToolbox`): already the "approved application tools" the prompt asks for, with typed JSON schemas and
  per-client data. It becomes the tool stage of the middleware, not a rewrite.
- **Grounding check**: the post-generation numeric check stays as one post-generation hook.
- **Local Ollama runtime** on 11535, its start, stop and health scripts, and the degraded mock mode.
- **SQL Server 2025's native `VECTOR` type**: checked on this PC, `VECTOR_DISTANCE('cosine', …)` works on this Express
  instance. Embeddings can be stored and searched in the existing database, through ADO.NET, with no new vector database.
- **Evaluation harness**: the runner, report writer and per-model history extend to RAG and to base-versus-fine-tuned runs.
- **Dataset generator** (`--dataset`), the 1,500 conversations made today, and the Qwen chat-and-tools template.
- **The UI design system** (tokens, sidebar, charts, empty and error states, dark mode). The WealthNest mockup is a reskin,
  not a new UI framework.

## 4. Gaps against the professor's requirements

| Requirement | Status | Missing |
|---|---|---|
| **A. Advanced RAG with citation grounding** | Not met | Document upload and validation, text extraction (PDF, TXT, MD, HTML), chunking with overlap, metadata and versions, duplicate detection, re-indexing, embeddings, vector and hybrid (lexical + vector) retrieval, thresholds, retrieval traces, structured citations validated against the retrieved chunks, abstention, a RAG evaluation set with precision, recall and citation metrics. |
| **B. AI middleware and hooks** | Partly met | The pieces exist but are inline in `AIService` (tool allowlist, per-client tools, a numeric grounding check, a rate limit). Missing: explicit hook contracts with order and failure behaviour, request and schema validation, prompt-injection checks, sensitive-data detection and redaction, token-budget checks, output-schema and citation validation, a stage-by-stage trace stored and shown to admins, and tests for each blocked path. |
| **C. Local LoRA/QLoRA fine-tuning and serving** | Not met | No training has run. Missing: datasets for the six tasks (Bloom quizzes, Socratic tutoring, structured output, grounded QA, risk explanations, abstention), splits and leakage checks, a training script that runs on this PC, loss logging, adapter saving, a merge and GGUF conversion, an Ollama model built from the result, and a base-versus-fine-tuned comparison on a held-out set. |
| AI Laboratory (admin) | Not met | No pages for documents, retrieval, traces, datasets, experiments, loss curves, model versions or serving status. |
| Client learning assistant | Partly met | Copilot exists; quizzes, Socratic tutoring and cited answers do not. |
| WealthNest UI | Partly met | The design system exists; the WealthNest branding, its navigation groups and the mockup's layouts do not. The product name is hard-coded in five views; there is no setting for it. |
| Operations modules in §5 (tickets, mandates, bank approval, order status, RM master, family accounts) | Not met | None exist. They are large new business modules and are **not part of the three mandatory requirements**; see the recommendation in §8. |

## 5. Hardware and dependency constraints (measured 13 Oct 2026)

| Item | Finding | Consequence |
|---|---|---|
| CPU | Intel i7-7700K, 4 cores / 8 threads | Training runs on the CPU. |
| RAM | 48 GB | Enough to train LoRA on a 0.5B or 1.5B model in full precision. |
| GPU | GeForce GT 710, 2 GB, Kepler (compute 3.5) | Current PyTorch CUDA builds don't support it. **No GPU training, and no QLoRA locally** (bitsandbytes 4-bit needs CUDA). Local training is **LoRA on the CPU**. |
| Python | 3.14.4 (venv in `..\AIWealthSimulator-env\venv`) | PyTorch 2.14.1 (CPU) and PEFT 0.21.2 are published for it; neither is installed yet. |
| Network | huggingface.co answers (HTTP 200), as do PyPI, GitHub and the Ollama registry | Base model weights can be downloaded. |
| SQL Server | 2025 Express; native `VECTOR` works; full-text search **not installed** | Vector search in SQL; the lexical half of hybrid search is done in C# (BM25), not with full-text indexes. |
| Disk | F: has about 730 GB free | Models, adapters and GGUF files fit; keep them off C: and out of git. |
| Local AI | Own Ollama on 11535; NetSentry's Ollama (11434) must not be touched | Embeddings and the fine-tuned model are served by the project's own runtime. |

**Realistic fine-tuning target:** LoRA on **Qwen2.5-0.5B-Instruct** (Apache-2.0), trained fully on this PC, with
**Qwen2.5-1.5B-Instruct** as a second run only if a timed pilot shows it finishes in reasonable time. A 3B model on this
CPU would take days. The existing Colab notebook can stay as an optional GPU comparison, labelled as not local.
Training time will be measured in a short pilot before any full run; no time is promised here.

## 6. Security and data-isolation concerns

- **Already right:** tools are built per request from the signed-in client's own data on the server, so a prompt cannot
  reach another client; `/AI/*` is `[Authorize]` and rate-limited; admin summaries need the Admin role; there is no SQL or
  shell tool.
- **To add with RAG:** uploaded documents are untrusted. Validate type and size, store files outside `wwwroot`, never
  follow instructions found inside them, and keep only admins able to upload or delete.
- **To add with hooks:** prompt-injection and sensitive-data checks on input; redaction in logs (questions are stored
  verbatim today); a trace that shows stages and outcomes without leaking another client's data.
- **Fine-tuning data:** synthetic households only (as the generator already does). No real PAN, Aadhaar or bank data.
  Licences: Qwen2.5-0.5B and 1.5B Instruct are Apache-2.0; Qwen2.5-3B is under the Qwen Research Licence; check before
  redistributing a 3B derivative.
- **Artifacts:** model weights, adapters and GGUF files go beside the repo (in `..\AIWealthSimulator-env`), never in git.

## 7. Files proposed for modification or creation

New (C#, in the app):
- `Services/Rag/` — `DocumentIngestion.cs` (validate, extract, chunk, hash, version), `Chunker.cs`, `Embedder.cs`
  (calls the project's Ollama `/api/embed`), `Retriever.cs` (vector + BM25, thresholds, deduplication, trace),
  `CitationValidator.cs`.
- `Services/Pipeline/` — `IAiHook.cs` (contract: input, output, order, failure mode), `AiPipeline.cs` (runs the hooks
  in order and records the trace), and one class per hook: input validation, injection check, sensitive-data check,
  tool permission, token budget, retrieval, generation, schema validation, citation validation, numeric grounding
  (wrapping `GroundingCheck`), fallback.
- `Data/KnowledgeRepository.cs`, `Data/AiTraceRepository.cs` (+ demo-store versions, as every repository has).
- `Controllers/AiLabController.cs` and `Views/AiLab/*` (admin): documents, retrieval tester, traces, datasets,
  experiments, models.
- `Controllers/LearnController.cs` and `Views/Learn/*` (client): cited answers, Bloom quizzes, Socratic mode.

New (SQL, rerunnable, no change to existing tables):
- `SQL Scripts/06_AiPlatform.sql` — `KnowledgeDocuments`, `KnowledgeDocumentVersions`, `KnowledgeChunks`
  (with a `VECTOR(n)` column), `IngestionRuns`, `AiTraces`, `AiTraceStages`, `RagEvalRuns`, `FineTuneDatasets`,
  `FineTuneRuns`, `FineTuneMetrics`, `ModelVersions`. Exact columns are decided in Stage 2.

New (Python, beside the C# app, called only offline or through scripts):
- `LocalAI/train/` — `build_dataset.py` (the six tasks, splits, leakage check), `train_lora.py` (Transformers + PEFT,
  CPU), `evaluate.py` (base vs fine-tuned on the held-out set), `export_gguf.ps1` (merge, convert with llama.cpp's
  converter, quantize, `ollama create`), `requirements.txt` with pinned versions.

Modified (small):
- `Services/AIService.cs` — route `AskAsync` through `AiPipeline`; the tools stay as they are.
- `Program.cs` — register the new services; make the product name configurable (`Branding:ProductName`).
- `Views/Shared/_Layout.cshtml`, `_Sidebar.cshtml` — the WealthNest branding and the AI Laboratory menu group.
- `Tests/` — new test classes for each hook, retrieval, citations, ingestion and dataset splits; eval harness extended.
- Docs: ARCHITECTURE, DESIGN, TESTING, REQUIREMENTS, VIVA, a new ADR for each of RAG, hooks and fine-tuning.

## 8. Minimal implementation plan

| Stage | What | Done when |
|---|---|---|
| 2. Design | Table columns, hook contracts and order, embedding model choice (measured on this PC), chunk size, a timed 20-step training pilot on Qwen2.5-0.5B | A short design doc and an ADR per requirement; the measured pilot time |
| 3. RAG | Ingestion of PDF, TXT, MD and HTML; chunks and embeddings in SQL (`VECTOR`); hybrid retrieval; cited answers with abstention; a versioned RAG test set with precision, recall and citation accuracy | Tests pass; a RAG evaluation report with real numbers |
| 4. Middleware | Hook pipeline around every AI request; trace stored per request; tests for blocked requests, unauthorised tools, bad arguments, injection, missing evidence, invalid citations, malformed output | Each blocked path has a test that fails closed |
| 5. Fine-tuning | Six-task dataset (synthetic, versioned, split, deduplicated); LoRA training on the CPU with loss logging and checkpoints; base vs fine-tuned on the held-out set | Real loss curves and a comparison table, whatever they show |
| 6. Serving | Merge, GGUF conversion, quantisation, `ollama create`, model version choice in the app, health check, fallback | The fine-tuned model answers through the same pipeline |
| 7. UI | AI Laboratory (admin) and learning assistant (client), WealthNest branding | Pages show stored results, not hard-coded numbers |
| 8. Verification | All tests, evaluations, browser checks; viva demonstration guide | Documented results only for what actually ran |

**Recommendation on scope.** Do the three mandatory requirements (stages 2–6) and the AI Laboratory and learning
assistant (stage 7) first. Treat the §5 operations modules (tickets, mandates, bank approval, order status, RM master,
family accounts) as a separate, later piece of work: they are big business features with no bearing on the
professor's three requirements, and the prompt itself says not to add features merely to make the application look
bigger.

## Decisions needed before Stage 2

1. **Fine-tuning route.** Recommended: LoRA on Qwen2.5-0.5B-Instruct trained on this PC's CPU (genuinely local,
   Apache-2.0), with 1.5B only if the pilot is fast enough. QLoRA isn't possible here without a CUDA GPU.
2. **Product name.** Rename the app to "WealthNest AI — Financial Intelligence & Research Platform" now (configurable),
   or keep "AI Wealth Simulator" and add the name later.
3. **Operations modules (§5).** Defer as recommended, or include.
4. **The other session's fine-tuning work** in `..\AIWealthSimulator-env\finetune-upload`: continue from it, or leave it alone.

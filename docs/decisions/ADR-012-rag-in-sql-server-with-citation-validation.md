# ADR-012: Retrieval-augmented answers from a knowledge base in SQL Server, with every citation checked

## Status
Accepted. Extends [ADR-002](ADR-002-ground-ai-in-simulator-tools.md) (figures come from tools) and
[ADR-006](ADR-006-private-local-model.md) (a private local model) to knowledge answers.

## Date
2026-10-13

## Context
The professor's brief requires advanced retrieval-augmented generation with verifiable citation grounding: document
ingestion, chunking, embeddings, retrieval, grounded answers whose citations can be checked against what was retrieved,
abstention when evidence is missing, and an evaluation. Before this, the "knowledge base" was 23 articles in C# found by
keyword scoring, with no citations. The app must stay ASP.NET Core MVC with ADO.NET and SQL Server, work offline, and
never call a cloud model. This PC has no usable GPU (GeForce GT 710) and SQL Server 2025 Express without full-text search.

## Decision
- **Documents** live in `KnowledgeBase/` (written for the project, so licensing is clear) and admin uploads. Ingestion
  validates type, size and content, extracts text (AngleSharp for HTML, PdfPig for PDF with page numbers), splits it into
  sentence-aware chunks of about 220 words with 40 words of overlap that never cross a heading or page, scans every
  chunk for prompt injection, embeds it, and stores it as a new version when the file's SHA-256 changes.
- **Vectors in SQL Server.** Chunks keep a native `VECTOR(768)` column, and vector search is
  `VECTOR_DISTANCE('cosine', …)` in the database. No separate vector database.
- **Embeddings** from `nomic-embed-text` on the project's own Ollama (port 11535), chosen by measurement over
  mxbai-embed-large and all-minilm (19/23 against 18 and 16 on paraphrased questions, 53 ms a query).
- **Hybrid retrieval.** Vector search and BM25 (in C#, because full-text search isn't installed), fused by reciprocal
  rank fusion, then an evidence floor on cosine similarity (0.65, chosen on a dev split), maximal marginal relevance,
  and a prompt budget. BM25 alone when the embedder is down.
- **Grounded answers in a fixed JSON shape** (Ollama structured output): answer, citations (label and an exact quote),
  abstain, missing. Sources reach the model inside a marked "reference text only" block.
- **Citations are validated against the chunks retrieved for that request**: the label must be one of them, the quote
  must be in that chunk (exactly, or 85% of its words in order), and at least 60% of the answer's sentences must be
  supported. An answer that fails is never shown; the reply says the knowledge base couldn't support an answer.
- **No evidence, no model call**: the request abstains. **No model**: the answer quotes the best passage sentences
  word for word, with their labels, so it always validates.
- **Evaluation** on a versioned set (`rag-cases.v1.json`, 44 answerable and 10 unanswerable questions, dev and test
  splits), labelled by evidence phrase rather than chunk id so it survives re-chunking.

## Alternatives considered
- **A separate vector database (Qdrant, Chroma) or Python service.** Rejected: SQL Server 2025 already does cosine
  search on a native vector type, so the app keeps one database, ADO.NET and its existing set-up.
- **A cross-encoder reranker.** Not used: Ollama can't serve one, and on this CPU its cost isn't justified for a few
  hundred chunks. MMR is the reranking step; this is stated as a limitation.
- **Checking only that an answer contains citation-looking text.** Rejected by the brief and by design: a citation
  counts only if it points at a retrieved chunk that contains its quote.
- **SQL Server full-text search for the lexical half.** Not installed on Express here; BM25 in C# gives the same role
  and is unit-tested.

## Consequences
- Answers to "what is…" questions carry checkable sources (document, version, section, page, chunk) and abstain
  rather than guess. Measured on the test split: hit@4 100% for hybrid against 91% for either method alone.
- Existing databases get the new tables at start-up (script 06 only creates what's missing).
- The knowledge base is small (11 documents), so retrieval is fast but coverage is limited to what was written.

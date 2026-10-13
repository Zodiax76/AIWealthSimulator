# Knowledge base

The documents the AI's retrieval (RAG) searches and cites. Every file here was written for this project, so it can be
stored, chunked, embedded and quoted without licensing questions. Nothing is copied from a third-party website.

- `guides/*.md` — investing concepts and how the simulator models them (Markdown).
- `reference/glossary.html` — short definitions (HTML).
- `reference/faq.txt` — common questions (plain text).
- `reference/simulator-handbook.pdf` — how onboarding, verification and investing work in the app (PDF, made from
  `reference/simulator-handbook.html` by `tools/make_handbook_pdf.py`).

Each file starts with its metadata: a front-matter block (Markdown), `<title>` and `<meta>` tags (HTML), the first lines
(text), or the document properties (PDF). The fields are `title`, `category`, `version` and, where useful, `source`.

Tax and regulatory notes describe the rules as this simulator models them. They are illustrative, not advice, and real
rules change. All NAVs and prices in the simulator are synthetic.

Changing a file and re-running ingestion (AI Laboratory → Knowledge → Re-index, or at start-up) creates a new version of
that document; unchanged files are skipped by their SHA-256.

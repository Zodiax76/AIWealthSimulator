# Writing the tutor dataset's content

The learning assistant's tutor model is fine-tuned on six tasks (docs/ai-platform/02-STAGE2-DESIGN.md §4). This folder
holds the hand-written part, written against the real chunks of `KnowledgeBase/` (`kb-chunks.jsonl`, exported by
`dotnet run --project Tests/AIWealthSimulator.Eval -- --tutor-chunks LocalAI/train/content/kb-chunks.jsonl`).
The C# builder (`--tutor-dataset`) turns it into conversations with the app's own prompts and validators.

Check every file with `python LocalAI/train/content/validate_content.py` before using it. It must print no errors.

## Rules for everything

- **Only what the passage says.** Every fact in an answer, option, explanation or tutor turn must be stated in the
  evidence passage(s). No outside knowledge, no current market data, no advice to buy or sell, and no guarantees.
- **Evidence** is a list of short phrases (5–15 words) copied *exactly* from the passage, each identifying one chunk of
  `doc`. The validator finds the chunk that contains each phrase; it must be found in exactly one chunk of that doc.
- **Plain English** for an Indian retail investor learning about mutual funds. Use ₹ and Indian terms as the passages
  do. Use the simulator's wording ("the simulator", not "our platform").
- **No questions copied from `Tests/AIWealthSimulator.Eval/rag-cases.v1.json`** or close paraphrases of them: those are the
  RAG evaluation set. The validator rejects near-duplicates.
- Ids are unique: `<doc-slug>-<task>-<n>`, e.g. `mfb-qa-3`.

## The tasks (one JSON object per line, `"task"` says which)

### qa: grounded question answering (the GroundedAnswers format)
```json
{"task": "qa", "id": "mfb-qa-1", "doc": "guides/mutual-fund-basics.md",
 "evidence": ["NAV is the value of one unit of a scheme"],
 "question": "What does a fund's NAV tell me?",
 "answer": "NAV is the value of one unit of the scheme, worked out from its holdings minus liabilities [E1]. A high NAV doesn't make a fund expensive; what matters is how it changes [E1].",
 "quotes": ["NAV is the value of one unit of a scheme"]}
```
- `answer`: 1–4 sentences, under 120 words, each sentence ending with `[E1]`, `[E2]` … for the evidence it uses.
  The builder turns these into the `[S#]` labels of that example's source list.
- `quotes`: one per evidence item, an exact phrase (3–25 words) from that evidence's chunk that supports the answer.
- Questions are what a learner would really ask, varied in wording and form ("why…", "is it true that…",
  "what happens when…", "how is … different from …"). About one in five uses two evidence chunks of the same doc.

### quiz: one Bloom-level multiple-choice question
```json
{"task": "quiz", "id": "mfb-quiz-1", "doc": "...", "evidence": ["..."], "level": "understand",
 "question": "...", "options": ["...", "...", "...", "..."], "answer_index": 2,
 "explanation": "One or two sentences on why the keyed option is right, from the passage."}
```
- `level` is one of remember, understand, apply, analyze, evaluate, create. Across a document, use all six.
  - remember: recall a stated fact. understand: explain or restate. apply: use a rule or formula from the passage on a
    new small case (numbers must follow exactly from the passage's rule). analyze: compare, distinguish or find a cause.
    evaluate: judge which choice is best for a stated situation, justified by the passage. create: pick the best plan or
    design combining ideas from the passage.
- Exactly one option is correct; the others are plausible but clearly wrong by the passage. Vary the correct position.
- No "all of the above" or "none of the above".

### socratic: one tutoring turn that guides instead of telling
```json
{"task": "socratic", "id": "mfb-soc-1", "doc": "...", "evidence": ["..."], "concept": "NAV",
 "state": "wrong", "learner": "A fund with NAV 1000 is costlier than one at 10, so it will give lower returns, right?",
 "tutor": "That's a common thought. If two funds hold exactly the same shares and those shares rise 10%, what happens to each fund's NAV in percentage terms?",
 "reveal": ["same percentage"]}
```
- `state`: right, partial, wrong (the learner attempted an answer) or question (the learner just asked).
- `tutor`: at most one short sentence of acknowledgement (honest: don't call a wrong answer right), then ONE guiding
  question that moves the learner one step toward the idea in the passage. It ends with "?". It must not state the
  answer: `reveal` lists the key words that would give it away, and none of them may appear in `tutor`.
- For `right`, confirm briefly and ask a question that deepens or extends the idea.

### structured: a concept explained in the fixed schema
```json
{"task": "structured", "id": "mfb-str-1", "doc": "...", "evidence": ["..."], "concept": "Expense ratio",
 "definition": "One sentence.", "example": "One concrete example consistent with the passage.",
 "caution": "One sentence on a limit, risk or common misunderstanding the passage mentions."}
```

### abstain: a question the knowledge base can't answer (only in `abstain.jsonl`)
```json
{"task": "abstain", "id": "abs-1", "question": "What is today's repo rate?", "near_doc": "guides/measuring-risk.md",
 "missing": "The current RBI repo rate; the knowledge base has no live rates or market data."}
```
- On-topic but unanswerable: live prices or rates, real fund names and their returns, real tax filing steps, other
  countries, predictions, guarantees, topics the corpus never covers. `near_doc` is the document whose passages a
  search would most likely return, so the example teaches abstaining even when the sources look related.
- `missing` says in one sentence what information would be needed.

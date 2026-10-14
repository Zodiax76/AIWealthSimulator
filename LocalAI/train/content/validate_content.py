r"""Check the hand-written tutor content against the real KnowledgeBase chunks and AUTHORING.md's rules.

    python LocalAI/train/content/validate_content.py              every file in content/kb/ and abstain.jsonl
    python LocalAI/train/content/validate_content.py kb/mfb.jsonl  one file

Prints one line per problem and a summary; exits 1 when there is any problem. The C# builder repeats the checks that
matter for serving (GroundedAnswers.Validate on every qa answer); these catch authoring mistakes early, with a reason.
"""
from __future__ import annotations

import json
import pathlib
import re
import sys

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[2]
LEVELS = {"remember", "understand", "apply", "analyze", "evaluate", "create"}
STATES = {"right", "partial", "wrong", "question"}
_WORD = re.compile(r"[\w₹%']+")
SENTENCE_END = re.compile(r'(?<=[.!?])\s+(?=[A-Z0-9"“₹(])')     # Chunker.SentenceEnd


def norm(s: str) -> str:
    """As GroundedAnswers.Normalise: lower case, punctuation to spaces, single spaces."""
    s = s.lower().replace("’", "'")
    s = re.sub(r"[^\w₹%' ]", " ", s)
    return re.sub(r"\s+", " ", s).strip()


def words(s: str) -> set[str]:
    return set(_WORD.findall(s.lower()))


def load_chunks():
    rows = [json.loads(l) for l in (HERE / "kb-chunks.jsonl").read_text(encoding="utf-8").splitlines() if l.strip()]
    return rows


def rag_questions():
    path = ROOT / "Tests" / "AIWealthSimulator.Eval" / "rag-cases.v1.json"
    cases = json.loads(path.read_text(encoding="utf-8"))["cases"]
    return [norm(c["question"]) for c in cases]


def near_duplicate(q: str, others: list[str]) -> str | None:
    a = set(norm(q).split())
    for o in others:
        b = set(o.split())
        if a and b and len(a & b) / len(a | b) >= 0.6:
            return o
    return None


def find_chunk(doc: str, phrase: str, chunks) -> tuple[dict | None, str]:
    hits = [c for c in chunks if c["docKey"] == doc and norm(phrase) in norm(c["text"])]
    if len(norm(phrase).split()) < 4:
        return None, f"evidence phrase is shorter than 4 words: {phrase!r}"
    if not hits:
        return None, f"evidence phrase not found in {doc}: {phrase!r}"
    if len(hits) > 1:
        return None, f"evidence phrase is in {len(hits)} chunks of {doc}; make it more specific: {phrase!r}"
    return hits[0], ""


def check(item: dict, chunks, rag_qs, seen_ids: set) -> list[str]:
    p: list[str] = []
    iid = item.get("id", "?")
    if iid in seen_ids:
        p.append("duplicate id")
    seen_ids.add(iid)
    task = item.get("task")
    if task == "abstain":
        for k in ("question", "missing", "near_doc"):
            if not str(item.get(k, "")).strip():
                p.append(f"abstain needs {k}")
        if item.get("near_doc") and item["near_doc"] not in {c["docKey"] for c in chunks}:
            p.append(f"unknown near_doc {item['near_doc']}")
        if (d := near_duplicate(item.get("question", ""), rag_qs)):
            p.append(f"too close to a RAG evaluation question: {d!r}")
        return p

    doc = item.get("doc", "")
    evidence = item.get("evidence") or []
    if not evidence:
        p.append("no evidence")
    found = []
    for e in evidence:
        c, why = find_chunk(doc, e, chunks)
        if why:
            p.append(why)
        found.append(c)
    evidence_text = " ".join(c["text"] for c in found if c)

    if task == "qa":
        q, a, quotes = item.get("question", ""), item.get("answer", ""), item.get("quotes") or []
        if (d := near_duplicate(q, rag_qs)):
            p.append(f"too close to a RAG evaluation question: {d!r}")
        if len(a.split()) > 120:
            p.append("answer over 120 words")
        markers = re.findall(r"\[E(\d+)\]", a)
        if not markers:
            p.append("answer has no [E#] markers")
        if any(int(m) < 1 or int(m) > len(evidence) for m in markers):
            p.append("answer cites an [E#] with no evidence item")
        sentences = [s for s in re.split(r"(?<=[.!?])\s+|(?<=\])\s+(?=[A-Z])", a.strip()) if len(s.split()) >= 3]
        if any(not re.search(r"\[E\d+\]", s) for s in sentences):
            p.append("a sentence of the answer has no [E#] marker")
        if len(quotes) != len(evidence):
            p.append("need one quote per evidence item")
        for i, (qt, c) in enumerate(zip(quotes, found), 1):
            n = len(norm(qt).split())
            if n < 3 or n > 25:
                p.append(f"quote {i} must be 3-25 words")
            if c and norm(qt) not in norm(c["text"]):
                p.append(f"quote {i} is not in evidence chunk {i}: {qt!r}")
    elif task == "quiz":
        if item.get("level") not in LEVELS:
            p.append(f"level must be one of {sorted(LEVELS)}")
        opts = item.get("options") or []
        if len(opts) != 4 or len({norm(o) for o in opts}) != 4:
            p.append("need 4 distinct options")
        if any(re.search(r"\b(all|none) of the above\b", o, re.I) for o in opts):
            p.append("no 'all/none of the above'")
        if item.get("answer_index") not in (0, 1, 2, 3):
            p.append("answer_index must be 0-3")
        for k in ("question", "explanation"):
            if not str(item.get(k, "")).strip():
                p.append(f"quiz needs {k}")
    elif task == "socratic":
        if item.get("state") not in STATES:
            p.append(f"state must be one of {sorted(STATES)}")
        tutor = item.get("tutor", "").strip()
        if not tutor.endswith("?"):
            p.append("tutor turn must end with a question mark")
        # Tutoring.CheckSocratic, which the app applies to every reply: one question, ending the turn; at most two
        # sentences (an acknowledgement and the question, split as Chunker.Sentences does); at most 60 words.
        if tutor.count("?") != 1:
            p.append(f"tutor turn has {tutor.count('?')} question marks; exactly one")
        if len(SENTENCE_END.split(tutor)) > 2:
            p.append("tutor turn has more than an acknowledgement and a question (two sentences at most)")
        if len(tutor.split()) > 60:
            p.append(f"tutor turn is {len(tutor.split())} words; at most 60")
        for r in item.get("reveal") or []:
            if norm(r) and norm(r) in norm(tutor):
                p.append(f"tutor turn gives the answer away: {r!r}")
        if not item.get("reveal"):
            p.append("socratic needs reveal words")
        for k in ("concept", "learner"):
            if not str(item.get(k, "")).strip():
                p.append(f"socratic needs {k}")
    elif task == "structured":
        for k in ("concept", "definition", "example", "caution"):
            if not str(item.get(k, "")).strip():
                p.append(f"structured needs {k}")
    else:
        p.append(f"unknown task {task!r}")
    # Numbers stated must appear in the evidence (a cheap check for invented figures).
    if task in ("qa", "structured", "quiz") and evidence_text:
        text = " ".join(str(item.get(k, "")) for k in ("answer", "definition", "caution", "explanation"))
        text = re.sub(r"\[E\d+\]", " ", text)          # citation markers aren't figures
        for num in re.findall(r"\d+(?:\.\d+)?%?", text):
            if num not in evidence_text and num.rstrip("%") not in evidence_text and task != "quiz":
                p.append(f"number {num} isn't in the evidence")
    return p


def main(argv) -> int:
    chunks = load_chunks()
    rag_qs = rag_questions()
    files = [HERE / a for a in argv] if argv else sorted((HERE / "kb").glob("*.jsonl")) + [HERE / "abstain.jsonl"]
    seen: set = set()
    problems = total = 0
    counts: dict = {}
    for f in files:
        if not f.exists():
            continue
        for n, line in enumerate(f.read_text(encoding="utf-8").splitlines(), 1):
            if not line.strip():
                continue
            total += 1
            try:
                item = json.loads(line)
            except json.JSONDecodeError as e:
                print(f"{f.name}:{n}: not JSON ({e})")
                problems += 1
                continue
            counts[item.get("task")] = counts.get(item.get("task"), 0) + 1
            for msg in check(item, chunks, rag_qs, seen):
                print(f"{f.name}:{n} {item.get('id', '?')}: {msg}")
                problems += 1
    print(f"\n{total} items {counts}; {problems} problem(s)")
    return 1 if problems else 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))

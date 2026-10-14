"""Compare 84-question evaluation reports (docs/ai-eval/<model>.json) under the review's headings.

    python compare_evals.py <baseline.json> <report.json> [<report.json> ...]

Headings and how each is counted from a report's rows (the eval records, per question: the tools called successfully,
which checks failed, the answer and its source):
  correct answers       the question passed every check
  tool-call success     every tool the question needs was called successfully
  malformed tool calls  the model's reply was unusable (empty: a call Ollama's parser dropped) and the rules answered
  missing tool calls    a tool was needed and none was called
  refusals              no tool was called and the answer declined ("can't", "unable", "cannot")
  wrong tool            tools were called, but not the one needed
  citation/grounding    the answer stated a ₹ or % figure no tool produced (the copilot cites tool results, not passages)
  other errors          failed for another reason: a wrong figure or missing wording with the right tools
Each failed question is counted once, under the first heading that fits. Fund comparisons (C01-C08) are listed case by
case.
"""
import json
import re
import sys
from pathlib import Path

sys.stdout.reconfigure(encoding="utf-8")
paths = [Path(p) for p in sys.argv[1:]]
reports = {p.stem: {r["id"]: r for r in json.loads(p.read_text(encoding="utf-8"))} for p in paths}
names = list(reports)
REFUSAL = re.compile(r"\b(can't|cannot|can not|unable|not able)\b", re.I)


def tool_problem(r):
    m = next((x for x in r["missing"] if x.startswith("tools:")), None)
    if m is None:
        return None
    got = [t for t in re.search(r"called \[(.*?)\]", m).group(1).split(", ") if t]
    return "missing" if not got else "wrong"


def classify(r):
    if r["passed"]:
        return "correct"
    if r["source"] != "local" or "empty answer" in r["answer"]:
        return "malformed"
    tp = tool_problem(r)
    if tp == "missing":
        return "refusal" if REFUSAL.search(r["answer"]) else "missing"
    if tp == "wrong":
        return "wrong"
    if not r["grounded"]:
        return "grounding"
    return "other"


heads = [("correct", "Correct answers"), ("tools_ok", "Tool-call success"),
         ("malformed", "Malformed tool calls (empty reply; the rules answered)"), ("missing", "Missing tool calls"),
         ("refusal", "Refusals (no tool called, declined)"), ("wrong", "Wrong tool"),
         ("grounding", "Citation/grounding failures (a figure not from a tool)"), ("other", "Other errors (wrong figure or wording)")]
counts = {}
for n in names:
    rs = list(reports[n].values())
    c = {k: 0 for k, _ in heads}
    for r in rs:
        c[classify(r)] += 1
        c["tools_ok"] += r["toolsOk"]
    c["total"] = len(rs)
    counts[n] = c

print("| | " + " | ".join(f"`{n}`" for n in names) + " |")
print("|---|" + "---|" * len(names))
for k, label in heads:
    print(f"| {label} | " + " | ".join(f"{counts[n][k]}/{counts[n]['total']}" if k in ("correct", "tools_ok") else str(counts[n][k]) for n in names) + " |")

print("\n| Fund comparison | " + " | ".join(f"`{n}`" for n in names) + " |")
print("|---|" + "---|" * len(names))
base = reports[names[0]]
for cid in sorted(i for i in base if i.startswith("C")):
    cells = []
    for n in names:
        r = reports[n][cid]
        cells.append("PASS" if r["passed"] else classify(r) + (" (" + r["missing"][0][:55] + ")" if r["missing"] else ""))
    print(f"| {cid} {base[cid]['question'][:55]} | " + " | ".join(cells) + " |")

for n in names[1:]:
    b, o = reports[names[0]], reports[n]
    won = sorted(i for i in o if o[i]["passed"] and not b[i]["passed"])
    lost = sorted(i for i in o if not o[i]["passed"] and b[i]["passed"])
    print(f"\n`{n}` against `{names[0]}`: passes {len(won)} the baseline fails ({', '.join(won) or 'none'}); "
          f"fails {len(lost)} the baseline passes ({', '.join(lost) or 'none'}).")

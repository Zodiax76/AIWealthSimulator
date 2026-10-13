r"""Check a built tutor dataset before training: lengths in the base model's own tokens, and every target's format.

    ..\AIWealthSimulator-env\train-venv\Scripts\python.exe LocalAI\train\check_dataset.py <dataset dir> <base model dir> [--max-len 1024]

Prints per split and task: examples, longest and 99th-percentile length, and how many would be cut at --max-len
(train_lora.py truncates from the end, which would cut the answer). Exits 1 on any format error or any example over
--max-len, so a dataset that would train on broken targets never reaches the trainer.
"""
import argparse
import json
import re
import sys
from collections import defaultdict
from pathlib import Path

from transformers import AutoTokenizer

p = argparse.ArgumentParser()
p.add_argument("data")
p.add_argument("base")
p.add_argument("--max-len", type=int, default=1024)
a = p.parse_args()
tok = AutoTokenizer.from_pretrained(a.base)


def format_problem(row) -> str | None:
    target = row["messages"][-1]["content"]
    fmt = row.get("format")
    if fmt == "cited":
        r = json.loads(target)
        if list(r) != ["answer", "citations", "abstain", "missing"]:
            return f"cited keys {list(r)}"
        if r["abstain"]:
            return None if (r["answer"] == "" and not r["citations"] and r["missing"]) else "abstain reply not empty"
        if not r["citations"] or not re.search(r"\[S\d+\]", r["answer"]):
            return "cited answer without citations"
    elif fmt == "quiz":
        r = json.loads(target)
        if len(r.get("options", [])) != 4 or r.get("answer_index") not in (0, 1, 2, 3):
            return "quiz options/answer_index"
    elif fmt == "structured":
        r = json.loads(target)
        if set(r) != {"concept", "definition", "example", "caution"}:
            return f"structured keys {list(r)}"
    elif row["task"] == "socratic" and not target.rstrip().endswith("?"):
        return "socratic turn doesn't end with a question"
    return None


bad = 0
for split in ("train", "valid", "test"):
    path = Path(a.data) / f"{split}.jsonl"
    rows = [json.loads(l) for l in path.read_text(encoding="utf-8").splitlines() if l.strip()]
    by_task = defaultdict(list)
    for r in rows:
        # As train_lora.py does it: render the text, then tokenise it (apply_chat_template(tokenize=True) returns a dict
        # in recent Transformers, whose len() is its number of keys).
        n = len(tok(tok.apply_chat_template(r["messages"], tokenize=False), add_special_tokens=False)["input_ids"])
        by_task[r["task"]].append(n)
        if (prob := format_problem(r)):
            print(f"  {split} {r['id']}: {prob}")
            bad += 1
        if n > a.max_len:
            print(f"  {split} {r['id']}: {n} tokens > {a.max_len}")
            bad += 1
    total = sum(sum(v) for v in by_task.values())
    print(f"{split}: {len(rows)} examples, {total:,} tokens")
    for task, ns in sorted(by_task.items()):
        ns = sorted(ns)
        print(f"   {task:11s} {len(ns):5d}  longest {ns[-1]:5d}  p99 {ns[int(0.99 * (len(ns) - 1))]:5d}  mean {sum(ns) // len(ns):5d}")
print(f"\n{bad} problem(s)")
sys.exit(1 if bad else 0)

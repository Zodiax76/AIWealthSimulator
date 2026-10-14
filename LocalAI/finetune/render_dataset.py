r"""Render the tool-calling dataset exactly as Ollama serves it, and check that against a live Ollama.

    python LocalAI/finetune/render_dataset.py --in <dir with train.jsonl, valid.jsonl> --out <dir>
    python LocalAI/finetune/render_dataset.py --check-live <dir> --model qwen2.5:3b [--samples 5]

Rendering: every conversation goes through ollama-render (LocalAI/finetune/ollama-render, Ollama's own template
package at the version LocalAI\runtime runs) with qwen2.5-tools.template. Each row keeps its messages and tools
and gains:
- text: the whole conversation as the model reads it, ending with <|im_end|>, for training;
- turns: the character offset where each assistant reply begins. text[:turns[i]] is the prompt Ollama renders when
  the conversation up to that reply is sent to /api/chat.

The live check is the guard from docs/finetune/FINDING-TOOL-TEMPLATE-MISMATCH.md. For a few conversations, one per
first move, it sends the messages up to the first reply to /api/chat, then the rendered prompt to /api/generate with
raw=true. Both must report the same prompt length in tokens, and greedy decoding must make the same first move:
the same tool with the same arguments, or the same answer. A control sends the rendered prompt with one extra space
in the tool list, and its length must differ, which shows the comparison notices a one-character change. (Ollama
reports the whole prompt's length on each request, cached or not, so the length is what is compared.)

The binary is built once (Go, caches on F:):
    set GOPATH=%AIWEALTH_ENV%\go & set GOMODCACHE=%AIWEALTH_ENV%\go\pkg\mod & set GOCACHE=%AIWEALTH_ENV%\go\cache
    cd LocalAI\finetune\ollama-render & go build -o %AIWEALTH_ENV%\go\ollama-render.exe .
"""
from __future__ import annotations

import argparse
import json
import os
import pathlib
import re
import subprocess
import sys
import urllib.request

HERE = pathlib.Path(__file__).resolve().parent
TEMPLATE = HERE / "qwen2.5-tools.template"
# The tools folder sits beside the repository (as in LocalAI/train/export_model.py); AIWEALTH_ENV points elsewhere.
ENV = pathlib.Path(os.environ.get("AIWEALTH_ENV") or HERE.parents[1].parent / "AIWealthSimulator-env")
OPEN = "<|im_start|>assistant\n"


def read_jsonl(path: pathlib.Path) -> list[dict]:
    return [json.loads(l) for l in path.read_text(encoding="utf-8").splitlines() if l.strip()]


def render_file(exe: pathlib.Path, src: pathlib.Path, dst: pathlib.Path, template: pathlib.Path = TEMPLATE) -> int:
    rows = read_jsonl(src)
    for r in rows:
        for m in r["messages"]:
            # The app's prompts are LF (.gitattributes: *.cs eol=lf); a CRLF checkout would leak \r into the data.
            assert "\r" not in m.get("content", ""), f"{src.name}: a message contains \\r; regenerate from an LF checkout"
    payload = "".join(json.dumps({"messages": r["messages"], "tools": r.get("tools")}, ensure_ascii=False) + "\n"
                      for r in rows)
    done = subprocess.run([str(exe), str(template)], input=payload.encode("utf-8"), capture_output=True)
    if done.returncode:
        sys.exit(f"ollama-render failed on {src.name}: {done.stderr.decode('utf-8', 'replace')}")
    out = [json.loads(l) for l in done.stdout.decode("utf-8").splitlines() if l.strip()]
    assert len(out) == len(rows), (len(out), len(rows))
    with open(dst, "w", encoding="utf-8", newline="\n") as f:
        for r, o in zip(rows, out):
            turns = [len(p) for p in o["prompts"]]
            assert all(o["text"][:t].endswith(OPEN) for t in turns), "a reply doesn't start after the assistant marker"
            f.write(json.dumps({**r, "text": o["text"], "turns": turns}, ensure_ascii=False) + "\n")
    return len(rows)


def post(url: str, body: dict) -> dict:
    req = urllib.request.Request(url, json.dumps(body).encode("utf-8"), {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=900) as r:
        return json.loads(r.read())


def check_live(data: pathlib.Path, url: str, model: str, samples: int) -> int:
    rows = read_jsonl(data / "valid.jsonl")
    # Spread the sample over different first moves (tools), so the check covers several tool definitions and calls.
    picked, seen = [], set()
    for r in rows:
        first = next(m for m in r["messages"] if m["role"] == "assistant")
        key = (first.get("tool_calls") or [{"function": {"name": "(none)"}}])[0]["function"]["name"]
        if key not in seen:
            seen.add(key)
            picked.append(r)
        if len(picked) == samples:
            break
    opts = {"temperature": 0, "seed": 1, "num_predict": 48, "num_ctx": 8192}
    bad = 0
    for n, r in enumerate(picked, 1):
        k = next(i for i, m in enumerate(r["messages"]) if m["role"] == "assistant")
        chat = post(f"{url}/api/chat", {"model": model, "messages": r["messages"][:k], "tools": r.get("tools"),
                                        "stream": False, "options": opts})
        raw = post(f"{url}/api/generate", {"model": model, "prompt": r["text"][:r["turns"][0]], "raw": True,
                                           "stream": False, "options": opts})
        reply = chat["message"].get("content", "")
        calls = [(c["function"]["name"], c["function"].get("arguments") or {})
                 for c in chat["message"].get("tool_calls") or []]
        if calls:
            raw_calls = []
            for body in re.findall(r"<tool_call>\s*(\{.*?\})\s*</tool_call>", raw["response"], re.S):
                try:
                    c = json.loads(body)
                    raw_calls.append((c.get("name"), c.get("arguments") or {}))
                except json.JSONDecodeError:
                    raw_calls.append(("(broken JSON)", {}))
            # num_predict cuts the raw reply short, so compare the calls it finished writing.
            same = bool(raw_calls) and raw_calls == calls[:len(raw_calls)]
        else:
            same = raw["response"].strip().startswith(reply.strip()[:40])
        ours, theirs = raw.get("prompt_eval_count"), chat.get("prompt_eval_count")
        changed = r["text"][:r["turns"][0]].replace('"function": {', '"function":  {', 1)
        control = post(f"{url}/api/generate", {"model": model, "prompt": changed, "raw": True, "stream": False,
                                               "options": {**opts, "num_predict": 1}}).get("prompt_eval_count")
        ok = ours == theirs and same and control != theirs
        bad += not ok
        print(f"{n}. prompt tokens: chat {theirs}, rendered {ours}, control {control} "
              f"({'same' if ours == theirs else 'DIFFERENT'}); chat "
              f"{'called ' + ', '.join(f'{c[0]} {json.dumps(c[1])}' for c in calls) if calls else 'answered'}; "
              f"rendered {'makes the same move' if same else 'DIFFERS: ' + repr(raw['response'][:120])}")
    print(f"\n{len(picked) - bad}/{len(picked)} conversations: Ollama's prompt equals the rendered text")
    return 1 if bad else 0


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--in", dest="src", type=pathlib.Path)
    ap.add_argument("--out", type=pathlib.Path)
    ap.add_argument("--render-exe", type=pathlib.Path, default=ENV / "go" / "ollama-render.exe")
    ap.add_argument("--template", type=pathlib.Path, default=TEMPLATE,
                    help="the Ollama template the model will be served with (advisor v4: qwen2.5-tools-quoted.template)")
    ap.add_argument("--check-live", type=pathlib.Path)
    ap.add_argument("--url", default="http://127.0.0.1:11535")
    ap.add_argument("--model", default="qwen2.5:3b")
    ap.add_argument("--samples", type=int, default=5)
    a = ap.parse_args()
    if a.check_live:
        return check_live(a.check_live, a.url, a.model, a.samples)
    if not (a.src and a.out):
        ap.error("--in and --out, or --check-live")
    a.out.mkdir(parents=True, exist_ok=True)
    for name in ("train.jsonl", "valid.jsonl"):
        print(f"{name}: {render_file(a.render_exe, a.src / name, a.out / name, a.template)} conversations rendered")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

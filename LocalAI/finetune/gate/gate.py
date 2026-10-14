r"""The advisor's acceptance gate for fund comparisons (docs/finetune/TRACE-EMPTY-COMPARISONS.md).

    python LocalAI/finetune/gate/gate.py --model aiwealth-advisor:3b-ft4 --template LocalAI/finetune/qwen2.5-tools-quoted.template

For every held-out question in comparisons.json, the app's own request is used: one captured from the app pipeline
(docs/finetune/evidence/trace-empty-comparisons-requests.jsonl, the same system prompt and 12 tools for every
comparison), with only the question replaced. The request is rendered with the template the model is served with
(Ollama's own template code, ollama-render) and sent raw to Ollama at the app's options (temperature 0.2,
num_ctx 8192) for seeds 1-5. Each raw output goes through Ollama 0.34.3's own tool-call parser (ollama-parse).

A sample is readable when the parser returns a call named compare_funds whose arguments are an object with "funds"
as 2-3 strings. The gate passes at >= 95% of samples. Exit code 0 means it passed. Writes gate-<model>.json.
"""
from __future__ import annotations

import argparse
import json
import os
import pathlib
import subprocess
import urllib.request

HERE = pathlib.Path(__file__).resolve().parent
REPO = HERE.parents[2]
ENV = pathlib.Path(os.environ.get("AIWEALTH_ENV") or REPO.parent / "AIWealthSimulator-env")


def post(url: str, body: dict) -> dict:
    req = urllib.request.Request(url + "/api/generate", json.dumps(body).encode(), {"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=1800) as r:
        return json.loads(r.read())


def run(exe: str, template: pathlib.Path, payload: dict) -> dict:
    out = subprocess.run([str(ENV / "go" / exe), str(template)], input=json.dumps(payload).encode(),
                         capture_output=True, check=True).stdout
    return json.loads(out)


def readable(parsed: dict) -> bool:
    for c in parsed.get("tool_calls") or []:
        funds = (c.get("arguments") or {}).get("funds") if isinstance(c.get("arguments"), dict) else None
        if c.get("name") == "compare_funds" and isinstance(funds, list) and 2 <= len(funds) <= 3 \
                and all(isinstance(f, str) and f.strip() for f in funds):
            return True
    return False


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--model", required=True)
    ap.add_argument("--template", type=pathlib.Path, default=REPO / "LocalAI" / "finetune" / "qwen2.5-tools.template")
    ap.add_argument("--url", default="http://127.0.0.1:11535")
    ap.add_argument("--seeds", type=int, default=5)
    ap.add_argument("--threshold", type=float, default=0.95)
    a = ap.parse_args()

    base = json.loads((REPO / "docs" / "finetune" / "evidence" / "trace-empty-comparisons-requests.jsonl")
                      .read_text(encoding="utf-8").splitlines()[0])["request"]
    system = next(m for m in base["messages"] if m["role"] == "system")
    tools, opts = base["tools"], dict(base.get("options") or {})
    questions = json.loads((HERE / "comparisons.json").read_text(encoding="utf-8"))["questions"]

    results, ok = [], 0
    for q in questions:
        msgs = [system, {"role": "user", "content": q["question"]}]
        prompt = run("ollama-render.exe", a.template, {"messages": msgs + [{"role": "assistant", "content": "x"}],
                                                       "tools": tools})["prompts"][-1]
        for seed in range(1, a.seeds + 1):
            raw = post(a.url, {"model": a.model, "prompt": prompt, "raw": True, "stream": False,
                               "options": {**opts, "seed": seed, "num_predict": 160}})["response"]
            parsed = run("ollama-parse.exe", a.template, {"tools": tools, "raw": raw})
            good = readable(parsed)
            ok += good
            results.append({"id": q["id"], "seed": seed, "readable": good, "raw": raw, "tool_calls": parsed.get("tool_calls")})
        print(f"{q['id']}: {sum(r['readable'] for r in results if r['id'] == q['id'])}/{a.seeds}  {q['question']}")

    rate = ok / len(results)
    passed = rate >= a.threshold
    summary = {"model": a.model, "template": a.template.name, "samples": len(results), "readable": ok,
               "rate": round(rate, 4), "threshold": a.threshold, "passed": passed}
    (HERE / f"gate-{a.model.replace(':', '-')}.json").write_text(
        json.dumps({"summary": summary, "results": results}, indent=1, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    print(f"\n{a.model}: {ok}/{len(results)} readable ({100 * rate:.1f}%) -> {'PASS' if passed else 'FAIL'} (gate {100 * a.threshold:.0f}%)")
    return 0 if passed else 1


if __name__ == "__main__":
    raise SystemExit(main())

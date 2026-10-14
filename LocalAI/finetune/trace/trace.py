"""Stage-by-stage evidence for each captured /api/chat request (chat-log.jsonl from proxy.py):
  1. the app's request: system prompt (hash and first line), the question, the tools offered, the options;
  2. what Ollama returned to the app (content, tool_calls);
  3. the model's raw text for the same prompt: rendered by Ollama's template code, sent raw with the same options
     (3 samples: the request's own seed if it has one, else seeds 1-3);
  4. what Ollama's tool-call parser (ollama-parse, Ollama 0.34.3's tools package) makes of each raw text.
Writes trace.json and trace.md beside it."""
import hashlib, json, pathlib, subprocess, urllib.request

HERE = pathlib.Path(__file__).parent
ENV = pathlib.Path("F:/Dhruv/Dhruv/Msc IT/AIWealthSimulator-env")
TEMPLATE = "F:/Dhruv/Dhruv/Msc IT/ft-clones/aw/LocalAI/finetune/qwen2.5-tools.template"


def post(path, body):
    req = urllib.request.Request("http://127.0.0.1:11535" + path, json.dumps(body).encode(), {"Content-Type": "application/json"})
    return json.loads(urllib.request.urlopen(req, timeout=1800).read())


def run(exe, payload):
    return subprocess.run([str(ENV / "go" / exe), TEMPLATE], input=json.dumps(payload).encode(), capture_output=True, check=True).stdout


out, md = [], ["# Empty replies traced stage by stage", ""]
for n, line in enumerate((HERE / "chat-log.jsonl").read_text(encoding="utf-8").splitlines(), 1):
    entry = json.loads(line)
    req = entry["request"]
    resp = json.loads(entry["response"]) if entry["response"].lstrip().startswith("{") else {"raw": entry["response"]}
    msgs, tools, opts = req["messages"], req.get("tools") or [], dict(req.get("options") or {})
    system = next((m["content"] for m in msgs if m["role"] == "system"), "")
    question = [m for m in msgs if m["role"] == "user"][-1]["content"]
    prompt = json.loads(run("ollama-render.exe", {"messages": msgs + [{"role": "assistant", "content": "x"}], "tools": tools}))["prompts"][-1]
    samples = []
    for seed in ([opts["seed"]] if "seed" in opts else [1, 2, 3]):
        raw = post("/api/generate", {"model": req["model"], "prompt": prompt, "raw": True, "stream": False,
                                     "options": {**opts, "seed": seed, "num_predict": 200}})["response"]
        parsed = json.loads(run("ollama-parse.exe", {"tools": tools, "raw": raw}))
        samples.append({"seed": seed, "raw": raw, "parser": parsed})
    item = {"n": n, "model": req["model"], "question": question, "system_sha256": hashlib.sha256(system.encode()).hexdigest()[:16],
            "system_first_line": system.splitlines()[0] if system else "", "messages": [m["role"] for m in msgs],
            "tools": [t["function"]["name"] for t in tools], "options": opts, "stream": req.get("stream"),
            "ollama_reply": {"content": (resp.get("message") or {}).get("content"), "tool_calls": (resp.get("message") or {}).get("tool_calls")},
            "prompt_chars": len(prompt), "samples": samples}
    out.append(item)
    md += [f"## {n}. {question}", "",
           f"- **1. App request:** model `{req['model']}`, messages {item['messages']}, {len(tools)} tools, options `{json.dumps(opts)}`, "
           f"system prompt sha256 `{item['system_sha256']}` (\"{item['system_first_line'][:80]}…\")",
           f"- **2. Ollama's reply to the app:** content `{item['ollama_reply']['content']!r}`, tool_calls `{json.dumps(item['ollama_reply']['tool_calls'])}`",
           "- **3-4. The model's raw text for that exact prompt, and what Ollama's parser returns:**", ""]
    for s in samples:
        md.append(f"  - seed {s['seed']}: raw `{s['raw'].strip()!r}` → parser tool_calls `{json.dumps(s['parser']['tool_calls'])}`, content `{s['parser']['content']!r}`")
    md.append("")
(HERE / "trace.json").write_text(json.dumps(out, indent=1, ensure_ascii=False), encoding="utf-8")
(HERE / "trace.md").write_text("\n".join(md), encoding="utf-8")
print("\n".join(md))

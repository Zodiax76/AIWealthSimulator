r"""Turn a LoRA run (or the untouched base model) into an Ollama model on AIWealth Advisor's own Ollama (port 11535).

    ..\AIWealthSimulator-env\train-venv\Scripts\python.exe LocalAI\train\export_model.py
        --base ..\AIWealthSimulator-env\models\Qwen2.5-0.5B-Instruct
        [--adapter ..\AIWealthSimulator-env\ai-platform\runs\<run-id>\adapter]
        --name aiwealth-tutor:0.5b-ft  [--quantize q8_0]

Each artifact is kept apart, as docs/ai-platform/02-STAGE2-DESIGN.md §4 asks:
  1. the base model (Hugging Face folder, never modified);
  2. the LoRA adapter (from train_lora.py);
  3. the merged model: base + adapter folded together with PEFT's merge_and_unload, saved as safetensors;
  4. an f16 GGUF, written by llama.cpp's convert_hf_to_gguf.py (the checkout in ..\AIWealthSimulator-env\llama.cpp,
     its commit recorded);
  5. the Ollama model: `ollama create --quantize q8_0` from that GGUF, with the same Qwen2.5 template the stock models
     use (LocalAI/finetune/qwen2.5-tools.template), so base and fine-tuned are prompted identically.
With --gguf (a GGUF already exported elsewhere, e.g. by the Kaggle QLoRA notebook), steps 3-4 are skipped: the file
is imported as it is, with --built-by recording what wrote it.
Without --adapter, steps 2-3 are skipped: the base model goes through the same conversion, which is what makes the
base-versus-fine-tuned comparison fair (same format, same quantisation, same template).

Everything goes to ..\AIWealthSimulator-env\ai-platform\models\<name>\ with export.json (paths, sizes, SHA-256,
versions, commands). Nothing is written into the repository.
"""
import argparse
import hashlib
import json
import os
import platform
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path

REPO = Path(__file__).resolve().parents[2]
# The tools folder sits beside the repository; AIWEALTH_ENV points elsewhere (e.g. from a second clone).
ENV = Path(os.environ.get("AIWEALTH_ENV") or REPO.parent / "AIWealthSimulator-env")
if not ENV.is_dir():
    sys.exit(f"No tools folder at {ENV}; set AIWEALTH_ENV to ..\\AIWealthSimulator-env")
LLAMA = ENV / "llama.cpp"
OLLAMA = ENV.parent / "AIWealthSimulator" / "LocalAI" / "runtime" / "ollama.exe"
TEMPLATE = REPO / "LocalAI" / "finetune" / "qwen2.5-tools.template"

p = argparse.ArgumentParser()
p.add_argument("--base", required=True)
p.add_argument("--adapter")
p.add_argument("--name", required=True, help="the Ollama model name, e.g. aiwealth-tutor:0.5b-ft")
p.add_argument("--quantize", default="q8_0", help="'none' keeps the GGUF's own quantisation")
p.add_argument("--gguf", help="import this already-exported GGUF instead of converting --base/--adapter")
p.add_argument("--built-by", default="", help="with --gguf: what wrote it, e.g. 'unsloth 2026.10.4 on Kaggle'")
p.add_argument("--param", action="append", default=[], metavar="NAME=VALUE",
               help="an Ollama PARAMETER, repeatable; use the settings of the model it is compared with, so the "
                    "comparison differs only in the weights (e.g. top_p=0.9 repeat_penalty=1.05 for aiwealth-advisor:3b)")
p.add_argument("--ollama", default=str(OLLAMA))
p.add_argument("--template", type=Path, default=TEMPLATE,
               help="the Ollama template file; default the stock Qwen2.5 one (advisor v4 uses qwen2.5-tools-quoted.template)")
a = p.parse_args()

out = ENV / "ai-platform" / "models" / a.name.replace(":", "_")
out.mkdir(parents=True, exist_ok=True)
# --base is a local folder or, for a model trained elsewhere, its Hugging Face id (kept as written).
record = {"name": a.name, "created_at": datetime.now(timezone.utc).isoformat(),
          "base": str(Path(a.base).resolve()) if Path(a.base).exists() else a.base,
          "adapter": str(Path(a.adapter).resolve()) if a.adapter else None, "quantize": a.quantize,
          "python": platform.python_version()}


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


def run(cmd, **kw):
    print("  $", " ".join(str(c) for c in cmd), flush=True)
    subprocess.run([str(c) for c in cmd], check=True, **kw)


source = Path(a.base)
if a.gguf:
    pass                                   # already merged and converted where it was trained
elif a.adapter:
    import torch
    from peft import PeftModel
    from transformers import AutoModelForCausalLM, AutoTokenizer
    merged = out / "merged"
    print(f"merging {a.adapter} into {a.base}", flush=True)
    model = AutoModelForCausalLM.from_pretrained(a.base, dtype=torch.float32)
    model = PeftModel.from_pretrained(model, a.adapter).merge_and_unload()
    model.save_pretrained(merged, safe_serialization=True)
    AutoTokenizer.from_pretrained(a.base).save_pretrained(merged)
    record["versions"] = {"torch": torch.__version__, "transformers": __import__("transformers").__version__,
                          "peft": __import__("peft").__version__}
    record["merged"] = str(merged)
    source = merged

if a.gguf:
    gguf = Path(a.gguf).resolve()
    llama_commit = a.built_by or "external"
else:
    gguf = out / f"{a.name.replace(':', '_')}-f16.gguf"
    llama_commit = subprocess.run(["git", "-C", str(LLAMA), "rev-parse", "--short", "HEAD"], capture_output=True, text=True).stdout.strip()
    run([sys.executable, LLAMA / "convert_hf_to_gguf.py", source, "--outtype", "f16", "--outfile", gguf])
gguf_type = next((t for t in ("Q4_K_M", "Q5_K_M", "Q8_0", "F16", "BF16") if t.lower() in gguf.name.lower()), "unknown")
record["gguf"] = {"path": str(gguf), "bytes": gguf.stat().st_size, "sha256": sha256(gguf), "type": gguf_type,
                  "llama_cpp_commit": llama_commit}

template = a.template.read_text(encoding="utf-8").rstrip("\n")
modelfile = out / "Modelfile"
q3 = '"' * 3
modelfile.write_text(
    f"FROM {gguf.as_posix() if a.gguf else './' + gguf.name}\nTEMPLATE {q3}{template}{q3}\n"
    'PARAMETER stop "<|im_end|>"\nPARAMETER stop "<|endoftext|>"\n'
    + "".join(f"PARAMETER {kv.split('=', 1)[0]} {kv.split('=', 1)[1]}\n" for kv in a.param), encoding="utf-8", newline="\n")
record["parameters"] = a.param
env = dict(os.environ, OLLAMA_HOST="127.0.0.1:11535")      # AIWealth Advisor's own Ollama, never another project's
run([a.ollama, "create", a.name, "-f", modelfile.name] + ([] if a.quantize == "none" else ["--quantize", a.quantize]), cwd=out, env=env)
record["ollama"] = {"host": "127.0.0.1:11535", "model": a.name, "modelfile": str(modelfile)}
(out / "export.json").write_text(json.dumps(record, indent=2), encoding="utf-8")
print(f"done: {a.name} on 11535; record in {out / 'export.json'}")

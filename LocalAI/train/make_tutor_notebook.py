r"""Write LocalAI/train/aiwealth_tutor_qlora.ipynb: QLoRA fine-tuning of the learning assistant's tutor model.

    python LocalAI/train/make_tutor_notebook.py
    python LocalAI/train/make_tutor_notebook.py --dataset tutor-ds-v2 --name aiwealth-tutor-3b-ft2         --ollama aiwealth-tutor:3b-ft2 --out aiwealth_tutor_qlora_v2.ipynb

The notebook is generated, not edited by hand. It runs on Kaggle (the private tutor-ds-v1 dataset attached under
/kaggle/input) or Colab (upload the three .jsonl files and manifest.json when asked). It embeds the project's Qwen2.5
Ollama template (LocalAI/finetune/qwen2.5-tools.template), so the exported model is prompted exactly as the stock
qwen2.5:3b it is compared with.
"""
import argparse
import json
import pathlib

HERE = pathlib.Path(__file__).resolve().parent
ROOT = HERE.parents[1]
TEMPLATE = (ROOT / "LocalAI" / "finetune" / "qwen2.5-tools.template").read_text(encoding="utf-8").replace("\r\n", "\n").rstrip("\n")
ARGS = argparse.ArgumentParser()
ARGS.add_argument("--dataset", default="tutor-ds-v1", help="the dataset version the notebook reads and names")
ARGS.add_argument("--name", default="aiwealth-tutor-3b-ft", help="the output files' name")
ARGS.add_argument("--ollama", default="aiwealth-tutor:3b-ft", help="the Ollama model name the Modelfile is for")
ARGS.add_argument("--out", default="aiwealth_tutor_qlora.ipynb")
A = ARGS.parse_args()
OUT = HERE / A.out
cells = []


def md(text):
    cells.append({"cell_type": "markdown", "metadata": {}, "source": text.strip("\n").splitlines(True)})


def code(text):
    cells.append({"cell_type": "code", "metadata": {}, "execution_count": None, "outputs": [],
                  "source": text.strip("\n").splitlines(True)})


md("""
# AIWealth Advisor: fine-tuning the learning assistant's tutor (Qwen2.5-3B, QLoRA)

Requirement C of the AI engineering brief (docs/ai-platform/02-STAGE2-DESIGN.md §4, ADR-014). The tutor learns six tasks
from **tutor-ds-v1**:
- grounded answers with citations (the app's GroundedAnswers format);
- abstaining when the sources don't cover a question;
- Bloom-level quizzes;
- Socratic tutoring;
- structured concept explanations;
- risk-profile explanations.

Every prompt in the data is the application's own (GroundedAnswers, Services/Tutor/TutorPrompts), and every target passed
the application's own checks.

**Why a GPU notebook.** QLoRA needs an NVIDIA GPU with CUDA. The project PC's GeForce GT 710 can't run it, so training
runs on a free T4, and the trained model is served on the PC by AIWealth Advisor's own Ollama (port 11535).

**What it writes:**
- the LoRA adapter;
- a Q4_K_M GGUF with its Ollama Modelfile (the stock Qwen2.5 template);
- `run.json` and `metrics.jsonl` in the shape the AI Laboratory imports;
- the loss chart.

On Kaggle they go to the run's output. On Colab they go to `aiwealth-tutor/`.
""")

md("## 1. Setup: one GPU, a work folder, an output folder")
code(r"""
import os, glob, json, time, datetime
os.environ["CUDA_VISIBLE_DEVICES"] = "0"          # Kaggle's T4 machine has two GPUs; Unsloth trains on one
KAGGLE = os.path.isdir("/kaggle/input")
if KAGGLE:
    os.makedirs("/tmp/work", exist_ok=True); os.chdir("/tmp/work")   # /kaggle/working keeps only 20 GB
OUT_DIR = "/kaggle/working/aiwealth-tutor" if KAGGLE else "aiwealth-tutor"
os.makedirs(OUT_DIR, exist_ok=True)
STARTED = datetime.datetime.now(datetime.timezone.utc).isoformat()
!nvidia-smi
import torch
if not torch.cuda.is_available():
    raise SystemExit("No GPU: choose a T4 runtime.")
print("GPU:", torch.cuda.get_device_name(0))
""")

md("## 2. Install Unsloth (it brings transformers, trl, peft and bitsandbytes)")
code(r"""
!pip install -q unsloth
import unsloth, transformers, trl, peft
VERSIONS = {"unsloth": unsloth.__version__, "transformers": transformers.__version__, "trl": trl.__version__, "peft": peft.__version__, "torch": torch.__version__}
print(VERSIONS)
""")

md("""
## 3. Settings

- **MAX_SEQ_LENGTH 1280:** tutor-ds-v1's longest conversation is 1,189 tokens (measured with the Qwen tokenizer by
  check_dataset.py), so nothing is cut.
- **2 epochs** at 16 conversations per step: about 116 steps for tutor-ds-v1 (924 conversations) and 136 for
  tutor-ds-v2 (1,084).
""")
code(r"""
BASE_MODEL     = "unsloth/Qwen2.5-3B-Instruct-bnb-4bit"
MAX_SEQ_LENGTH = 1280
EPOCHS         = 2
LEARNING_RATE  = 2e-4
LORA_R         = 16
LORA_ALPHA     = 16
BATCH, ACCUM   = 4, 4
SEED           = 3407
OUTPUT_NAME    = "aiwealth-tutor-3b-ft"
OLLAMA_NAME    = "aiwealth-tutor:3b-ft"
RUN_ID         = "qlora-tutor-3b-" + datetime.datetime.now().strftime("%Y%m%d-%H%M")
""")

md("## 4. The data: tutor-ds-v1 (train / valid / test, split by document)")
code(r"""
def find(name):
    hits = glob.glob(f"/kaggle/input/**/{name}", recursive=True) if KAGGLE else glob.glob(name)
    if not hits and not KAGGLE:
        from google.colab import files
        files.upload()
        hits = glob.glob(name)
    if not hits:
        raise SystemExit(f"{name} not found: attach the tutor-ds-v1 dataset")
    return hits[0]

def read(name):
    return [json.loads(l) for l in open(find(name), encoding="utf-8") if l.strip()]

train_rows, valid_rows, test_rows = read("train.jsonl"), read("valid.jsonl"), read("test.jsonl")
manifest = json.load(open(find("manifest.json"), encoding="utf-8"))
from collections import Counter
print(manifest["version"], "| train", len(train_rows), dict(Counter(r["task"] for r in train_rows)))
print("valid", len(valid_rows), "| test", len(test_rows))
""")

md("## 5. Load Qwen2.5-3B-Instruct in 4-bit (the Q in QLoRA)")
code(r"""
from unsloth import FastLanguageModel
model, tokenizer = FastLanguageModel.from_pretrained(model_name=BASE_MODEL, max_seq_length=MAX_SEQ_LENGTH, load_in_4bit=True, dtype=None)
""")

md("""
## 6. Render each conversation with Qwen's chat template

Every example has its own system message (the app's prompt), so the template's default system text is never used.
That makes the rendering identical to Ollama's Qwen2.5 template.
""")
code(r"""
assert all(r["messages"][0]["role"] == "system" for r in train_rows + valid_rows + test_rows)
def render(row):
    return tokenizer.apply_chat_template(row["messages"], tokenize=False)
train_texts, valid_texts = [render(r) for r in train_rows], [render(r) for r in valid_rows]
assert all(t.startswith("<|im_start|>system\n") and "You are Qwen" not in t for t in train_texts)
lengths = [len(tokenizer(t, add_special_tokens=False)["input_ids"]) for t in train_texts]
print(f"tokens per conversation: shortest {min(lengths)}, longest {max(lengths)} (limit {MAX_SEQ_LENGTH}); total {sum(lengths):,}")
if max(lengths) > MAX_SEQ_LENGTH:
    raise SystemExit("a conversation is longer than MAX_SEQ_LENGTH")
print(train_texts[0][-500:])
""")

md("## 7. Add the LoRA adapter (about 1% of the weights are trained)")
code(r"""
model = FastLanguageModel.get_peft_model(
    model, r=LORA_R, lora_alpha=LORA_ALPHA, lora_dropout=0, bias="none",
    target_modules=["q_proj", "k_proj", "v_proj", "o_proj", "gate_proj", "up_proj", "down_proj"],
    use_gradient_checkpointing="unsloth", random_state=SEED)
TRAINABLE = sum(p.numel() for p in model.parameters() if p.requires_grad)
TOTAL = sum(p.numel() for p in model.parameters())
print(f"trainable {TRAINABLE:,} of {TOTAL:,}")
""")

md("""
## 8. Train on the final answer only

The loss is computed only on the assistant's reply. The instructions, sources and question are context. The masking is
checked on **both** the training and validation sets, so the validation loss measures the same thing as the training
loss.
""")
code(r"""
import inspect
from datasets import Dataset
from trl import SFTTrainer, SFTConfig
from unsloth.chat_templates import train_on_responses_only

cfg = inspect.signature(SFTConfig.__init__).parameters
config = SFTConfig(
    dataset_text_field="text", per_device_train_batch_size=BATCH, per_device_eval_batch_size=BATCH,
    gradient_accumulation_steps=ACCUM, num_train_epochs=EPOCHS, learning_rate=LEARNING_RATE, warmup_steps=6,
    lr_scheduler_type="linear", optim="adamw_8bit", weight_decay=0.01, logging_steps=5, eval_steps=20,
    seed=SEED, output_dir="outputs", report_to="none",
    **{("max_length" if "max_length" in cfg else "max_seq_length"): MAX_SEQ_LENGTH,
       ("eval_strategy" if "eval_strategy" in cfg else "evaluation_strategy"): "steps"})
tr = inspect.signature(SFTTrainer.__init__).parameters
trainer = SFTTrainer(model=model, train_dataset=Dataset.from_dict({"text": train_texts}),
                     eval_dataset=Dataset.from_dict({"text": valid_texts}), args=config,
                     **{("processing_class" if "processing_class" in tr else "tokenizer"): tokenizer})
trainer = train_on_responses_only(trainer, instruction_part="<|im_start|>user\n", response_part="<|im_start|>assistant\n")

ANSWER = tokenizer("<|im_start|>assistant\n", add_special_tokens=False)["input_ids"]
def answer_only(ex):
    ids, n = ex["input_ids"], len(ANSWER)
    starts = [i for i in range(len(ids) - n + 1) if ids[i:i + n] == ANSWER]
    cut = starts[-1] + n if starts else len(ids)
    return {"labels": [-100] * cut + list(ids[cut:])}
def masked(ds):
    row = ds[0]
    return "labels" in row and row["labels"][0] == -100 and any(l != -100 for l in row["labels"])
for name in ("train_dataset", "eval_dataset"):
    ds = getattr(trainer, name)
    if not masked(ds):
        print(f"{name}: applying the answer-only mask")
        setattr(trainer, name, ds.map(answer_only))
    assert masked(getattr(trainer, name)), name
row = trainer.train_dataset[0]
print("learned part of the first example:\n", tokenizer.decode([t for t, l in zip(row["input_ids"], row["labels"]) if l != -100]))

INITIAL_VALID = trainer.evaluate()["eval_loss"]
print("validation loss before training:", round(INITIAL_VALID, 4))
t0 = time.time()
FastLanguageModel.for_training(model)
stats = trainer.train()
TRAIN_SECONDS = time.time() - t0
print(f"training took {TRAIN_SECONDS / 60:.1f} min")
""")

md("## 9. Loss curves, and the run record the AI Laboratory imports")
code(r"""
import matplotlib.pyplot as plt
log = trainer.state.log_history
steps_per_epoch = max(1, -(-len(train_rows) // (BATCH * ACCUM)))
metrics = [{"step": 0, "epoch": 0.0, "split": "valid", "loss": round(INITIAL_VALID, 5)}]
for h in log:
    if "loss" in h:
        metrics.append({"step": h["step"], "epoch": round(h["step"] / steps_per_epoch, 3), "split": "train", "loss": round(h["loss"], 5), "lr": h.get("learning_rate")})
    if "eval_loss" in h:
        metrics.append({"step": h["step"], "epoch": round(h["step"] / steps_per_epoch, 3), "split": "valid", "loss": round(h["eval_loss"], 5)})
valid = [m for m in metrics if m["split"] == "valid"]
best = min(valid, key=lambda m: m["loss"])
run_dir = os.path.join(OUT_DIR, RUN_ID)
os.makedirs(run_dir, exist_ok=True)
with open(os.path.join(run_dir, "metrics.jsonl"), "w") as f:
    for m in metrics:
        f.write(json.dumps(m) + "\n")
run = {"run_id": RUN_ID, "kind": "QLoRA", "status": "completed", "started_at": STARTED,
       "finished_at": datetime.datetime.now(datetime.timezone.utc).isoformat(),
       "base_model": BASE_MODEL, "dataset_version": manifest["version"], "dataset_counts": manifest.get("counts"),
       "config": {"epochs": EPOCHS, "lr": LEARNING_RATE, "rank": LORA_R, "alpha": LORA_ALPHA, "max_len": MAX_SEQ_LENGTH,
                  "batch": BATCH, "accum": ACCUM, "seed": SEED, "quantization": "4-bit (bitsandbytes)"},
       "lora_targets": ["q_proj", "k_proj", "v_proj", "o_proj", "gate_proj", "up_proj", "down_proj"],
       "parameters": {"trainable": TRAINABLE, "total": TOTAL}, "versions": VERSIONS,
       "hardware": {"gpu": torch.cuda.get_device_name(0), "cuda": True, "where": "Kaggle" if KAGGLE else "Colab"},
       "steps": {"per_epoch": steps_per_epoch, "total": trainer.state.global_step}, "last_step": trainer.state.global_step,
       "initial_valid_loss": round(INITIAL_VALID, 5), "best_valid_loss": best["loss"], "best_step": best["step"],
       "elapsed_seconds": round(TRAIN_SECONDS, 1), "ollama_model": OLLAMA_NAME}
json.dump(run, open(os.path.join(run_dir, "run.json"), "w"), indent=2)

tl = [(m["step"], m["loss"]) for m in metrics if m["split"] == "train"]
plt.figure(figsize=(7, 3.5))
plt.plot(*zip(*tl), marker="o", label="training loss (answers only)")
plt.plot(*zip(*[(m["step"], m["loss"]) for m in valid]), marker="s", label="validation loss (answers only)")
plt.xlabel("step"); plt.ylabel("loss"); plt.legend(); plt.grid(alpha=.3); plt.title("AIWealth tutor QLoRA (Qwen2.5-3B)")
plt.savefig(os.path.join(OUT_DIR, f"{OUTPUT_NAME}-loss.png"), dpi=150, bbox_inches="tight"); plt.show()
print(json.dumps({k: run[k] for k in ("initial_valid_loss", "best_valid_loss", "best_step", "last_step", "elapsed_seconds")}, indent=1))
""")

md("## 10. A look at three held-out replies (the scored evaluation runs on the PC, through the app's own checks)")
code(r"""
FastLanguageModel.for_inference(model)
seen = set()
for row in test_rows:
    if row["task"] in seen or row["task"] not in ("qa", "quiz", "socratic"):
        continue
    seen.add(row["task"])
    prompt = tokenizer.apply_chat_template(row["messages"][:-1], tokenize=False, add_generation_prompt=True)
    ids = tokenizer(prompt, return_tensors="pt", add_special_tokens=False).to("cuda")
    out = model.generate(**ids, max_new_tokens=300, do_sample=False)
    print(f"--- {row['task']} {row['id']}\nMODEL: {tokenizer.decode(out[0][ids['input_ids'].shape[1]:], skip_special_tokens=True)}\nREF:   {row['messages'][-1]['content'][:300]}\n")
""")

md("## 11. Export: the adapter, a Q4_K_M GGUF and its Ollama Modelfile (the stock Qwen2.5 template)")
code("TEMPLATE = " + json.dumps(TEMPLATE) + "\n" + r"""
model.save_pretrained(os.path.join(OUT_DIR, f"{OUTPUT_NAME}-lora"))
tokenizer.save_pretrained(os.path.join(OUT_DIR, f"{OUTPUT_NAME}-lora"))
attempts = [("q4_k_m", lambda: model.save_pretrained_gguf(OUTPUT_NAME, tokenizer, quantization_method="q4_k_m")),
            ("q8_0", lambda: model.save_pretrained_gguf(OUTPUT_NAME, tokenizer, quantization_method="q8_0"))]
for quant, save in attempts:
    try:
        save(); print("saved", quant); break
    except Exception as e:
        print(quant, "failed:", type(e).__name__, str(e)[:200])
else:
    raise SystemExit("no GGUF written; the adapter is saved")
gguf = sorted(set(glob.glob(f"{OUTPUT_NAME}*/*.gguf") + glob.glob(f"{OUTPUT_NAME}*.gguf") + glob.glob("*.gguf")))
gguf = [g for g in gguf if "q4_k_m" in g.lower()] or [g for g in gguf if "q8_0" in g.lower()] or gguf
import shutil
target = os.path.join(OUT_DIR, f"{OUTPUT_NAME}.{'Q4_K_M' if 'q4_k_m' in gguf[0].lower() else 'Q8_0'}.gguf")
shutil.copy(gguf[0], target)
q3 = '"' * 3
with open(os.path.join(OUT_DIR, "Modelfile"), "w", newline="\n") as f:
    f.write(f"FROM ./{os.path.basename(target)}\nTEMPLATE {q3}{TEMPLATE}{q3}\n"
            'PARAMETER stop "<|im_end|>"\nPARAMETER stop "<|endoftext|>"\n')
print(sorted(os.listdir(OUT_DIR)), f"{os.path.getsize(target) / 1e9:.2f} GB")
""")

# One builder, more than one dataset version: v1's names are the defaults, so its notebook rebuilds unchanged.
for c in cells:
    c["source"] = ["".join(c["source"]).replace("tutor-ds-v1", A.dataset).replace("aiwealth-tutor-3b-ft", A.name)
                   .replace("aiwealth-tutor:3b-ft", A.ollama)]
    c["source"] = c["source"][0].splitlines(True)
nb = {"cells": cells, "metadata": {"accelerator": "GPU", "kernelspec": {"name": "python3", "display_name": "Python 3", "language": "python"},
                                   "language_info": {"name": "python"}}, "nbformat": 4, "nbformat_minor": 0}
OUT.write_text(json.dumps(nb, indent=1, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
print("wrote", OUT.relative_to(ROOT), len(cells), "cells")

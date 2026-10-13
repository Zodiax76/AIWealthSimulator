"""LoRA fine-tuning of a small instruct model on the CPU (Transformers + PEFT, plain PyTorch loop).

    python train_lora.py --data <dataset dir with train.jsonl, valid.jsonl> --base <model dir> --runs <runs dir> [options]

Each line of train.jsonl / valid.jsonl is {"id", "task", "messages": [{"role", "content"}, ...]}. The loss is computed only
on the assistant's tokens (every other token's label is -100), so the model learns the answers, not the prompts.

A run writes to <runs>/<run-id>/:
  run.json        configuration, versions, dataset manifest hash, timings, best checkpoint, final status
  metrics.jsonl   one line per logged step: {"step", "epoch", "split": "train"|"valid", "loss", "lr", "seconds"}
  checkpoints/step-N/   the LoRA adapter (adapter_model.safetensors + adapter_config.json) at each evaluation
  adapter/        the adapter with the lowest validation loss
Nothing here is simulated: every number in metrics.jsonl is a loss the model actually produced.
"""
import argparse, hashlib, json, math, os, platform, random, sys, time
from datetime import datetime, timezone
from pathlib import Path

import torch
from peft import LoraConfig, get_peft_model
from transformers import AutoModelForCausalLM, AutoTokenizer

p = argparse.ArgumentParser()
p.add_argument("--data", required=True)
p.add_argument("--base", required=True)
p.add_argument("--runs", required=True)
p.add_argument("--run-id", default=None)
p.add_argument("--epochs", type=float, default=1.0)
p.add_argument("--max-steps", type=int, default=0, help="stop after this many optimiser steps (0 = use --epochs)")
p.add_argument("--max-len", type=int, default=1024)
p.add_argument("--lr", type=float, default=2e-4)
p.add_argument("--warmup", type=float, default=0.05, help="fraction of steps used for linear warm-up")
p.add_argument("--accum", type=int, default=8, help="examples per optimiser step (batch 1, accumulated)")
p.add_argument("--rank", type=int, default=16)
p.add_argument("--alpha", type=int, default=32)
p.add_argument("--dropout", type=float, default=0.05)
p.add_argument("--log-every", type=int, default=5, help="optimiser steps between train-loss log lines")
p.add_argument("--eval-every", type=int, default=50, help="optimiser steps between validation runs")
p.add_argument("--eval-limit", type=int, default=0, help="validation examples per evaluation (0 = all)")
p.add_argument("--threads", type=int, default=os.cpu_count() or 4)
p.add_argument("--seed", type=int, default=42)
args = p.parse_args()

torch.manual_seed(args.seed); random.seed(args.seed)
torch.set_num_threads(args.threads)
data, base = Path(args.data), Path(args.base)
run_id = args.run_id or datetime.now().strftime("lora-%Y%m%d-%H%M%S")
run = Path(args.runs) / run_id
(run / "checkpoints").mkdir(parents=True, exist_ok=True)
metrics_file = open(run / "metrics.jsonl", "a", encoding="utf-8")


def sha256(path: Path) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for block in iter(lambda: f.read(1 << 20), b""):
            h.update(block)
    return h.hexdigest()


info = {
    "run_id": run_id, "kind": "LoRA", "status": "running", "started_at": datetime.now(timezone.utc).isoformat(),
    "base_model": base.name, "base_model_path": str(base), "dataset_path": str(data),
    "dataset_manifest_sha256": sha256(data / "manifest.json") if (data / "manifest.json").exists() else None,
    "dataset_version": json.loads((data / "manifest.json").read_text(encoding="utf-8")).get("version")
                       if (data / "manifest.json").exists() else None,
    "train_sha256": sha256(data / "train.jsonl"), "valid_sha256": sha256(data / "valid.jsonl"),
    "config": {k: v for k, v in vars(args).items() if k not in ("data", "base", "runs", "run_id")},
    "lora_targets": ["q_proj", "k_proj", "v_proj", "o_proj", "gate_proj", "up_proj", "down_proj"],
    "versions": {"python": platform.python_version(), "torch": torch.__version__,
                 "transformers": __import__("transformers").__version__, "peft": __import__("peft").__version__},
    "hardware": {"cpu": platform.processor(), "threads": args.threads, "cuda": torch.cuda.is_available()},
}


def save_info():
    (run / "run.json").write_text(json.dumps(info, indent=2), encoding="utf-8")


save_info()
tok = AutoTokenizer.from_pretrained(base)
model = AutoModelForCausalLM.from_pretrained(base, dtype=torch.float32)
model = get_peft_model(model, LoraConfig(r=args.rank, lora_alpha=args.alpha, lora_dropout=args.dropout,
                                         target_modules=info["lora_targets"], task_type="CAUSAL_LM"))
trainable = sum(p.numel() for p in model.parameters() if p.requires_grad)
total = sum(p.numel() for p in model.parameters())
info["parameters"] = {"trainable": trainable, "total": total}
print(f"{run_id}: {trainable:,} trainable of {total:,} parameters ({100 * trainable / total:.2f}%)", flush=True)


def encode(example):
    """Token ids and labels for one conversation; only assistant message tokens are learned."""
    msgs = example["messages"]
    ids, labels = [], []
    for i, m in enumerate(msgs):
        before = tok.apply_chat_template(msgs[:i], tokenize=False) if i else ""
        if m["role"] == "assistant":
            prompt = tok.apply_chat_template(msgs[:i], tokenize=False, add_generation_prompt=True)
            head = tok(prompt[len(before):], add_special_tokens=False)["input_ids"]
            ids += head; labels += [-100] * len(head)
        full = tok.apply_chat_template(msgs[:i + 1], tokenize=False)
        start = len(prompt) if m["role"] == "assistant" else len(before)
        part = tok(full[start:], add_special_tokens=False)["input_ids"]
        ids += part; labels += part if m["role"] == "assistant" else [-100] * len(part)
    return ids[:args.max_len], labels[:args.max_len]


def load(name):
    rows = [json.loads(line) for line in open(data / name, encoding="utf-8") if line.strip()]
    encoded = [encode(r) for r in rows]
    kept = [(ids, lab) for ids, lab in encoded if any(l != -100 for l in lab)]
    return kept, len(rows) - len(kept)


train, dropped_t = load("train.jsonl")
valid, dropped_v = load("valid.jsonl")
info["examples"] = {"train": len(train), "valid": len(valid), "dropped_no_answer_tokens": dropped_t + dropped_v,
                    "train_tokens": sum(len(i) for i, _ in train), "truncated": sum(len(i) == args.max_len for i, _ in train)}
steps_per_epoch = math.ceil(len(train) / args.accum)
total_steps = args.max_steps or math.ceil(steps_per_epoch * args.epochs)
warmup = max(1, int(total_steps * args.warmup))
info["steps"] = {"per_epoch": steps_per_epoch, "total": total_steps, "warmup": warmup}
save_info()
print(f"train {len(train)} examples, valid {len(valid)}; {total_steps} optimiser steps of {args.accum}", flush=True)

opt = torch.optim.AdamW([p for p in model.parameters() if p.requires_grad], lr=args.lr, weight_decay=0.0)
# Linear warm-up to the full learning rate, then linear decay to zero at the last step.
sched = torch.optim.lr_scheduler.LambdaLR(
    opt, lambda s: (s + 1) / warmup if s < warmup else max(0.0, (total_steps - s) / max(1, total_steps - warmup)))


def loss_of(ids, labels):
    x = torch.tensor([ids]); y = torch.tensor([labels])
    return model(input_ids=x, labels=y).loss


def evaluate():
    model.eval()
    subset = valid[:args.eval_limit] if args.eval_limit else valid
    with torch.no_grad():
        losses = [loss_of(i, l).item() for i, l in subset]
    model.train()
    return sum(losses) / len(losses)


def log(step, split, loss, started):
    row = {"step": step, "epoch": round(step / steps_per_epoch, 3), "split": split, "loss": round(loss, 5),
           "lr": sched.get_last_lr()[0], "seconds": round(time.time() - started, 1)}
    metrics_file.write(json.dumps(row) + "\n"); metrics_file.flush()
    print(json.dumps(row), flush=True)


order = list(range(len(train)))
best, best_step, started = math.inf, None, time.time()
first = evaluate(); log(0, "valid", first, started)
model.train(); step, seen, window = 0, 0, []
try:
    while step < total_steps:
        random.shuffle(order)
        for idx in order:
            ids, labels = train[idx]
            loss = loss_of(ids, labels) / args.accum
            loss.backward(); window.append(loss.item() * args.accum); seen += 1
            if seen % args.accum:
                continue
            torch.nn.utils.clip_grad_norm_(model.parameters(), 1.0)
            opt.step(); sched.step(); opt.zero_grad(); step += 1
            if step % args.log_every == 0 or step == total_steps:
                log(step, "train", sum(window) / len(window), started); window = []
            if step % args.eval_every == 0 or step == total_steps:
                v = evaluate(); log(step, "valid", v, started)
                ckpt = run / "checkpoints" / f"step-{step}"
                model.save_pretrained(ckpt)
                if v < best:
                    best, best_step = v, step
                    model.save_pretrained(run / "adapter")
                info.update(best_valid_loss=round(best, 5), best_step=best_step, last_step=step,
                            elapsed_seconds=round(time.time() - started, 1)); save_info()
            if step >= total_steps:
                break
    info.update(status="completed")
except KeyboardInterrupt:
    info.update(status="stopped")
finally:
    info.update(finished_at=datetime.now(timezone.utc).isoformat(), elapsed_seconds=round(time.time() - started, 1),
                seconds_per_step=round((time.time() - started) / max(1, step), 2), last_step=step,
                initial_valid_loss=round(first, 5))
    save_info(); metrics_file.close()
    print(f"{run_id}: {info['status']} after {step} steps in {info['elapsed_seconds']} s; best valid loss {best:.4f} at step {best_step}", flush=True)

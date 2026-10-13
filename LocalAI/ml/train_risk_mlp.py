"""Trains the experimental MLP risk classifier (a small neural network, not the language model).

    python train_risk_mlp.py --runs <runs dir> [--investors 6000 --hidden 32,16 --epochs 200 --lr 0.001 --seed 42]

What it learns: a synthetic investor's risk profile (Conservative … Aggressive) from the risk questionnaire's five answers
(each 1–4), their age and their income band. The labels are synthetic, made by the generator below: the questionnaire's
own bands (the app's RiskProfiler: 5–7, 8–10, 11–13, 14–16, 17–20), then two things the questionnaire alone can't see:
investors over 60 are capped at Balanced, investors under 30 with a long horizon move up one step, and 6% of labels move
one step either way, as two human advisers might disagree. So the rule is a fair baseline that the network should beat
on held-out investors, and both are reported. Nothing here is real investor data.

A run writes, in the same shape as the LoRA trainer, <runs>/<run-id>/:
  run.json       configuration, data summary, timings, the test metrics and the baseline's
  metrics.jsonl  one line per epoch per split: {"step", "epoch", "split", "loss", "accuracy"}
  model.json     the weights, the feature scaling and the class names: the app runs the forward pass in C#
"""
import argparse, json, math, platform, random, time
from datetime import datetime, timezone
from pathlib import Path

import numpy as np
import torch
from torch import nn

PROFILES = ["Conservative", "Moderate", "Balanced", "Growth", "Aggressive"]
FEATURES = ["horizon", "reaction", "experience", "income_stability", "goal", "age", "income_band"]

p = argparse.ArgumentParser()
p.add_argument("--runs", required=True)
p.add_argument("--run-id", default=None)
p.add_argument("--investors", type=int, default=6000)
p.add_argument("--hidden", default="32,16")
p.add_argument("--epochs", type=int, default=200)
p.add_argument("--lr", type=float, default=0.001)
p.add_argument("--batch", type=int, default=64)
p.add_argument("--dropout", type=float, default=0.1)
p.add_argument("--patience", type=int, default=15, help="stop after this many epochs without a better validation loss")
p.add_argument("--seed", type=int, default=42)
args = p.parse_args()
random.seed(args.seed); np.random.seed(args.seed); torch.manual_seed(args.seed)
torch.set_num_threads(4)


def rule_profile(score: int) -> int:
    """The app's RiskProfiler.FromScore bands, as a class index."""
    return 0 if score <= 7 else 1 if score <= 10 else 2 if score <= 13 else 3 if score <= 16 else 4


def generate(n: int, rng: np.random.Generator):
    tolerance = rng.normal(0, 1, n)                       # a hidden attitude to risk
    age = rng.integers(21, 71, n)
    income_band = rng.integers(1, 5, n)
    def answer(weight, extra):
        return np.clip(np.rint(2.5 + weight * tolerance + extra + rng.normal(0, 0.6, n)), 1, 4).astype(int)
    horizon = answer(0.7, -0.02 * (age - 45))             # older investors tend to have shorter horizons
    reaction = answer(0.9, 0)
    experience = answer(0.6, 0.015 * (age - 45))          # and more experience
    income_stability = answer(0.4, 0.25 * (income_band - 2.5))
    goal = answer(0.8, 0)
    answers = np.stack([horizon, reaction, experience, income_stability, goal], axis=1)
    label = np.array([rule_profile(int(s)) for s in answers.sum(axis=1)])
    label = np.where(age > 60, np.minimum(label, 2), label)                       # cap at Balanced after 60
    label = np.where((age < 30) & (horizon == 4), np.minimum(label + 1, 4), label)  # young, long horizon: one step up
    flip = rng.random(n) < 0.06                                                    # advisers disagree on some cases
    label = np.where(flip, np.clip(label + rng.choice([-1, 1], n), 0, 4), label)
    x = np.column_stack([answers, age, income_band]).astype(np.float32)
    return x, label.astype(np.int64)


rng = np.random.default_rng(args.seed)
x, y = generate(args.investors, rng)
order = rng.permutation(len(x))
n_train, n_valid = int(0.7 * len(x)), int(0.15 * len(x))
train_idx, valid_idx, test_idx = order[:n_train], order[n_train:n_train + n_valid], order[n_train + n_valid:]
mean, std = x[train_idx].mean(axis=0), x[train_idx].std(axis=0) + 1e-6     # scaling from the training split only
def scaled(idx): return torch.tensor((x[idx] - mean) / std), torch.tensor(y[idx])
(xt, yt), (xv, yv), (xs, ys) = scaled(train_idx), scaled(valid_idx), scaled(test_idx)

hidden = [int(h) for h in args.hidden.split(",") if h]
layers, width = [], len(FEATURES)
for h in hidden:
    layers += [nn.Linear(width, h), nn.ReLU(), nn.Dropout(args.dropout)]
    width = h
layers.append(nn.Linear(width, len(PROFILES)))
model = nn.Sequential(*layers)
opt = torch.optim.Adam(model.parameters(), lr=args.lr)
loss_fn = nn.CrossEntropyLoss()

run_id = args.run_id or datetime.now().strftime("mlp-%Y%m%d-%H%M%S")
run = Path(args.runs) / run_id
run.mkdir(parents=True, exist_ok=True)
metrics = open(run / "metrics.jsonl", "w", encoding="utf-8")
info = {
    "run_id": run_id, "kind": "MLP", "status": "running", "started_at": datetime.now(timezone.utc).isoformat(),
    "model": f"MLP {len(FEATURES)}-{'-'.join(map(str, hidden))}-{len(PROFILES)}", "features": FEATURES, "classes": PROFILES,
    "config": {k: v for k, v in vars(args).items() if k not in ("runs", "run_id")},
    "data": {"generator": "synthetic investors (see the script's docstring)", "investors": len(x), "train": len(train_idx), "valid": len(valid_idx), "test": len(test_idx),
             "class_counts": {PROFILES[i]: int((y == i).sum()) for i in range(len(PROFILES))}},
    "versions": {"python": platform.python_version(), "torch": torch.__version__, "numpy": np.__version__},
    "parameters": sum(p.numel() for p in model.parameters()),
}


def evaluate(xx, yy):
    model.eval()
    with torch.no_grad():
        logits = model(xx)
        return loss_fn(logits, yy).item(), (logits.argmax(1) == yy).float().mean().item(), logits.argmax(1).numpy()


best, best_state, best_epoch, stale, started = math.inf, None, 0, 0, time.time()
for epoch in range(1, args.epochs + 1):
    model.train()
    perm = torch.randperm(len(xt))
    total, correct = 0.0, 0
    for i in range(0, len(xt), args.batch):
        b = perm[i:i + args.batch]
        logits = model(xt[b])
        loss = loss_fn(logits, yt[b])
        opt.zero_grad(); loss.backward(); opt.step()
        total += loss.item() * len(b); correct += (logits.argmax(1) == yt[b]).sum().item()
    train_loss, train_acc = total / len(xt), correct / len(xt)
    valid_loss, valid_acc, _ = evaluate(xv, yv)
    for split, l, a in (("train", train_loss, train_acc), ("valid", valid_loss, valid_acc)):
        metrics.write(json.dumps({"step": epoch, "epoch": epoch, "split": split, "loss": round(l, 5), "accuracy": round(a, 4), "seconds": round(time.time() - started, 2)}) + "\n")
    metrics.flush()
    if valid_loss < best - 1e-4:
        best, best_epoch, stale = valid_loss, epoch, 0
        best_state = {k: v.clone() for k, v in model.state_dict().items()}
    else:
        stale += 1
        if stale >= args.patience:
            break
metrics.close()
model.load_state_dict(best_state)

# Test: the network against the questionnaire rule on the same held-out investors.
test_loss, test_acc, pred = evaluate(xs, ys)
truth = ys.numpy()
rule = np.array([rule_profile(int(s)) for s in x[test_idx][:, :5].sum(axis=1)])
def macro_f1(t, p):
    f1s = []
    for c in range(len(PROFILES)):
        tp = ((p == c) & (t == c)).sum(); fp = ((p == c) & (t != c)).sum(); fn = ((p != c) & (t == c)).sum()
        f1s.append(0.0 if tp == 0 else 2 * tp / (2 * tp + fp + fn))
    return float(np.mean(f1s))
confusion = [[int(((truth == a) & (pred == b)).sum()) for b in range(len(PROFILES))] for a in range(len(PROFILES))]
info.update(status="completed", finished_at=datetime.now(timezone.utc).isoformat(), elapsed_seconds=round(time.time() - started, 2),
            epochs_run=epoch, best_epoch=best_epoch, best_valid_loss=round(best, 5),
            test={"loss": round(test_loss, 5), "accuracy": round(test_acc, 4), "macro_f1": round(macro_f1(truth, pred), 4), "confusion": confusion},
            baseline_rule={"accuracy": round(float((rule == truth).mean()), 4), "macro_f1": round(macro_f1(truth, rule), 4)})
(run / "run.json").write_text(json.dumps(info, indent=2), encoding="utf-8")

# Weights for the C# forward pass: Linear layers in order, ReLU between them, softmax at the end.
linear = [m for m in model if isinstance(m, nn.Linear)]
(run / "model.json").write_text(json.dumps({
    "kind": "risk-mlp", "run_id": run_id, "features": FEATURES, "classes": PROFILES,
    "mean": [float(v) for v in mean], "std": [float(v) for v in std],
    "layers": [{"weights": m.weight.detach().numpy().round(6).tolist(), "bias": m.bias.detach().numpy().round(6).tolist()} for m in linear],
    "test_accuracy": info["test"]["accuracy"], "baseline_accuracy": info["baseline_rule"]["accuracy"],
}), encoding="utf-8")
print(f"{run_id}: {epoch} epochs (best {best_epoch}), test accuracy {test_acc:.3f} vs questionnaire rule {info['baseline_rule']['accuracy']:.3f}; {run}")

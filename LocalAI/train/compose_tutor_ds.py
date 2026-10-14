r"""Make tutor-ds-v2: tutor-ds-v1 exactly, plus the new Socratic turns and nothing else.

    python LocalAI/train/compose_tutor_ds.py --base <tutor-ds-v1> --build <a fresh --tutor-dataset build> --out <tutor-ds-v2>

Why compose instead of rebuilding: the dataset builder (Eval --tutor-dataset) draws every example's distractor passages
and variants from one random stream, so adding content shifts the draws for everything after it, held-out test rows
included. A rebuilt v2 would differ from v1 in hundreds of rows and its test set would change, so "v1-ft against
v2-ft" would no longer isolate the new data.

Here v2's valid and test splits are v1's files byte for byte, and v2's train split is v1's train plus the rows whose
id contains "-soc2-" (LocalAI/train/content/kb/*-soc2.jsonl, all on training documents), taken from the fresh build,
which renders them with the app's own prompts and checks. The added rows are shuffled in with a fixed seed.
"""
from __future__ import annotations

import argparse
import hashlib
import json
import pathlib
import random
import shutil


def read(path: pathlib.Path) -> list[str]:
    return [l for l in path.read_text(encoding="utf-8").splitlines() if l.strip()]


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--base", type=pathlib.Path, required=True)
    ap.add_argument("--build", type=pathlib.Path, required=True)
    ap.add_argument("--out", type=pathlib.Path, required=True)
    ap.add_argument("--marker", default="-soc2-")
    ap.add_argument("--version", default="tutor-ds-v2")
    ap.add_argument("--seed", type=int, default=42)
    a = ap.parse_args()

    base = read(a.base / "train.jsonl")
    new = [l for l in read(a.build / "train.jsonl") if a.marker in json.loads(l)["id"]]
    for split in ("valid", "test"):
        stray = [json.loads(l)["id"] for l in read(a.build / f"{split}.jsonl") if a.marker in json.loads(l)["id"]]
        assert not stray, f"new rows landed in {split}: {stray[:5]}"
    ids = {json.loads(l)["id"] for l in base}
    clash = [json.loads(l)["id"] for l in new if json.loads(l)["id"] in ids]
    assert new and not clash, f"no new rows, or ids already in the base: {clash[:5]}"

    train = base + new
    random.Random(a.seed).shuffle(train)
    a.out.mkdir(parents=True, exist_ok=True)
    (a.out / "train.jsonl").write_text("\n".join(train) + "\n", encoding="utf-8", newline="\n")
    for split in ("valid", "test"):
        shutil.copyfile(a.base / f"{split}.jsonl", a.out / f"{split}.jsonl")

    manifest = json.loads((a.base / "manifest.json").read_text(encoding="utf-8"))
    tasks: dict[str, int] = {}
    for l in train:
        t = json.loads(l)["task"]
        tasks[t] = tasks.get(t, 0) + 1
    manifest.update({
        "version": a.version,
        "composed_from": {"base": manifest.get("version", a.base.name), "added_rows": len(new), "marker": a.marker,
                          "valid_and_test": "the base's files, byte for byte"},
        "train_tasks": tasks,
        # The trainer reports these as the run's dataset counts (run.json), so they must describe this dataset.
        "counts": {**manifest.get("counts", {}), "train": {**tasks, "total": len(train)}},
        "sha256": {s: hashlib.sha256((a.out / f"{s}.jsonl").read_bytes()).hexdigest()
                   for s in ("train", "valid", "test")},
    })
    (a.out / "manifest.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", encoding="utf-8",
                                         newline="\n")
    print(f"{a.version}: train {len(base)} + {len(new)} = {len(train)} {tasks}; valid and test copied from the base")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())

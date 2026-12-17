"""
ONNX check (SRS feature 18 / test 19).

1. Inspects models/boss_model.onnx (the global Tier 2 model): inputs, outputs, and what it
   predicts after each action under both candidate input orders (alphabetical / SRS table).
2. If scikit-learn + skl2onnx are installed, trains a fresh depth-4 tree on synthetic
   data, exports it, and checks onnxruntime gives exactly the same predictions.

Usage:  python scripts/verify_onnx.py
"""
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from app.vocab import VOCAB, FEATURE_ORDERS       # noqa: E402
from app import train_model                       # noqa: E402
from app.feature_engineering import lag_matrix    # noqa: E402

BOSS = os.path.join(train_model.MODELS_DIR, "boss_model.onnx")


def inspect(path, title, order=None):
    print(f"== {title} ==")
    if not os.path.exists(path):
        print("  not found"); return
    m = train_model.OnnxTreeModel(path, order)
    meta = m.sess.get_modelmeta().custom_metadata_map
    if meta:
        print("  metadata:", meta)
    for i in m.sess.get_inputs():
        print(f"  input : {i.name} {i.shape} {i.type}")
    for o in m.sess.get_outputs():
        print(f"  output: {o.name} {o.shape} {o.type}")
    print("  feature order used (one-hot):", m.feature_order)
    seen = set()
    for a in m.feature_order:
        label, p = m.proba(a)
        seen.add(label)
        print(f"  after {a:13} -> {label:13} p={p.get(label, 0):.3f}")
    print(f"  distinct predictions: {len(seen)} of {len(VOCAB)}")


def parity_check():
    print("\n== export + parity ==")
    if train_model.DecisionTreeClassifier is None:
        print("  scikit-learn not installed - skipped"); return
    rng = random.Random(1)
    pattern = ["move_left", "move_right", "light_attack", "block", "dodge"]
    runs = {}
    for r in range(4):
        seq = [pattern[i % len(pattern)] if rng.random() > 0.2 else rng.choice(VOCAB) for i in range(60)]
        runs[r] = seq
    X, y = lag_matrix(runs)
    clf_model = train_model.train(X, y, n_actions=240, export_onnx=False)
    path = os.path.join(train_model.MODELS_DIR, "parity_check.onnx")
    onnx_model, parity = train_model.export_and_verify(clf_model.clf, path)
    if parity is None:
        print("  skl2onnx / onnxruntime not installed - skipped")
    else:
        print(f"  exported {path}")
        print(f"  sklearn vs onnxruntime predictions identical on all 8 inputs: {parity}")


if __name__ == "__main__":
    for name, order in FEATURE_ORDERS.items():
        inspect(BOSS, f"models/boss_model.onnx - input order: {name}", order)
        print()
    parity_check()

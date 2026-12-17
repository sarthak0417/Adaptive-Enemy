"""
Offline evaluation of the prediction tiers on synthetic players (SRS feature 20, Testability).

Each synthetic persona follows a habit (a repeating action pattern) but deviates randomly
with probability `noise`. For every action we ask each method to predict the NEXT action
before it happens (online, no peeking) and count hits.

Methods
  chance      1/8 = 12.5 % (expected accuracy of guessing)
  tier0       static hand-crafted matrix (control)
  tier1       in-run tally with back-off (run mode when no trusted context)
  tier2       decision tree trained on the persona's PREVIOUS runs, tested on a new run
  pipeline    the real backend selection logic (Tier 2 -> Tier 1 -> fallbacks)

Also reports tier1 "trusted" coverage: how often the 3-repetition rule fired, and the
accuracy when it did (this is when the boss actually counters).

Usage:  python scripts/evaluate.py [--runs 6] [--actions 90] [--seed 0]
Writes: results/eval_results.csv
"""
import argparse
import csv
import os
import random
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from app import baseline                                       # noqa: E402
from app.tally import TallyPredictor                           # noqa: E402
from app.feature_engineering import lag_matrix                 # noqa: E402
from app.vocab import VOCAB                                    # noqa: E402
from app import train_model                                    # noqa: E402

from app.synthetic import PERSONAS, generate_run          # noqa: E402


def score_tier0(run):
    hits = sum(baseline.predict(prev)[0] == nxt for prev, nxt in zip(run[:-1], run[1:]))
    return hits, len(run) - 1


def score_tier1(run):
    t = TallyPredictor(3)
    hits = n = trusted = trusted_hits = 0
    for i, a in enumerate(run):
        if i > 0:
            r = t.predict()
            guess = r[0] if r else (t.mode() or baseline.predict(run[i - 1])[0])
            n += 1
            hits += guess == a
            if r:
                trusted += 1
                trusted_hits += guess == a
        t.observe(a)
    return hits, n, trusted, trusted_hits


def score_tier2(train_runs, test_run):
    X, y = lag_matrix({i: r for i, r in enumerate(train_runs)})
    model = train_model.train(X, y, n_actions=sum(len(r) for r in train_runs), export_onnx=False)
    if model is None:
        return None
    hits = sum(model.predict(prev)[0] == nxt for prev, nxt in zip(test_run[:-1], test_run[1:]))
    return hits, len(test_run) - 1


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--runs", type=int, default=6)
    ap.add_argument("--actions", type=int, default=90)
    ap.add_argument("--seed", type=int, default=0)
    args = ap.parse_args()
    rng = random.Random(args.seed)

    tier2_ok = train_model.DecisionTreeClassifier is not None
    rows = []
    print(f"{'persona':16} {'chance':>7} {'tier0':>7} {'tier1':>7} {'tier2':>7}   {'tier1 trusted (coverage / acc)':>30}")
    for name, (pattern, noise) in PERSONAS.items():
        runs = [generate_run(pattern, noise, args.actions, rng) for _ in range(args.runs)]
        t0h = t0n = t1h = t1n = tr = trh = t2h = t2n = 0
        for k, run in enumerate(runs):
            h, n = score_tier0(run); t0h += h; t0n += n
            h, n, a, b = score_tier1(run); t1h += h; t1n += n; tr += a; trh += b
            if tier2_ok and k >= 1:
                r = score_tier2(runs[:k], run)
                if r:
                    t2h += r[0]; t2n += r[1]
        row = {
            "persona": name, "noise": noise, "runs": args.runs, "actions_per_run": args.actions,
            "chance": 1 / len(VOCAB),
            "tier0": t0h / t0n, "tier1": t1h / t1n,
            "tier2": (t2h / t2n) if t2n else None,
            "tier1_trusted_coverage": tr / t1n, "tier1_trusted_accuracy": (trh / tr) if tr else None,
        }
        rows.append(row)
        f = lambda v: "   n/a" if v is None else f"{v * 100:6.1f}%"
        print(f"{name:16} {f(row['chance'])} {f(row['tier0'])} {f(row['tier1'])} {f(row['tier2'])}"
              f"   {f(row['tier1_trusted_coverage']):>14} / {f(row['tier1_trusted_accuracy'])}")

    if not tier2_ok:
        print("\n(tier2 skipped: scikit-learn is not installed)")

    out = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "results")
    os.makedirs(out, exist_ok=True)
    path = os.path.join(out, "eval_results.csv")
    with open(path, "w", newline="") as fh:
        w = csv.DictWriter(fh, fieldnames=list(rows[0].keys()))
        w.writeheader()
        w.writerows(rows)
    print(f"\nSaved {path}")
    print("Read: a method only 'learns' if it beats chance AND tier0. On random_control nothing should.")


if __name__ == "__main__":
    main()

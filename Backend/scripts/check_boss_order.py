"""
Which input order was boss_model.onnx trained with?

The model takes 8 one-hot inputs (the previous action) but its column order is not
documented. This script replays every real (previous action -> next action) pair stored in
the database through the model under each candidate order and measures how often it is right.
The order the model was really trained with should predict real players clearly better.

Usage:  python scripts/check_boss_order.py
Then set the winner when starting the server, e.g. (Windows):
    set BOSS_FEATURE_ORDER=srs
    python run_server.py
(default is "srs")
"""
import os
import sys
from collections import Counter

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from sqlalchemy import select                                    # noqa: E402
from app.database import SessionLocal, PlayerAction, init_db     # noqa: E402
from app.feature_engineering import group_runs                   # noqa: E402
from app.train_model import OnnxTreeModel                        # noqa: E402
from app.predictor import GLOBAL_MODEL_PATH                      # noqa: E402
from app.vocab import FEATURE_ORDERS                             # noqa: E402

MIN_PAIRS = 50


def main():
    init_db()
    with SessionLocal() as db:
        rows = [tuple(r) for r in db.execute(
            select(PlayerAction.session_id, PlayerAction.seq_num, PlayerAction.action)).all()]
    pairs = [(a, b) for run in group_runs(rows).values() for a, b in zip(run[:-1], run[1:])]
    print(f"Real (previous -> next) pairs in the database: {len(pairs)}")
    if len(pairs) < MIN_PAIRS:
        print(f"Not enough data yet - play a few Adaptive matches (need ~{MIN_PAIRS}+ pairs, more is better).")
        return

    majority = Counter(b for _, b in pairs).most_common(1)[0]
    print(f"Reference: chance 12.5 %, always-guess-'{majority[0]}' {100 * majority[1] / len(pairs):.1f} %\n")

    results = {}
    for name, order in FEATURE_ORDERS.items():
        model = OnnxTreeModel(GLOBAL_MODEL_PATH, order)
        cache = {a: model.predict(a)[0] for a in order}
        hits = sum(cache[a] == b for a, b in pairs)
        results[name] = hits / len(pairs)
        print(f"  {name:13} {100 * results[name]:5.1f} %   ({hits}/{len(pairs)})")

    best = max(results, key=results.get)
    gap = abs(results["alphabetical"] - results["srs"])
    print()
    if gap < 0.03:
        print("No clear winner (difference < 3 points): collect more data, or the model's predictions are")
        print("too generic to tell. Keep the default (srs).")
    else:
        print(f"Best fit: {best}.  Start the server with  BOSS_FEATURE_ORDER={best}")


if __name__ == "__main__":
    main()

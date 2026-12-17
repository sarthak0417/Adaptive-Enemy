"""
Lag feature matrices for Tier 2 (SRS 2.2).

For lag window w = 1 the previous action A_{t-1} is one-hot encoded into 8 binary
columns (VOCAB order) and the label y_t is the action that followed it.
Pairs are built INSIDE each run only (grouped by session_id "uuid:rN"), so the last
action of one attempt is never paired with the first action of another (no leakage).
"""
from collections import OrderedDict

from .vocab import one_hot, is_valid


def group_runs(rows):
    """rows: iterable of (session_id, seq_num, action). Returns {session_id: [actions in order]}."""
    runs = OrderedDict()
    for session_id, seq_num, action in sorted(rows, key=lambda r: (r[0], r[1])):
        if is_valid(action):
            runs.setdefault(session_id, []).append(action)
    return runs


def lag_matrix(runs):
    """Returns (X, y): X = list of 8-float one-hot rows, y = list of next-action labels."""
    X, y = [], []
    for actions in runs.values():
        for prev, nxt in zip(actions[:-1], actions[1:]):
            X.append(one_hot(prev))
            y.append(nxt)
    return X, y

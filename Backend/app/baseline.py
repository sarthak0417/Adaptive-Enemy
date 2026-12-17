"""
Tier 0 - Static Baseline (SRS 2.1).

A hand-crafted transition matrix P(A_t | A_{t-1}) written from general fighting-game
intuition, NOT learned from the player. It has zero memory and is the control
condition the adaptive tiers are benchmarked against. Unity uses the same table
(Tier0Baseline.cs) when the backend is unreachable.
"""
from .vocab import VOCAB, INDEX

# Rows: previous action. Values: probability of the next action (rows sum to 1).
# Column order = VOCAB: block, dodge, heavy, light, back, forward, left, right
_MATRIX = {
    "block":        [0.15, 0.10, 0.10, 0.35, 0.10, 0.10, 0.05, 0.05],  # block -> counter-attack
    "dodge":        [0.05, 0.15, 0.25, 0.25, 0.05, 0.15, 0.05, 0.05],  # dodge -> punish
    "heavy_attack": [0.15, 0.20, 0.10, 0.15, 0.20, 0.05, 0.075, 0.075],# heavy -> recover / back off
    "light_attack": [0.10, 0.10, 0.15, 0.40, 0.05, 0.10, 0.05, 0.05],  # light -> keep comboing
    "move_back":    [0.15, 0.10, 0.05, 0.05, 0.25, 0.25, 0.075, 0.075],
    "move_forward": [0.05, 0.05, 0.15, 0.40, 0.05, 0.20, 0.05, 0.05],  # close in -> attack
    "move_left":    [0.05, 0.05, 0.10, 0.25, 0.05, 0.15, 0.15, 0.20],
    "move_right":   [0.05, 0.05, 0.10, 0.25, 0.05, 0.15, 0.20, 0.15],
}
OPENING = "light_attack"   # prediction before the player has done anything


def distribution(prev_action):
    if prev_action not in _MATRIX:
        return {a: 1.0 / len(VOCAB) for a in VOCAB}
    return dict(zip(VOCAB, _MATRIX[prev_action]))


def predict(prev_action):
    """Most likely next action under the static matrix."""
    if prev_action not in _MATRIX:
        return OPENING, 1.0 / len(VOCAB)
    row = _MATRIX[prev_action]
    i = max(range(len(row)), key=row.__getitem__)
    return VOCAB[i], row[i]


def _check():
    for k, row in _MATRIX.items():
        assert k in INDEX and len(row) == len(VOCAB) and abs(sum(row) - 1.0) < 1e-6, k


_check()

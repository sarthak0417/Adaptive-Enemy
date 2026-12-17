"""
Synthetic players: habit patterns + random deviations. Used to
  * benchmark the tiers (scripts/evaluate.py)
Deterministic for a given seed, so results are reproducible.
"""
import random

from .vocab import VOCAB

PERSONAS = {
    # name: (habit pattern, probability of a random action instead)
    "combo_strafer":  (["move_left", "move_right", "light_attack"], 0.15),
    "turtle":         (["block", "block", "light_attack", "move_back"], 0.20),
    "aggressor":      (["move_forward", "light_attack", "light_attack", "heavy_attack"], 0.20),
    "evader":         (["dodge", "heavy_attack", "move_back", "move_left"], 0.25),
    "noisy_player":   (["light_attack", "dodge", "move_right"], 0.50),
    "random_control": ([], 1.00),
}


def generate_run(pattern, noise, n, rng):
    seq, i = [], rng.randrange(len(pattern)) if pattern else 0
    for _ in range(n):
        if not pattern or rng.random() < noise:
            seq.append(rng.choice(VOCAB))
        else:
            seq.append(pattern[i % len(pattern)])
            i += 1
    return seq


def seed_runs(runs_per_persona=4, actions=90, seed=42):
    """{run_id: [actions]} for every persona - the starting data for the global model."""
    rng = random.Random(seed)
    out = {}
    for name, (pattern, noise) in PERSONAS.items():
        for r in range(runs_per_persona):
            out[f"synthetic:{name}:r{r}"] = generate_run(pattern, noise, actions, rng)
    return out

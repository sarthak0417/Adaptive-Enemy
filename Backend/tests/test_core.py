"""Unit tests for the prediction logic (no web server needed).  Run: python -m pytest tests"""
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))

from app import baseline
from app.tally import TallyPredictor
from app.feature_engineering import group_runs, lag_matrix
from app.vocab import VOCAB, one_hot, is_valid


def test_vocabulary():
    assert len(VOCAB) == 8 and VOCAB == sorted(VOCAB)
    assert is_valid("dodge") and not is_valid("parry") and not is_valid("DROP TABLE")
    assert one_hot("block") == [1.0] + [0.0] * 7


def test_three_repetition_rule():
    t = TallyPredictor(min_count=3)
    combo = ["move_left", "move_right", "light_attack"]
    # Two repetitions: the bigram (left, right) has been seen only twice -> not trusted yet.
    for a in combo * 2 + ["move_left", "move_right"]:
        t.observe(a)
    r = t.predict()
    assert r is None or r[1] != "bigram"           # the combo has only completed twice
    bigram = t.bigram[("move_left", "move_right")]
    assert sum(bigram.values()) == 2
    # Third repetition completes -> the bigram context is trusted and predicts the habit.
    t.observe("light_attack")
    t.observe("move_left")
    t.observe("move_right")
    action, context, support, conf = t.predict()
    assert action == "light_attack" and context == "bigram" and support >= 3


def test_backoff_to_unigram():
    t = TallyPredictor(min_count=3)
    for a in ["block", "light_attack", "dodge", "block", "light_attack", "move_back", "block", "light_attack", "block"]:
        t.observe(a)
    # Context (light_attack, block) seen 0x as bigram with continuation; unigram 'block' seen 3x -> light_attack
    action, context, support, _ = t.predict()
    assert context == "unigram" and action == "light_attack" and support == 3


def test_random_play_is_not_a_habit():
    import random
    rng = random.Random(3)
    t = TallyPredictor()
    trusted = 0
    for i in range(400):
        if i > 0 and t.predict() is not None:
            trusted += 1
        t.observe(rng.choice(VOCAB))
    assert trusted / 400 < 0.05                    # noise must not be mistaken for habits


def test_reset_flushes_memory():
    t = TallyPredictor()
    for a in ["dodge"] * 10:
        t.observe(a)
    assert t.predict() is not None
    t.reset()
    assert t.predict() is None and t.mode() is None and not t.history


def test_lag_matrix_has_no_cross_run_leakage():
    rows = [("s:r1", 1, "block"), ("s:r1", 2, "dodge"), ("s:r2", 1, "light_attack"), ("s:r2", 2, "heavy_attack")]
    X, y = lag_matrix(group_runs(rows))
    assert y == ["dodge", "heavy_attack"]           # no dodge -> light_attack pair across runs
    assert X[0] == one_hot("block") and X[1] == one_hot("light_attack")


def test_baseline_matrix():
    a, p = baseline.predict("block")
    assert a in VOCAB and 0 < p <= 1
    assert abs(sum(baseline.distribution("dodge").values()) - 1) < 1e-9

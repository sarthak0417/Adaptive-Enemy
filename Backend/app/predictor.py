"""
Prediction selection & back-off (SRS 2.1 "Predictive Fallback & Back-off Strategy").

    1. Tier 2  - player's own decision tree exists AND this run has >= 2 actions  -> "sklearn"
    2. Tier 1  - in-run tally, bigram then unigram, each needs >= 3 observations  -> "tally"
    3. Global Tier 2 model (models/boss_model.onnx, trained offline)               -> "onnx_global"
    4. Global historical action mode (player's whole history + this run)          -> "mode"
    5. Tier 0 static matrix (no history at all)                                    -> "baseline"

"trusted" tells Unity whether the boss should actively counter the prediction:
true for Tier 2 - the player's own tree or the global boss_model.onnx - when its
confidence >= TIER2_MIN_CONFIDENCE, and for Tier 1 (the 3-repetition rule is built into its
threshold). "mode" and "baseline" are never trusted, so random noise is never mistaken
for a habit.
"""
import os

from . import baseline
from .train_model import OnnxTreeModel, MODELS_DIR, ort
from .vocab import FEATURE_ORDERS

# A tree prediction drives a boss counter only if that action follows at least half the time - the
# same bar the Tier 1 tally uses. (At 0.35 the first real playtest got 21 counters at 14 % accuracy.)
TIER2_MIN_CONFIDENCE = 0.5

# Global Tier 2 model: boss_model.onnx, trained offline by the AI/backend module (assumed correct).
GLOBAL_MODEL_PATH = os.environ.get("GLOBAL_MODEL", os.path.join(MODELS_DIR, "boss_model.onnx"))
# Its one-hot input column order is not documented: "srs" (default) or "alphabetical".
# On the first real playtest (90 action pairs) "srs" predicted 20.0 % vs 5.6 % for "alphabetical"
# (chance 12.5 %). Re-check with more data:  python scripts/check_boss_order.py
GLOBAL_FEATURE_ORDER = os.environ.get("BOSS_FEATURE_ORDER", "srs")
# Training is assumed correct, so a confident global prediction may drive a boss counter,
# exactly like a personal Tier 2 tree. Set TRUST_GLOBAL_MODEL=0 to make it advisory only.
TRUST_GLOBAL_MODEL = os.environ.get("TRUST_GLOBAL_MODEL", "1") != "0"

_global_model = None
_global_error = None


def global_model():
    global _global_model, _global_error
    if _global_model is None and _global_error is None:
        try:
            if ort is None:
                raise RuntimeError("onnxruntime not installed")
            if not os.path.exists(GLOBAL_MODEL_PATH):
                raise FileNotFoundError(GLOBAL_MODEL_PATH)
            if GLOBAL_FEATURE_ORDER not in FEATURE_ORDERS:
                raise ValueError(f"BOSS_FEATURE_ORDER must be one of {list(FEATURE_ORDERS)}")
            _global_model = OnnxTreeModel(GLOBAL_MODEL_PATH, FEATURE_ORDERS[GLOBAL_FEATURE_ORDER])
        except Exception as e:     # never fatal: the tiers above/below still work
            _global_error = str(e)
    return _global_model


def reload_global():
    """Forget the cached global model (e.g. after replacing the file)."""
    global _global_model, _global_error
    _global_model = None
    _global_error = None
    return global_model()


def predict(run, tier2_model, history_mode):
    """
    run          : RunState (has .tally with the in-run history)
    tier2_model  : Tier2Model or None
    history_mode : most frequent action in the player's stored history (or None)
    Returns a dict merged into the /action response.
    """
    hist = run.tally.history
    last = hist[-1] if hist else None

    # 1. Tier 2
    if tier2_model is not None and len(hist) >= 2:
        action, conf, engine = tier2_model.predict(last)
        return {"predicted_action": action, "source": "sklearn", "tier": 2, "engine": engine,
                "confidence": round(conf, 3), "trusted": conf >= TIER2_MIN_CONFIDENCE, "support": 0}

    # 2. Tier 1
    r = run.tally.predict()
    if r is not None:
        action, context, support, conf = r
        return {"predicted_action": action, "source": "tally", "tier": 1, "engine": context,
                "confidence": round(conf, 3), "trusted": True, "support": support}

    # 3. Global Tier 2 model trained offline (boss_model.onnx)
    gm = global_model()
    if gm is not None and last is not None:
        action, conf = gm.predict(last)
        return {"predicted_action": action, "source": "onnx_global", "tier": 2, "engine": "onnxruntime",
                "confidence": round(conf, 3),
                "trusted": TRUST_GLOBAL_MODEL and conf >= TIER2_MIN_CONFIDENCE, "support": 0}

    # 4. Global historical mode
    mode = run.tally.mode() or history_mode
    if mode is not None:
        return {"predicted_action": mode, "source": "mode", "tier": 1, "engine": "mode",
                "confidence": 0.0, "trusted": False, "support": 0}

    # 5. Tier 0
    action, conf = baseline.predict(last)
    return {"predicted_action": action, "source": "baseline", "tier": 0, "engine": "matrix",
            "confidence": round(conf, 3), "trusted": False, "support": 0}

"""
Tier 2 - Supervised Decision Tree (SRS 2.1) + ONNX export & parity check (SRS feature 18).

* DecisionTreeClassifier, max_depth = 4, trained on one-hot lag-1 features.
* Trained only when the player has >= 20 logged actions with >= 2 distinct classes.
* Exported with skl2onnx to FloatTensorType([None, 8]) - the same format as the
  original boss_model.onnx - and verified against onnxruntime
  (predictions must match scikit-learn for every possible input).
"""
import os
import time

import numpy as np

from .vocab import VOCAB, N_ACTIONS, one_hot

MIN_ACTIONS = 20
MIN_CLASSES = 2
MAX_DEPTH = 4
MODELS_DIR = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "models")

try:
    from sklearn.tree import DecisionTreeClassifier
except ImportError:          # the API still runs (Tier 1 / Tier 0 only)
    DecisionTreeClassifier = None

try:
    import onnxruntime as ort
except ImportError:
    ort = None


class OnnxTreeModel:
    """Runs an exported tree (e.g. global_model.onnx) with onnxruntime."""

    def __init__(self, path, feature_order=None):
        if ort is None:
            raise RuntimeError("onnxruntime not installed")
        self.path = path
        self.feature_order = feature_order or VOCAB
        self.sess = ort.InferenceSession(path, providers=["CPUExecutionProvider"])
        self.input_name = self.sess.get_inputs()[0].name

    def proba(self, prev_action):
        x = np.asarray([one_hot(prev_action, self.feature_order)], dtype=np.float32)
        label, probs = self.sess.run(None, {self.input_name: x})
        p = probs[0] if isinstance(probs, list) else {}
        return str(label[0]), {str(k): float(v) for k, v in dict(p).items()}

    def predict(self, prev_action):
        label, p = self.proba(prev_action)
        return label, p.get(label, 0.0)


class Tier2Model:
    def __init__(self, clf, n_samples, train_ms, onnx_model=None, onnx_parity=None):
        self.clf = clf
        self.n_samples = n_samples
        self.train_ms = train_ms
        self.onnx = onnx_model            # used for inference when the export passed parity
        self.onnx_parity = onnx_parity

    def predict(self, prev_action):
        if self.onnx is not None:
            label, conf = self.onnx.predict(prev_action)
            return label, conf, "onnxruntime"
        probs = self.clf.predict_proba(np.asarray([one_hot(prev_action)], dtype=np.float32))[0]
        i = int(np.argmax(probs))
        return str(self.clf.classes_[i]), float(probs[i]), "sklearn"


def can_train(n_actions, labels):
    return DecisionTreeClassifier is not None and n_actions >= MIN_ACTIONS and len(set(labels)) >= MIN_CLASSES


def train(X, y, n_actions, player_id=None, export_onnx=True):
    """
    n_actions: total actions the player has logged (SRS threshold: >= 20 with >= 2 classes).
    Returns a Tier2Model, or None if the data doesn't meet the thresholds.
    """
    if not can_train(n_actions, y) or len(X) < 2:
        return None
    t0 = time.perf_counter()
    Xa = np.asarray(X, dtype=np.float32)
    ya = np.asarray(y)

    clf = DecisionTreeClassifier(max_depth=MAX_DEPTH, random_state=0).fit(Xa, ya)
    train_ms = (time.perf_counter() - t0) * 1000

    onnx_model, parity = None, None
    if export_onnx and player_id is not None:
        onnx_model, parity = export_and_verify(clf, os.path.join(MODELS_DIR, f"player_{player_id}.onnx"))
    return Tier2Model(clf, len(Xa), train_ms, onnx_model, parity)


def export_and_verify(clf, path):
    """skl2onnx export + onnxruntime parity on all 8 one-hot inputs. Returns (OnnxTreeModel|None, parity)."""
    try:
        from skl2onnx import convert_sklearn
        from skl2onnx.common.data_types import FloatTensorType
    except ImportError:
        return None, None
    if ort is None:
        return None, None
    os.makedirs(os.path.dirname(path), exist_ok=True)
    onx = convert_sklearn(clf, initial_types=[("input", FloatTensorType([None, N_ACTIONS]))])
    with open(path, "wb") as f:
        f.write(onx.SerializeToString())
    model = OnnxTreeModel(path)
    grid = np.eye(N_ACTIONS, dtype=np.float32)
    sk = clf.predict(grid)
    ox = [model.predict(a)[0] for a in VOCAB]
    parity = bool(all(str(a) == b for a, b in zip(sk, ox)))
    return (model if parity else None), parity

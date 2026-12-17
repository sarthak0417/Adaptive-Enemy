"""
The fixed 8-action vocabulary (SRS 2.2), shared by Unity, the database and the models.

Order matters: the one-hot feature columns and the classifier's class order both use
this ALPHABETICAL order (scikit-learn sorts class labels alphabetically, and our
exported ONNX models list their classes in this order).
"""

VOCAB = [
    "block",
    "dodge",
    "heavy_attack",
    "light_attack",
    "move_back",
    "move_forward",
    "move_left",
    "move_right",
]
VOCAB_SET = frozenset(VOCAB)
INDEX = {a: i for i, a in enumerate(VOCAB)}
N_ACTIONS = len(VOCAB)


def is_valid(action: str) -> bool:
    return action in VOCAB_SET


def one_hot(action: str, order=None) -> list:
    """Lag-1 feature vector [x1..x8] in {0,1}^8 (SRS 2.2). `order` = column order (default VOCAB)."""
    order = order or VOCAB
    v = [0.0] * N_ACTIONS
    if action in order:
        v[order.index(action)] = 1.0
    return v


# The order the actions are listed in the SRS table (§2.2). boss_model.onnx was trained by the
# AI/backend module without a documented column order, so both candidates are supported:
#   "srs"          - the SRS table order (default: best fit on real playtest data)
#   "alphabetical" - what pandas.get_dummies / sklearn OneHotEncoder produce
SRS_ORDER = ["move_left", "move_right", "move_forward", "move_back",
             "light_attack", "heavy_attack", "block", "dodge"]
FEATURE_ORDERS = {"alphabetical": VOCAB, "srs": SRS_ORDER}

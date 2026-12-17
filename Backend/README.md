# Nexus Arena – Adaptive AI Backend

A Python (FastAPI) service on **your own PC** (`http://127.0.0.1:8000`, never the internet) that the Unity game
talks to when you fight the **Adaptive** enemy. It stores every player action, learns the player's habits and
predicts their next move so the boss can counter it. **Classic** matches never contact it.

If it isn't running the game still works: Unity uses the same habit rules locally (Tier 1, then Tier 0).

## Run

Windows: double-click **`start_backend.bat`**. The first run creates `.venv` and installs `requirements.txt` (needs
internet once). Leave the window open while playing. Interactive API page: http://127.0.0.1:8000/docs

## What the game sends, and when

| Game moment (Unity `AdaptivePredictor.cs`) | Request | Backend does | Game uses from the reply |
|---|---|---|---|
| Game start / every 8 s while offline | `GET /health` | – | is it up |
| Name typed on the main menu | `POST /login {username}` (1–24 chars) | find or create the player, train their tree if they have ≥ 20 stored actions | `session_id`, `model_ready`, `history_actions` (menu status) |
| Every player action in an Adaptive fight | `POST /action {session_id, action, distance}` | save it, update habits, predict the next action | `predicted_action`, `source`, `tier`, `engine`, `confidence`, `trusted`, `support`, `server_ms` |
| Player **wins** a match in arena 1–4 | `POST /level-complete {session_id, level}` | retrain the player's tree; habits from this run are **kept** | `model_ready` |
| Player **loses**, restarts or quits a match | `POST /new-run {session_id}` | habits from this run are **wiped** | `model_ready` |

**Actions** (8 tokens): `move_left`, `move_right`, `move_forward`, `move_back` (relative to the boss), `light_attack`,
`heavy_attack`, `block` (a parry is a timed block and is sent as `block`), `dodge`.

Errors: unknown action, bad name or a level other than 1–4 → 400; unknown session → 404 (the game logs in again);
anything unexpected → 500 JSON (the game switches to local AI).

## How a prediction is chosen (`app/predictor.py`)

| Order | Source | Used when | Boss counters it ("trusted")? |
|---|---|---|---|
| 1 | `sklearn`: the **player's own tree** (Tier 2) | player has ≥ 20 stored actions of ≥ 2 kinds, run has ≥ 2 actions | if confidence ≥ 0.5 |
| 2 | `tally`: **habit in this run** (Tier 1) | same follow-up happened ≥ 3 times and ≥ 50 % of the time | yes |
| 3 | `onnx_global`: **`boss_model.onnx`** (global Tier 2, trained offline) | player has no own tree yet | if confidence ≥ 0.5 |
| 4 | `mode`: player's most frequent action | nothing above applies | no |
| 5 | `baseline`: fixed table (Tier 0) | no actions yet | no |

**Why "≥ 0.5".** The bar is "this follows at least half the time", the same as the habit rule. At 0.35, the first
playtest produced 21 counters that were right only 14 % of the time.

## boss_model.onnx input order

The model reads the previous action as 8 on/off inputs, but the order wasn't documented. Both orders are supported
(`BOSS_FEATURE_ORDER` in `start_backend.bat`):

- **`srs` (default):** move_left, move_right, move_forward, move_back, light_attack, heavy_attack, block, dodge.
  Strongest rule: after **block → light_attack** (0.88).
- **`alphabetical`:** block, dodge, heavy_attack, light_attack, move_back, move_forward, move_left, move_right.

On the first real playtest (Sarthak, 90 action pairs) `srs` predicted **20.0 %** correctly and `alphabetical`
**5.6 %** (guessing = 12.5 %). That is a small sample: re-run `python scripts\check_boss_order.py` after more play.

## Where the data is

| Data | File |
|---|---|
| Players and every action (`players`, `player_actions` tables) | `nexus_arena.db`: open with *DB Browser for SQLite* |
| Each player's trained tree | `models/player_<id>.onnx` |
| Global model | `models/boss_model.onnx` |
| Per-round match stats incl. prediction accuracy (Unity) | `..\EvaluationLogs\session_*.csv` |

`player_actions.session_id` looks like `<session>:r2`. `r2` = the 2nd run in that session; runs are kept apart
when training.

## Files

| File | Role |
|---|---|
| `app/main.py` | the 5 endpoints |
| `app/database.py` | SQLite tables (SQLAlchemy; `DATABASE_URL` for PostgreSQL) |
| `app/vocab.py` | the 8 actions, one-hot encoding, both input orders |
| `app/tally.py` | Tier 1 habit counter |
| `app/train_model.py` | Tier 2 tree (depth 4), ONNX export + parity check, ONNX runner |
| `app/predictor.py` | picks the prediction (table above) |
| `app/baseline.py` | Tier 0 table |
| `app/feature_engineering.py` | training rows (previous → next action), per run |
| `app/synthetic.py` | simulated players for `evaluate.py` |

Tools (not used by the game):

- `scripts/check_boss_order.py`: which input order fits real play
- `scripts/verify_onnx.py`: shows what `boss_model.onnx` predicts, plus the export/parity check
- `scripts/evaluate.py`: accuracy on simulated players vs guessing and Tier 0
- `tests/`: `python -m pytest tests`

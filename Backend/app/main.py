"""
Nexus Arena telemetry & prediction service (SRS 3.2) - shaped to exactly what the Unity game does.

Run:  python run_server.py          (binds 127.0.0.1:8000 only - SRS S-03)
Docs: http://127.0.0.1:8000/docs    (interactive API documentation)

How the game uses it (Scripts/AI/AdaptivePredictor.cs) - ADAPTIVE enemy only, Classic sends nothing:
  GET  /health          game start, and every 8 s while offline      -> is the server up?
  POST /login           main menu name field (and on (re)connect)    -> player profile + session
  POST /action          every player action during a fight           -> predicted next action
  POST /level-complete  player wins a match in arena 1-4             -> Tier 2 retrained, run continues
  POST /new-run         player loses a match, or restarts / quits    -> in-run memory wiped
"""
import threading
import time
import uuid
from collections import Counter
from contextlib import asynccontextmanager

from fastapi import FastAPI, HTTPException, Request
from fastapi.middleware.cors import CORSMiddleware
from fastapi.responses import JSONResponse
from pydantic import BaseModel
from sqlalchemy import select

from . import predictor
from .database import Player, PlayerAction, SessionLocal, init_db
from .feature_engineering import group_runs, lag_matrix
from .tally import TallyPredictor
from .train_model import train, DecisionTreeClassifier, MIN_ACTIONS
from .vocab import VOCAB, is_valid

# The game's arenas = the levels sent to /level-complete (GameManager.arenaNames, level = index + 1).
ARENAS = {1: "North Arena", 2: "East Arena", 3: "South Arena", 4: "West Arena"}
MAX_USERNAME = 24            # the main-menu name field's character limit

@asynccontextmanager
async def lifespan(app):
    """Runs once when the server starts: create tables, load boss_model.onnx."""
    init_db()
    predictor.reload_global()
    yield


app = FastAPI(title="Nexus Arena Adaptive AI", version="1.1", lifespan=lifespan,
              description="Telemetry and next-action prediction for the Adaptive enemy.")
app.add_middleware(
    CORSMiddleware,
    allow_origin_regex=r"https?://(localhost|127\.0\.0\.1)(:\d+)?",
    allow_methods=["GET", "POST"],
    allow_headers=["*"],
)

_lock = threading.Lock()


class RunState:
    """In-memory state of the logged-in game session (single local client)."""

    def __init__(self, player_id, base_id, history_counts):
        self.player_id = player_id
        self.base_id = base_id
        self.run = 1
        self.seq = 0
        self.tally = TallyPredictor(min_count=3)
        self.history_counts = history_counts      # all-time action counts for this player

    @property
    def db_session_id(self):
        return f"{self.base_id}:r{self.run}"


SESSIONS = {}      # session id -> RunState
MODELS = {}        # player_id -> personal Tier 2 model


# ----------------------------------------------------------------- request / response shapes
class LoginIn(BaseModel):
    username: str


class LoginOut(BaseModel):
    player_id: int
    session_id: str
    model_ready: bool          # player already has a personal Tier 2 tree
    history_actions: int       # actions stored for this player (shown in the main-menu status)


class ActionIn(BaseModel):
    session_id: str
    action: str                # one of the 8 tokens
    distance: float = 0.0      # player-boss distance (m)


class ActionOut(BaseModel):
    predicted_action: str      # the player's predicted NEXT action
    source: str                # sklearn | tally | onnx_global | mode | baseline
    tier: int                  # 2 / 1 / 0
    engine: str                # onnxruntime | sklearn | bigram | unigram | mode | matrix
    confidence: float
    trusted: bool              # true -> the boss counters this prediction
    support: int               # Tier 1: how many times the habit happened
    actions_logged: int        # actions in the current run
    server_ms: float


class LevelIn(BaseModel):
    session_id: str
    level: int                 # arena number 1-4


class LevelOut(BaseModel):
    level_completed: int
    arena: str
    model_ready: bool


class RunIn(BaseModel):
    session_id: str


class RunOut(BaseModel):
    run: int
    tally_reset: bool
    model_ready: bool


class HealthOut(BaseModel):
    status: str
    tier2_training: bool       # scikit-learn available
    global_model: bool         # boss_model.onnx loaded
    global_feature_order: str


# ----------------------------------------------------------------- helpers
def _get_run(session_id: str) -> RunState:
    run = SESSIONS.get(session_id)
    if run is None:
        # The game logs in again automatically when it gets a 404 (e.g. after a server restart).
        raise HTTPException(status_code=404, detail="Unknown session_id. Call /login first.")
    return run


def _load_history(db, player_id):
    rows = db.execute(
        select(PlayerAction.session_id, PlayerAction.seq_num, PlayerAction.action)
        .where(PlayerAction.player_id == player_id)
    ).all()
    return [tuple(r) for r in rows]


def _retrain(db, player_id):
    """Train the player's personal Tier 2 tree from all stored runs (>= 20 actions, >= 2 kinds)."""
    rows = _load_history(db, player_id)
    X, y = lag_matrix(group_runs(rows))
    model = train(X, y, n_actions=len(rows), player_id=player_id)
    if model is not None:
        MODELS[player_id] = model
    return model


@app.exception_handler(Exception)
async def _unhandled(request: Request, exc: Exception):
    # Never crash: unexpected errors become a 500 JSON answer (the game then uses its local AI).
    return JSONResponse(status_code=500, content={"detail": f"Internal error: {type(exc).__name__}: {exc}"})


# ----------------------------------------------------------------- endpoints
@app.get("/health", response_model=HealthOut)
def health():
    return HealthOut(status="ok",
                     tier2_training=DecisionTreeClassifier is not None,
                     global_model=predictor.global_model() is not None,
                     global_feature_order=predictor.GLOBAL_FEATURE_ORDER)


@app.post("/login", response_model=LoginOut)
def login(body: LoginIn):
    username = body.username.strip()
    if not (1 <= len(username) <= MAX_USERNAME):
        raise HTTPException(status_code=400, detail=f"username must be 1-{MAX_USERNAME} characters")

    with _lock, SessionLocal() as db:
        player = db.execute(select(Player).where(Player.username == username)).scalar_one_or_none()
        if player is None:
            player = Player(username=username)
            db.add(player)
            db.commit()
            db.refresh(player)

        rows = _load_history(db, player.player_id)
        model = MODELS.get(player.player_id)
        if model is None and len(rows) >= MIN_ACTIONS:
            model = _retrain(db, player.player_id)       # returning player: train from stored history

        session_id = uuid.uuid4().hex
        SESSIONS[session_id] = RunState(player.player_id, session_id, Counter(a for _, _, a in rows))

    return LoginOut(player_id=player.player_id, session_id=session_id,
                    model_ready=model is not None, history_actions=len(rows))


@app.post("/action", response_model=ActionOut)
def action(body: ActionIn):
    t0 = time.perf_counter()
    if not is_valid(body.action):
        raise HTTPException(status_code=400, detail=f"Unknown action '{body.action}'. Allowed: {VOCAB}")

    with _lock:
        run = _get_run(body.session_id)
        run.seq += 1
        with SessionLocal() as db:
            db.add(PlayerAction(player_id=run.player_id, session_id=run.db_session_id, seq_num=run.seq,
                                action=body.action, distance=float(body.distance)))
            db.commit()

        run.tally.observe(body.action)
        run.history_counts[body.action] += 1
        history_mode = run.history_counts.most_common(1)[0][0]
        result = predictor.predict(run, MODELS.get(run.player_id), history_mode)

    return ActionOut(**result, actions_logged=run.seq,
                     server_ms=round((time.perf_counter() - t0) * 1000, 2))


@app.post("/level-complete", response_model=LevelOut)
def level_complete(body: LevelIn):
    if body.level not in ARENAS:
        raise HTTPException(status_code=400, detail=f"level must be an arena number {list(ARENAS)}")
    with _lock:
        run = _get_run(body.session_id)
        with SessionLocal() as db:
            model = _retrain(db, run.player_id) or MODELS.get(run.player_id)   # Tier 1 kept: run continues
    return LevelOut(level_completed=body.level, arena=ARENAS[body.level], model_ready=model is not None)


@app.post("/new-run", response_model=RunOut)
def new_run(body: RunIn):
    with _lock:
        run = _get_run(body.session_id)
        run.run += 1
        run.seq = 0
        run.tally.reset()                                # in-run memory wiped (lost / restarted match)
        ready = run.player_id in MODELS
    return RunOut(run=run.run, tally_reset=True, model_ready=ready)

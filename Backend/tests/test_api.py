"""API tests mirroring SRS 5.2 scenarios 11-18.  Run: python -m pytest tests"""
import os
import sys
import tempfile

import pytest

sys.path.insert(0, os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
_db = os.path.join(tempfile.mkdtemp(), "test.db").replace("\\", "/")
os.environ["DATABASE_URL"] = "sqlite:///" + _db           # never touch the real database

fastapi = pytest.importorskip("fastapi")
from fastapi.testclient import TestClient                # noqa: E402
from app.main import app                                  # noqa: E402


@pytest.fixture(scope="module")
def client():
    with TestClient(app) as c:
        yield c


def test_11_health(client):
    h = client.get("/health").json()
    assert h["status"] == "ok" and "global_model" in h


def test_login_name_limit(client):
    assert client.post("/login", json={"username": "x" * 25}).status_code == 400   # menu field allows 24
    assert client.post("/login", json={"username": "   "}).status_code == 400


def test_12_login_creates_session(client):
    a = client.post("/login", json={"username": "tester"}).json()
    b = client.post("/login", json={"username": "tester"}).json()
    assert a["player_id"] == b["player_id"] and a["session_id"] != b["session_id"]


def test_13_action_logging_and_validation(client):
    sid = client.post("/login", json={"username": "logger"}).json()["session_id"]
    r = client.post("/action", json={"session_id": sid, "action": "dodge", "distance": 2.5})
    assert r.status_code == 200 and r.json()["actions_logged"] == 1
    assert client.post("/action", json={"session_id": sid, "action": "fly"}).status_code == 400
    assert client.post("/action", json={"session_id": "nope", "action": "dodge"}).status_code == 404


def test_14_tally_learns_combo(client):
    sid = client.post("/login", json={"username": "combo"}).json()["session_id"]
    last = None
    for _ in range(4):
        for a in ["move_left", "move_right", "light_attack"]:
            last = client.post("/action", json={"session_id": sid, "action": a}).json()
    # After "... move_right" the habit says light_attack next.
    client.post("/action", json={"session_id": sid, "action": "move_left"})
    r = client.post("/action", json={"session_id": sid, "action": "move_right"}).json()
    assert r["predicted_action"] == "light_attack" and r["source"] == "tally" and r["trusted"]


def test_16_17_level_complete_and_new_run(client):
    sid = client.post("/login", json={"username": "runner"}).json()["session_id"]
    for a in ["block", "light_attack"] * 12:
        client.post("/action", json={"session_id": sid, "action": a})
    lc = client.post("/level-complete", json={"session_id": sid, "level": 1}).json()
    assert lc["level_completed"] == 1 and lc["arena"] == "North Arena"
    # The game only has arenas 1-4.
    assert client.post("/level-complete", json={"session_id": sid, "level": 5}).status_code == 400
    nr = client.post("/new-run", json={"session_id": sid}).json()
    assert nr["run"] == 2 and nr["tally_reset"] is True
    r = client.post("/action", json={"session_id": sid, "action": "dodge"}).json()
    assert r["actions_logged"] == 1                        # sequence restarts in the new run


def test_18_history_survives_relogin(client):
    sid = client.post("/login", json={"username": "persist"}).json()["session_id"]
    for a in ["dodge", "heavy_attack"] * 11:
        client.post("/action", json={"session_id": sid, "action": a})
    again = client.post("/login", json={"username": "persist"}).json()
    assert again["history_actions"] == 22

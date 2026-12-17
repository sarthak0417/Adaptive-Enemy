# Adaptive Enemy — Nexus Arena

A third-person 1v1 sword-fighting game made in Unity. The enemy learns how you fight and adjusts to it. It tracks your
attacks, blocks, dodges and movement, predicts what you will do next, and counters patterns you repeat. A local Python
(FastAPI) backend stores each player's actions and trains a small model for each player.

Major Project — Graphic Era.

## Features

- **Adaptive boss.** Each player action becomes one of 8 tokens (`move_left`, `move_right`, `move_forward`, `move_back`,
  `light_attack`, `heavy_attack`, `block`, `dodge`). The game predicts the next one and, when the prediction is
  trusted, picks a counter: arc sweep, frontal thrust, lunge, parry and riposte, sidestep and punish, guard break, or a
  delayed tracking swing.
- **Prediction tiers.** These are tried in order:
  1. Tier 2: the player's own decision tree (depth 4), trained once they have 20 or more stored actions and exported to ONNX.
  2. Tier 1: habits from the current run (the same follow-up seen at least 3 times and at least 50 % of the time).
  3. Global model: `boss_model.onnx`, used until the player has a tree of their own.
  4. The player's most frequent action, then a fixed Tier 0 table.
- **Works offline.** If the backend is not running, Unity falls back to its own Tier 1 and Tier 0 logic (`LocalTally`).
- **Memory across matches.** Winning an arena keeps what the boss learned about you. Losing, restarting or quitting resets that run.
- **Classic mode as a baseline.** The same moves and damage with adaptation turned off, used for evaluation.
  An optional blind-label mode shows the two opponents as Opponent A / B.
- **Combat.** Light and heavy attacks, blocking with guard break, timed parry (stuns the boss), dodge with
  invulnerability frames, and hit timing synced to the animation impact frames.
- **Presentation.** The Nexus Arena map with 4 arenas (North, East, South, West), 1/3/5/7-round matches, procedural music
  and combat sound, a dusk sky, and a full menu, HUD and pause UI.
- **Evaluation logging.** One CSV row per round in `EvaluationLogs/`: damage, action counts, detected play style,
  counters, and prediction accuracy (all predictions and trusted ones).

## Repository layout

```
Assets/
  Scripts/            gameplay (player, enemy, combat, health, game manager, UI, logger)
  Scripts/AI/         PlayerTelemetry, AdaptivePredictor, LocalTally, ActionVocab, DiagnosticOverlay
  Scripts/Audio/      procedural music and combat sound
  Editor/             import fixers, arena setup, localhost HTTP setting
  Animations/         player and enemy models + animation clips
  Arena/              Nexus Arena model, materials, textures
  Scenes/SampleScene.unity
Backend/              FastAPI service + ML (see Backend/README.md)
EvaluationLogs/       per-round match CSVs from playtests
DEVLOG.md             development log
```

## Requirements

- Unity **6000.5.5f1** (Unity 6, URP)
- Python **3.10+** (for the backend; optional)
- Windows (the backend start script is a `.bat`; the Python code itself is cross-platform)

## Running it

1. **Backend (optional, for the Adaptive mode with per-player models).** Double-click `Backend/start_backend.bat`.
   The first run creates `.venv` and installs `requirements.txt`, which needs internet once. Leave the window open.
   The API docs are at http://127.0.0.1:8000/docs. The server listens on localhost only.
2. **Game.** Open the project folder in Unity Hub and open `Assets/Scenes/SampleScene.unity`, then press Play.
3. On the main menu, type a player name, choose **PLAY**, then pick the rounds, arena and enemy (Adaptive or Classic).

## Controls

| Key | Action |
|---|---|
| W A S D | move |
| Mouse | look around |
| Left click | light attack |
| Right click | heavy attack |
| Hold E | block (tap just before a hit to parry) |
| Space | dodge (hold a direction) |
| M | music on/off |
| F1 | AI diagnostics overlay |
| Tab | AI detail panel |
| Esc | pause |

## Backend tests and evaluation

```
cd Backend
.venv\Scripts\activate
python -m pytest tests
python scripts\evaluate.py           # accuracy on simulated players vs chance and Tier 0
python scripts\check_boss_order.py   # which input order fits boss_model.onnx on real play
```

## Results so far

The first real playtest had one player, 3 runs and 90 action pairs. Next-action accuracy was:

| Predictor | Accuracy |
|---|---|
| Random guess (8 actions) | 12.5 % |
| `boss_model.onnx` (srs input order) | 20.0 % |
| Tier 1 habits | 22.2 % |
| Tier 0 table | 23.3 % |

This sample is too small to draw conclusions from. More playtests comparing Adaptive and Classic opponents (logged in
`EvaluationLogs/`) are needed to measure the effect properly.

## Known limitations

- 24 arena textures came from an external asset folder that is not in this repo. Those objects use stand-in materials.
- Blender procedural materials (lava, crystal) do not survive FBX export and were recreated as approximations in Unity.
- The input feature order of `boss_model.onnx` was not documented. It is configurable with `BOSS_FEATURE_ORDER`
  (`srs` by default).

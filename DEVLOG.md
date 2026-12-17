# Adaptive AI Enemy — Development Log

## 2026-12-05 — Game update (Claude)

**Backup:** `..\_Backups\2026-12-05_before_game_update\` (scripts, scene, controllers,
settings before this update; `original_before_claude_fixes\` = scripts as in the zips).
Full project backups: `..\Adaptive Enemy.zip` and `Adaptive_AI_Enemy_Unity_Project.zip.zip`.
GitHub repo only has the Aug 26 initial commit — local folder is the source of truth.

### Done
- **Adaptive AI** (`AdaptiveBrain.cs`, `EnemyCombat.cs`): replaces the fixed 60/25/15 random
  choice. Tracks player actions (normal/heavy/block/dodge) and how the player defends against
  enemy attacks (blocked/dodged/hit), with decaying memory. Enemy counters:
  aggressive → blocks more (reactive + proactive); blocker → guard-break heavies;
  dodger → waits out the dodge then punishes; gets hit → keeps pressing.
  Learning persists across rounds of a match (reset on new match; toggle on GameManager).
- **Enemy movement in its area** (`EnemyController.cs`): approaches the player only while the
  player is inside the AwarenessArea, clamped inside the area; walks home when the player
  leaves. AwarenessArea is detached from the enemy at runtime so the area stays fixed.
- **Hit timing**: damage lands after a wind-up delay (tunable in Inspector) instead of instantly.
  Dodge = invulnerable. Blocked heavy attacks deal 60% (guard break), blocked normal 30%.
- **Game loop & UI** (`GameManager.cs`, `GameUI.cs`): main menu, countdown, best of 3,
  match-end screen, pause (Esc), HP bars with damage trail, round/score, popups,
  AI status line + Tab detail panel. Old TMP texts hidden (not deleted).
- **Animation fixes**: player `Dodge` trigger played Block (wrong Any State transition) — now
  Any State → Block uses the `Block` bool. Smoother Idle/Walk blend. Enemy got a Walk state
  (reuses player Walk clip, humanoid retarget) + `Speed` parameter. Player auto-faces enemy on attack.
- **Physics**: enemy Rigidbody kinematic at runtime; player velocity cleared each physics step;
  player clamped to Arena Floor.
- Health: no damage after death; initialised in Awake.

### Status (2026-12-05, later)
- Library folder rebuilt (old cache caused Safe Mode / package compile errors). Project now compiles with 0 errors.
- Gameplay not yet play-tested; user will share screenshots of the target look/behaviour.
- New clean rebuild "Adaptive Duel" prepared in `..\AdaptiveDuel_GameFiles\` (not yet installed; on hold).
- Unity Version Control still linked only to the OneDrive copy — new workspace needed.

### UI redesign (approved via 2D previews)
- Backup: `..\_Backups\2026-12-05_before_ui_redesign\`
- Main menu: PLAY / INSTRUCTIONS / QUIT. Instructions: 2 columns (Controls, Rules), BACK or Esc.
- HUD: symmetrical player/enemy bars with "HP / max", centre round + score + 3 round pips + pause button, AI line under enemy bar.
- Pause (Esc): RESUME / RESTART / INSTRUCTIONS (instructions return to the pause menu). Esc ignored on round result / match end.
- Match end: VICTORY/DEFEAT, score, player style + enemy adaptation, PLAY AGAIN / MAIN MENU.
- Typography: Cinzel (titles, letter-spaced) + Inter (body), loaded from `Assets/Resources/Fonts`; falls back to the TMP default font if missing.

### 2026-12-06 — Model, animation, spawn fixes (backup: `..\_Backups\2026-12-06_before_anim_fix\`)
- Player looked white: textures were embedded in the FBX and never extracted. `Assets/Editor/CharacterImportFixer.cs`
  extracts them to `Animations/<Player|Enemy>/Textures`, marks *_normal as Normal Maps (auto-runs once; menu: Adaptive Enemy > Fix Character Import).
- Animation drift/snap: no clip had root motion baked. Fixer sets Bake Into Pose (rotation, Y, XZ, based on Original) on every clip; Idle/Walk loop, others don't.
- Hit timing: Heavy Attack clip is 105 frames (~3.5 s) but damage landed at 0.55 s. Now `AnimSync` waits for the real animation progress
  (impact point 0.45 light / 0.5–0.55 heavy, recovery 0.85). Enemy stays put until its swing finishes. Reactive block lasts the whole player swing.
- Heavy Attack state speed 1.5 → 2 (both). Walk state speed now follows move speed (`MoveAnimSpeed`, tune with `walkAnimReferenceSpeed`).
- Spawns: GameManager places player (0,1,-6) and enemy guard post (0,1,4) facing each other; player starts outside the enemy area. Editable, gizmos in Scene view.
- Pause menu: added QUIT (Resume / Restart / Instructions / Quit).

### 2026-12-06 — HUD contrast + speed
- HUD text was unreadable on the light floor. Every HUD group now sits on a dark translucent plate with a colour-coded
  accent strip (green player / red enemy / gold shared). Secondary text uses Soft (#C9C2B4) instead of Muted on plates.
  Big messages and popups have a dark outline. Controls hint on its own plate. Health bars thicker; turn amber below 30%.
- Floor tinted dark warm stone at runtime (MaterialPropertyBlock; default material untouched) for figure/ground contrast.
- Movement: player 5 → 3.2 m/s (scene + default), enemy 2.8 → 2.3 m/s.

### 2026-12-06 — Nexus Arena (Blender) import pipeline
- Source: `..\Nexus_Arena.blend` (Blender 5.0.1, zstd-compressed, 174 objects, 99 materials, 359 textures; arena centred at
  Blender (0.14, 59.19), gates ~11 m from centre, ground plane ~54 m). Needs FBX export from Blender (no Blender available to Claude).
- `Assets/Editor/ArenaSetup.cs` (menu Adaptive Enemy > Set Up Arena): colliders on, cameras/lights off, textures extracted + normal maps,
  arena placed in SampleScene centred on CenterPlatform with floor at y=0, old floor hidden, free spawn spots written to GameManager.
- `GroundFollower.cs` (added at runtime to player + enemy): follows platforms/steps (max step 0.6 m), blocks walls/pillars/ledges.
- Known limitation: Blender procedural/node-only materials (lava, crystal, procedural stone) don't survive FBX; recreate in Unity if needed.

### Pending
- Import the Blender model (waiting for file).
- Tune hit delays to the real impact frame of each attack animation.
- Not verified in Editor yet (no compiler available to Claude) — check Console after recompiling.

### Unused
- `EnemyChase.cs` (not attached; would chase outside the area — kept for history).

### 2026-12-06 — Arena FBX received
- `Assets/Arena/Nexus_Arena.fbx` (9.6 MB, exported without embedded textures). Extracted the textures packed inside the .blend
  and copied the 42 the FBX uses (51 MB) to `Assets/Arena/Textures` (displacement/height/EXR skipped).
- 24 textures referenced from `Adaptive_Enemy\ASSESTS\ModularStoneCastle\...` (barrels, fire pit, rope, Dark Crag Stone, some shields)
  were external files, not packed, and that folder is not present — those objects will be untextured until the files are supplied.

### 2026-12-06 — Evaluation, sound, arena materials (backup: `..\_Backups\2026-12-06_before_eval\`)
- Arena auto-setup ran in Unity: player spawn (0,1,-9), enemy spawn (0,1.38,2.75). 20 arena materials remapped to Unity URP
  materials (stand-ins from available textures for the 24 missing files; emissive lava / crystal / glow). All .blend textures
  backed up to `..\Nexus_Arena_Textures_Backup\` (315 files).
- Evaluation: main menu PLAY (adaptive) / PLAY CLASSIC (baseline: adaptation strength 0, same moves/damage). Optional blind
  labels (Opponent A = Adaptive, B = Classic) on GameManager. `MatchLogger` writes one CSV row per round to `EvaluationLogs/`
  (mode, winner, duration, damage, HP left, player + enemy action counts, defence outcomes, detected style, enemy counter).
- Sound: procedural `Sfx` (swings, hits, block, guard break, dodge, countdown, bell, win/lose, button clicks).

### 2026-12-06 — 4 arenas + rounds (backup: `..\_Backups\2026-12-06_before_arenas\`)
- Main menu: PLAY / INSTRUCTIONS / QUIT. PLAY opens Match Setup: rounds 1/3/5/7 (first to majority), arena North/East/South/West,
  enemy Adaptive/Classic (kept for evaluation; blind labels supported), BACK / START. Esc closes setup.
- Arenas = the 4 pits of the Nexus map (inside the blue rings). GameManager: arenaDistance 13 m, arenaRadius 7 m (before scale),
  mapScale 2. Enemy spawns at the pit centre, player on the inner side (0.75 × radius), both nudged to free ground; player clamped
  to the chosen arena. Map scaled ×2 by ArenaSetup (auto, about the world origin so the floor stays at y = 0).
- HUD: "ROUND n / N" with N pips. Match end: PLAY AGAIN / CHANGE ARENA / MAIN MENU.
- Fix: player spawned in the gate corridor outside the arena. Spawns now inside each arena's round interior
  (arenaInteriorRadius 4.6 m before scale; player 0.55 R on the gate side, enemy 0.15 R past centre); player clamped to R - 0.8 m.
  Map scale 2 → 2.6 (ArenaSetup.MapScale; GameManager reads the real scale from the arena object at runtime).
- Measured the real layout from the FBX: each arena = SidePlatform.00x, a round room 10 m across (wall 2.33 m high) centred
  14.5 m from the map centre; its doorway (Pillar + glowing Plane portal) is in the wall facing the centre, 4.8 m from the arena
  centre. The old estimate put the player spawn in that doorway. GameManager now measures each arena's centre/radius from the
  SidePlatform renderers at runtime (N/E/S/W by angle) and spawns inside; numbers are only a fallback.
- Rounds fix confirmed (Round 1 / 1). Camera now has wall collision (CameraFollow).

### 2026-12-06 — Music/audio, sky, dodge fix (backup: `..\_Backups\2026-12-06_before_audio_sky_dodge\`)
- **Audio** (`Scripts/Audio/`): `GameAudio` (added by GameManager) — procedural music generated off the main thread
  (`MusicSynth`): menu theme (72 BPM), battle theme (112 BPM, taiko/bass/strings/harp), victory + defeat stings,
  arena ambience (wind, rumble, lava crackle). Music follows game state, crossfades, ducks on pause/between rounds,
  M toggles music (saved). Hurt grunts (player/enemy, heavier on heavy hits), death cry + body fall.
  `Footsteps` (3D, distance-based, 4 variations) on player and enemy. Existing `Sfx.cs` combat sounds unchanged.
  Own files override: `Assets/Resources/Audio/Music_Menu|Music_Combat|Music_Victory|Music_Defeat|Ambience`.
- **Sky** (`SkyAtmosphere.cs` + `Resources/Sky/NexusSky.shader`): dusk skybox (gradient, sun at the directional
  light, stars, moving clouds), trilight ambient, exp² fog 0.012, sun linked + slightly warmed. Runtime only;
  scene lighting settings untouched. Toggle: GameManager > Apply Sky Atmosphere.
- **Dodge fix.** Cause: Dodge clip (80 frames) is a ~2.2 m *backward* hop with XZ baked into the pose, so the body
  drifted 2.2 m away from the character and snapped back; the script also slid the character 3 m in 0.35 s in any
  direction (often opposite to the animation) while the clip ran ~1.8 s, so the player could walk mid-roll.
  Now: Dodge.fbx XZ not baked (plays in place; CharacterImportFixer updated so it stays that way); PlayerController
  moves along the clip's own measured travel curve, synced to the Dodge state's progress, turns its back to the
  dodge direction, i-frames until 0.62 of the clip, locked until 0.80 (`IsBusyDodging`; PlayerCombat uses it).
  Animator: Dodge speed 1.5 → 2.2, enters at 0.15 (skips wind-up), Dodge → Idle exit 0.95 → 0.8, blend 0.2 s.
  `dodgeDistance/dodgeDuration` replaced by `dodgeTravelDistance` (2.3 m) etc.
- Not verified in the Editor yet (no compiler available to Claude) — check Console and play-test.

### 2026-12-06 — Weapon sounds redone, footsteps removed
- New `CombatAudio` + `AttackSynth` (Scripts/Audio) replace the Sfx swing/hit/block sounds in combat
  (Sfx.cs kept for dodge, bell, countdown, win/lose, UI clicks).
  - Player (one-handed sword): quick bright whooshes. Enemy (two-handed sword): slower, deeper whooshes with low
    "vwoom" + flutter. Whooshes are timed by `CombatAudio.SwingOnCue` so their loudest point lands on the impact
    frame (was: played on button press, ~0.4–0.9 s early); silent if the swing is interrupted.
  - Impacts: crack + blade slice + body thump (+ crunch on heavy); enemy hits on the player are heavier.
    Blocks: steel clash (inharmonic ringing + scrape); guard break: lower, longer clash + thump.
  - 3 variations per sound, never the same twice in a row, ±5% pitch. Built once at game start (Prewarm).
- Footsteps removed (Footsteps.cs deleted, GameAudio no longer adds them).

### 2026-12-07 — SRS adaptive AI pipeline (backup: `..\_Backups\2026-12-07_before_srs_ai\`)
- **Backend** (`..\Backend\`, new): FastAPI on 127.0.0.1:8000 — /health, /login, /action, /level-complete, /new-run (+ /debug).
  SQLAlchemy `players` / `player_actions` (SQLite; DATABASE_URL for Postgres). Tier 0 matrix, Tier 1 tally
  (bigram→unigram, trusted when the same continuation happened ≥3× and ≥50 % of the context — plain "context ≥3" trusted
  random play 73 % of the time, now ~4 %), Tier 2 DecisionTree depth 4 (≥20 actions, ≥2 classes) with skl2onnx export +
  onnxruntime parity. Provided `boss_model.onnx` = global fallback model (feature order assumed alphabetical — confirm).
  `scripts/evaluate.py` (synthetic personas vs chance/Tier 0), `scripts/verify_onnx.py`, `tests/` (pytest).
  Core logic tested here; FastAPI/sklearn parts untested (packages not available to Claude) — run `pytest`.
- **Unity** (`Scripts/AI/`): `PlayerTelemetry` (8 tokens; moves relative to the boss, emitted on direction change),
  `AdaptivePredictor` (async UnityWebRequest, one request in flight, offline fallback LocalTally/Tier 0, reconnect 8 s,
  win = level-complete, loss/abandon = new-run, accuracy scoring), `LocalTally`, `ActionVocab` + `Tier0Baseline`,
  `DiagnosticOverlay` (F1). Editor `AllowLocalHttp` enables HTTP for localhost.
- **Boss counters** (`EnemyCombat.TryCounterPrediction`): only for TRUSTED predictions, adaptive mode only; SRS table —
  arc sweeps (aim lead), frontal thrust, lunge (≤2.5 m, stays in area), parry & riposte, sidestep & punish, guard-break,
  delayed tracking swing. Otherwise the existing AdaptiveBrain behaviour runs unchanged. `EnemyController`: Shift / AimOffset / ForcedMoveAnim.
- **Parry**: block started ≤0.25 s before the hit → no damage, boss staggered 1.1 s (`Health.OnParried`, `EnemyCombat.Stagger`).
- **Stamina** (`Stamina.cs`): light 10 / heavy 22 / dodge 20, block drain 0.8×damage, regen 24/s after 0.6 s; HUD bar. Toggle on GameManager.
- **UI**: name field + AI status on main menu, stamina bar, parry / no-stamina popups, match-end prediction accuracy, instructions updated.
- **Logging**: CSV gains p_parries, e_counters, e_staggered, ai_online, pred_scored/correct/accuracy, trusted_*, main_source, run, levels_cleared.
- Docs: `..\SRS_Implementation_Guide.md` (requirement map, demo script, SRS mismatches), `..\Backend\README.md`.
- Not yet compiled in Unity at time of writing — check Console.

### 2026-12-07 — Stamina removed; AI only in Adaptive mode
- Stamina removed completely (Stamina.cs deleted; HUD bar, costs, popups and hooks reverted).
- Classic enemy = plain game for testing mechanics: no telemetry/backend calls, no predictions or counters, no run/level
  updates, Tab AI panel and match-end AI text hidden, F1 overlay says AI is off. Parry works in both modes.

### 2026-12-07 — Own global model replaces boss_model.onnx
- boss_model.onnx has no training script / unknown input order -> not used (kept in Backend/models for reference).
- Backend builds `models/global_model.onnx` itself (`app/global_model.py`): all players' runs + fixed synthetic seed
  (`app/synthetic.py`), alphabetical one-hot inputs (written into ONNX metadata + global_model.json), depth-4 tree,
  skl2onnx export + onnxruntime parity. Built automatically on first server start; rebuild with
  `scripts/train_global_model.py`. Still fallback-only (never trusted). Overlay label updated.

### 2026-12-07 — Back to boss_model.onnx (training assumed correct)
- boss_model.onnx is again the global Tier 2 model (source "onnx_global"), used until a player has a personal tree; trusted
  when confidence >= 0.35, so the boss can counter it (TRUST_GLOBAL_MODEL=0 to disable).
- Input order undocumented -> configurable BOSS_FEATURE_ORDER = alphabetical (default) | srs (start_backend.bat).
  `scripts/check_boss_order.py` replays real DB transitions under both orders and reports the better fit.
  `verify_onnx.py` prints the model under both orders. Own global_model.py kept as an optional, unused alternative.

### 2026-12-07 — Backend trimmed to what the game uses + first real data
- First real playtest found in nexus_arena.db (player Sarthak, 3 runs, 93 actions, all 8 tokens; player_2.onnx trained):
  pipeline works end to end. On 90 pairs: boss_model.onnx srs order 20.0 % vs alphabetical 5.6 % (chance 12.5 %),
  Tier 0 23.3 %, Tier 1 22.2 %. Match CSV: 21 counters at 14 % accuracy with trust bar 0.35.
- Changes: BOSS_FEATURE_ORDER default -> srs; Tier 2 / global trust bar 0.35 -> 0.5 (same "at least half" rule as Tier 1).
- API reshaped to the game: typed responses (only fields Unity reads + SRS contract fields), username 1-24 (menu limit),
  level must be arena 1-4 (reply includes arena name), /debug removed, server-side accuracy scoring removed,
  optional global_model.py / train_global_model.py removed, tally.snapshot and Tier2 hold-out/info removed.
  Unity PredictionResult: run / online_accuracy fields removed; name limit 24. README rewritten; tests updated.

using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Game flow: Main Menu -> Countdown -> Fight -> Round Over -> ... -> Match Over.
/// Best-of-N rounds. Builds its own clean UI at runtime (see GameUI.cs).
/// </summary>
public class GameManager : MonoBehaviour
{
    public enum State { MainMenu, Countdown, Fighting, RoundOver, MatchOver }

    public static GameManager Instance { get; private set; }

    /// <summary>True when gameplay input/AI should run. Also true if there is
    /// no GameManager in the scene, so scripts still work on their own.</summary>
    public static bool IsFighting =>
        Instance == null || (Instance.state == State.Fighting && !Instance.paused);

    public Health playerHealth;
    public Health enemyHealth;

    public Transform player;
    public Transform enemy;

    [Header("Old UI texts (hidden; replaced by GameUI)")]
    public TMP_Text playerHealthText;
    public TMP_Text enemyHealthText;
    public TMP_Text roundText;
    public TMP_Text resultText;

    [Header("Match")]
    [Tooltip("Rounds needed to win the match (2 = best of 3).")]
    public int roundsToWin = 2;
    public const int MaxRounds = 7;
    int totalRounds = 3;
    /// <summary>Rounds in this match (1, 3, 5 or 7).</summary>
    public int TotalRounds => totalRounds;

    [Header("Arenas (the 4 pits of the Nexus Arena: North, East, South, West)")]
    [Tooltip("Use the 4 arenas below. Off = the old single spawn points.")]
    public bool useArenas = true;
    [Tooltip("Read automatically from the imported arena's scale at start; only used if no arena is found.")]
    public float mapScale = 2.6f;
    [Tooltip("Distance from the map centre to each arena's centre, before scaling (m).")]
    public float arenaDistance = 14.5f;
    [Tooltip("Radius of each arena's round interior (inside its wall), before scaling (m).")]
    public float arenaInteriorRadius = 4.6f;
    [Tooltip("Player starts this far from the arena centre (fraction of the radius), on the gate side.")]
    [Range(0.2f, 0.9f)] public float playerSpawnDistance = 0.55f;
    [Tooltip("Enemy guard post offset from the centre, away from the gate (fraction of the radius).")]
    [Range(0f, 0.6f)] public float enemySpawnOffset = 0.15f;
    public string[] arenaNames = { "North Arena", "East Arena", "South Arena", "West Arena" };

    int selectedArena;
    public int SelectedArena => selectedArena;
    public int ArenaCount => arenaNames.Length;
    public string ArenaName(int i) => (i >= 0 && i < arenaNames.Length) ? arenaNames[i] : "Arena " + (i + 1);
    public bool EnemyIsAdaptive => enemyCombat == null || enemyCombat.adaptive;
    Vector3 arenaCentre;
    float arenaPlayRadius;
    [Tooltip("Keep what the AI learned when starting a new match.")]
    public bool keepLearningBetweenMatches = false;

    [Header("Audio & Atmosphere")]
    [Tooltip("Music (menu / battle / victory / defeat), arena ambience, voices and footsteps (GameAudio.cs).")]
    public bool enableGameAudio = true;
    [Tooltip("Dusk skybox, matching ambient light and distance fog (SkyAtmosphere.cs).")]
    public bool applySkyAtmosphere = true;

    [Header("Adaptive AI pipeline (SRS)")]
    [Tooltip("Send player actions to the Python backend (Backend/start_backend.bat) and let the boss counter predicted moves. Works offline too (local Tier 1 / Tier 0).")]
    public bool enableAiPipeline = true;
    public string aiServerUrl = "http://127.0.0.1:8000";

    [Header("Evaluation")]
    [Tooltip("Write one CSV row per round to the EvaluationLogs folder.")]
    public bool writeEvaluationLogs = true;
    [Tooltip("For user studies: menu shows 'Opponent A / B' instead of 'Adaptive / Classic'. A = Adaptive, B = Classic.")]
    public bool blindModeLabels = false;

    [Header("Arena")]
    [Tooltip("Player is kept inside this renderer's bounds. Auto-finds 'Arena Floor'.")]
    public Renderer arenaFloor;
    public float arenaEdgeMargin = 0.6f;
    [Tooltip("Tint the floor a dark warm stone so characters and UI stand out (colour contrast).")]
    public bool tintFloor = true;
    public Color floorColor = new Color(0.29f, 0.27f, 0.25f);

    [Header("Spawn Points")]
    [Tooltip("Place player and enemy at the positions below at the start of every round, facing each other.")]
    public bool useSpawnPoints = true;
    [Tooltip("Player start. Kept outside the enemy's area so the player walks in to start the fight.")]
    public Vector3 playerSpawn = new Vector3(0f, 1f, -6f);
    [Tooltip("Enemy guard post. Its awareness area is centred here.")]
    public Vector3 enemySpawn = new Vector3(0f, 1f, 4f);

    public State CurrentState => state;
    public int RoundNumber => roundNumber;
    public int PlayerScore => playerScore;
    public int EnemyScore => enemyScore;
    public bool IsPaused => paused;
    /// <summary>Winner of each finished round this match (true = player). Drives the HUD pips.</summary>
    public System.Collections.Generic.IReadOnlyList<bool> RoundResults => roundResults;

    private readonly System.Collections.Generic.List<bool> roundResults = new System.Collections.Generic.List<bool>();
    private State state = State.MainMenu;
    private bool paused;

    private Vector3 playerStartPosition;
    private Quaternion playerStartRotation;

    private int roundNumber = 1;
    private int playerScore;
    private int enemyScore;

    private GameUI ui;
    private readonly MatchLogger logger = new MatchLogger();
    public string LogFilePath => logger.FilePath;
    public string ModeLabel => enemyCombat == null ? "Enemy" :
        blindModeLabels ? (enemyCombat.adaptive ? "Opponent A" : "Opponent B")
                        : (enemyCombat.adaptive ? "Adaptive Enemy" : "Classic Enemy");
    private PlayerController playerController;
    private PlayerCombat playerCombat;
    private EnemyController enemyController;
    private EnemyCombat enemyCombat;
    private CameraFollow cameraFollow;
    private AdaptivePredictor predictor;
    public AdaptivePredictor Predictor => predictor;

    void Awake()
    {
        Instance = this;
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Time.timeScale = 1f;
    }

    void Start()
    {
        playerController = player.GetComponent<PlayerController>();
        playerCombat = player.GetComponent<PlayerCombat>();
        enemyController = enemy.GetComponent<EnemyController>();
        enemyCombat = enemy.GetComponent<EnemyCombat>();

        // Characters follow the arena's floor/platforms and are stopped by walls.
        if (player.GetComponent<GroundFollower>() == null) player.gameObject.AddComponent<GroundFollower>();
        if (enemy.GetComponent<GroundFollower>() == null) enemy.gameObject.AddComponent<GroundFollower>();

        // Telemetry -> backend -> prediction -> boss counters.
        if (enableAiPipeline)
        {
            predictor = gameObject.AddComponent<AdaptivePredictor>();
            predictor.serverUrl = aiServerUrl;
            player.gameObject.AddComponent<PlayerTelemetry>()
                  .Init(player, enemy, playerCombat, playerController, predictor);
            logger.AttachPredictor(predictor);
        }

        if (useSpawnPoints && !useArenas)
        {
            // Face each other across the arena.
            Vector3 toEnemy = enemySpawn - playerSpawn;
            toEnemy.y = 0f;
            Quaternion playerFacing = Quaternion.LookRotation(toEnemy.sqrMagnitude > 0.01f ? toEnemy : Vector3.forward);
            Quaternion enemyFacing = Quaternion.LookRotation(toEnemy.sqrMagnitude > 0.01f ? -toEnemy : Vector3.back);

            player.SetPositionAndRotation(playerSpawn, playerFacing);
            if (enemyController != null) enemyController.SetHome(enemySpawn, enemyFacing);
            else enemy.SetPositionAndRotation(enemySpawn, enemyFacing);
            Physics.SyncTransforms();
        }

        playerStartPosition = player.position;
        playerStartRotation = player.rotation;

        // Arena 0 is shown behind the menus until the player picks one.
        if (useArenas) ApplyArena(0);
        if (Camera.main != null) cameraFollow = Camera.main.GetComponent<CameraFollow>();

        if (arenaFloor == null)
        {
            GameObject floor = GameObject.Find("Arena Floor");
            if (floor != null) arenaFloor = floor.GetComponent<Renderer>();
        }

        if (tintFloor && arenaFloor != null)
        {
            // Per-renderer tint; the shared default material asset is not modified.
            var block = new MaterialPropertyBlock();
            arenaFloor.GetPropertyBlock(block);
            block.SetColor("_BaseColor", floorColor);
            block.SetColor("_Color", floorColor);
            arenaFloor.SetPropertyBlock(block);
        }

        // Hide the old debug texts (kept in the scene, just not shown).
        foreach (TMP_Text t in new[] { playerHealthText, enemyHealthText, roundText, resultText })
            if (t != null) t.gameObject.SetActive(false);

        ui = gameObject.AddComponent<GameUI>();
        ui.Build(this);
        logger.Attach(playerCombat, playerController, playerHealth, enemyHealth, enemyCombat);
        HookSounds();
        if (enableGameAudio) gameObject.AddComponent<GameAudio>().Init(this);
        if (applySkyAtmosphere) gameObject.AddComponent<SkyAtmosphere>();
        gameObject.AddComponent<DiagnosticOverlay>().Init(this);

        if (playerHealth != null) playerHealth.OnDamaged += (d, blocked, heavy) => ui.OnPlayerDamaged(blocked, heavy);
        if (playerHealth != null) playerHealth.OnAvoided += ui.OnPlayerDodged;
        if (playerHealth != null) playerHealth.OnParried += heavy =>
        {
            ui.OnPlayerParried();
            if (enemyCombat != null) enemyCombat.Stagger();
        };
        if (enemyHealth != null) enemyHealth.OnDamaged += (d, blocked, heavy) => ui.OnEnemyDamaged(blocked, heavy);

        ShowMainMenu();
    }

    void Update()
    {
        // Esc: close Instructions first (back to main menu / pause menu),
        // otherwise pause / resume during the countdown or the fight.
        // Ignored on the round result and match end screens.
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            if (ui.InstructionsOpen)
                ui.CloseInstructions();
            else if (ui.SetupOpen)
                ui.CloseSetup();
            else if (state == State.Fighting || state == State.Countdown)
                SetPaused(!paused);
        }

        // Re-lock the cursor after alt-tab (on mouse UP so it doesn't attack).
        if (IsFighting && Cursor.lockState != CursorLockMode.Locked &&
            Input.GetMouseButtonUp(0))
        {
            LockCursor(true);
        }

        if (state != State.Fighting || paused)
            return;

        if (playerHealth.IsDead)
            EndRound(false);
        else if (enemyHealth.IsDead)
            EndRound(true);
    }

    void LateUpdate()
    {
        if (player == null) return;

        // Keep the player inside the chosen arena (the area inside its blue ring).
        if (useArenas && arenaPlayRadius > 0f)
        {
            Vector3 d = player.position - arenaCentre;
            d.y = 0f;
            if (d.magnitude > arenaPlayRadius)
            {
                d = d.normalized * arenaPlayRadius;
                player.position = new Vector3(arenaCentre.x + d.x, player.position.y, arenaCentre.z + d.z);
            }
            return;
        }

        // Keep the player on the arena floor (dodges could leave it).
        if (arenaFloor == null) return;

        Bounds b = arenaFloor.bounds;
        Vector3 p = player.position;
        float x = Mathf.Clamp(p.x, b.min.x + arenaEdgeMargin, b.max.x - arenaEdgeMargin);
        float z = Mathf.Clamp(p.z, b.min.z + arenaEdgeMargin, b.max.z - arenaEdgeMargin);
        if (x != p.x || z != p.z)
            player.position = new Vector3(x, p.y, z);
    }

    // ------------------------------------------------------------- flow

    public void ShowMainMenu()
    {
        StopAllCoroutines();
        SetPaused(false);
        state = State.MainMenu;
        ResetActors();
        LockCursor(false);
        ui.ShowMainMenu();
    }

    /// <summary>Start a match against the Adaptive (true) or Classic baseline (false) enemy.</summary>
    /// <summary>Start a match from the setup screen.</summary>
    public void StartMatch(int arena, int rounds, bool adaptive)
    {
        SetRounds(rounds);
        if (enemyCombat != null) enemyCombat.adaptive = adaptive;
        ApplyArena(arena);
        Debug.Log($"[Adaptive Enemy] Match: {ArenaName(selectedArena)}, {totalRounds} round(s), first to {roundsToWin}, {(adaptive ? "Adaptive" : "Classic")} enemy");
        StartMatch();
    }

    /// <summary>Sets the number of rounds (1, 3, 5 or 7). Called as soon as it is picked in Match Setup.</summary>
    public void SetRounds(int rounds)
    {
        totalRounds = Mathf.Clamp(rounds, 1, MaxRounds);
        if (totalRounds % 2 == 0) totalRounds++;          // odd, so there is always a winner
        roundsToWin = (totalRounds + 1) / 2;
    }

    /// <summary>Places player and enemy in arena i (0 = North, 1 = East, 2 = South, 3 = West).</summary>
    public void ApplyArena(int i)
    {
        if (!useArenas) return;
        selectedArena = Mathf.Clamp(i, 0, Mathf.Max(0, ArenaCount - 1));

        Vector3 dir = Quaternion.Euler(0f, selectedArena * 90f, 0f) * Vector3.forward;
        GameObject map = GameObject.Find("Arena (Imported)");
        if (map != null && map.transform.localScale.x > 0f) mapScale = map.transform.localScale.x;

        float r;
        if (MeasureArena(map, selectedArena, out Vector3 measuredCentre, out float measuredRadius))
        {
            // Exact position and size of this arena's round room, read from the scene.
            arenaCentre = new Vector3(measuredCentre.x, 0f, measuredCentre.z);
            Vector3 outward = arenaCentre;
            outward.y = 0f;
            if (outward.sqrMagnitude > 0.01f) dir = outward.normalized;   // doorway faces the map centre (-dir)
            r = measuredRadius;
        }
        else
        {
            arenaCentre = dir * arenaDistance * mapScale;
            r = arenaInteriorRadius * mapScale;
        }
        arenaPlayRadius = Mathf.Max(1f, r - 0.8f);

        // Both start INSIDE the arena: enemy near the centre, player on the gate side facing it.
        Vector3 enemyPos = FindSpawn(arenaCentre + dir * r * enemySpawnOffset);
        Vector3 playerPos = FindSpawn(arenaCentre - dir * r * playerSpawnDistance);

        Vector3 toEnemy = enemyPos - playerPos;
        toEnemy.y = 0f;
        if (toEnemy.sqrMagnitude < 0.01f) toEnemy = dir;
        Quaternion playerFacing = Quaternion.LookRotation(toEnemy);
        Quaternion enemyFacing = Quaternion.LookRotation(-toEnemy);

        playerStartPosition = playerPos;
        playerStartRotation = playerFacing;
        player.SetPositionAndRotation(playerPos, playerFacing);
        if (enemyController != null) enemyController.SetHome(enemyPos, enemyFacing);
        else enemy.SetPositionAndRotation(enemyPos, enemyFacing);
        Physics.SyncTransforms();
    }

    /// <summary>
    /// Finds arena i's round room (the "SidePlatform" meshes of the Nexus map) and returns its
    /// centre and inner radius. Arenas are ordered by direction: 0 North, 1 East, 2 South, 3 West.
    /// </summary>
    bool MeasureArena(GameObject map, int index, out Vector3 centre, out float innerRadius)
    {
        centre = Vector3.zero;
        innerRadius = 0f;
        if (map == null) return false;

        foreach (Renderer rend in map.GetComponentsInChildren<Renderer>(true))
        {
            if (!rend.name.StartsWith("SidePlatform")) continue;
            Bounds b = rend.bounds;
            float angle = Mathf.Atan2(b.center.x, b.center.z) * Mathf.Rad2Deg;   // 0 = +Z (north), 90 = +X (east)
            if (angle < 0f) angle += 360f;
            int dirIndex = Mathf.RoundToInt(angle / 90f) % 4;
            if (dirIndex != index) continue;

            centre = b.center;
            // Outer wall radius minus the wall's thickness.
            innerRadius = Mathf.Min(b.extents.x, b.extents.z) - 0.35f * mapScale;
            return innerRadius > 1f;
        }
        return false;
    }

    /// <summary>Nearest free standing spot (on the ground, not inside a wall) around a point.</summary>
    Vector3 FindSpawn(Vector3 around)
    {
        int mask = ~((1 << 2) | (1 << 5) | (1 << 6) | (1 << 7));
        for (int ring = 0; ring < 6; ring++)
        {
            int steps = ring == 0 ? 1 : 8;
            for (int k = 0; k < steps; k++)
            {
                float ang = k * Mathf.PI * 2f / steps;
                Vector3 p = around + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * ring * 0.8f;
                if (!Physics.Raycast(p + Vector3.up * 40f, Vector3.down, out RaycastHit hit, 80f, mask, QueryTriggerInteraction.Ignore))
                    continue;
                Vector3 feet = hit.point;
                if (!Physics.CheckCapsule(feet + Vector3.up * 0.9f, feet + Vector3.up * 1.7f, 0.35f, mask, QueryTriggerInteraction.Ignore))
                    return feet + Vector3.up;   // character pivots sit 1 m above the feet
            }
        }
        return new Vector3(around.x, 1f, around.z);
    }

    public void StartMatch(bool adaptive)
    {
        if (enemyCombat != null) enemyCombat.adaptive = adaptive;
        StartMatch();
    }

    public void StartMatch()
    {
        StopAllCoroutines();
        SetPaused(false);

        roundsToWin = (totalRounds + 1) / 2;   // always derived from the chosen rounds
        playerScore = 0;
        enemyScore = 0;
        roundNumber = 1;
        roundResults.Clear();
        logger.BeginMatch();
        // The AI pipeline belongs to the Adaptive enemy only; Classic is the plain test/baseline game.
        if (predictor != null && EnemyIsAdaptive) predictor.BeginMatch();

        if (enemyCombat != null)
            enemyCombat.ResetCombat(!keepLearningBetweenMatches);

        ui.ShowHUD();
        StartCoroutine(RoundIntro());
    }

    IEnumerator RoundIntro()
    {
        state = State.Countdown;
        ResetActors();
        LockCursor(true);

        ui.ShowMessage("ROUND " + roundNumber, 1.0f);
        Sfx.Play(SfxType.Bell, 0.5f);
        yield return new WaitForSeconds(1.0f);

        for (int i = 3; i >= 1; i--)
        {
            ui.ShowMessage(i.ToString(), 0.6f);
            Sfx.Play(SfxType.Click, 0.8f);
            yield return new WaitForSeconds(0.6f);
        }

        ui.ShowMessage("FIGHT!", 0.7f);
        Sfx.Play(SfxType.Bell);
        logger.BeginRound();
        state = State.Fighting;
    }

    void EndRound(bool playerWon)
    {
        state = State.RoundOver;

        if (playerWon) playerScore++;
        else enemyScore++;
        roundResults.Add(playerWon);

        if (writeEvaluationLogs && enemyCombat != null)
            logger.EndRound(enemyCombat.ModeName, roundNumber, playerWon, playerHealth, enemyHealth, enemyCombat.brain);

        StartCoroutine(RoundOutro(playerWon));
    }

    IEnumerator RoundOutro(bool playerWon)
    {
        ui.ShowMessage(playerWon ? "ROUND WON" : "ROUND LOST", 2.2f);
        Sfx.Play(playerWon ? SfxType.Win : SfxType.Lose);
        yield return new WaitForSeconds(2.5f);

        if (playerScore >= roundsToWin || enemyScore >= roundsToWin)
        {
            state = State.MatchOver;
            LockCursor(false);
            ui.ShowMatchOver(playerScore >= roundsToWin,
                             enemyCombat != null ? enemyCombat.brain : null);
            // Ravana rule (after the results screen has read this run's stats):
            // a won arena = level complete (boss keeps its in-run memory, Tier 2 retrains);
            // a lost match = the run is over (in-run memory wiped).
            if (predictor != null && EnemyIsAdaptive) predictor.EndMatch(playerScore >= roundsToWin, selectedArena + 1);
        }
        else
        {
            roundNumber++;
            StartCoroutine(RoundIntro());
        }
    }

    public void SetPaused(bool value)
    {
        paused = value;
        Time.timeScale = paused ? 0f : 1f;

        if (ui == null) return;

        if (paused)
        {
            LockCursor(false);
            ui.ShowPause(true);
        }
        else
        {
            ui.ShowPause(false);
            if (state == State.Fighting || state == State.Countdown)
                LockCursor(true);
        }
    }

    void OnDrawGizmos()
    {
        if (!useSpawnPoints) return;
        Gizmos.color = new Color(0.3f, 0.8f, 0.5f);
        Gizmos.DrawWireSphere(playerSpawn, 0.5f);
        Gizmos.color = new Color(0.9f, 0.3f, 0.3f);
        Gizmos.DrawWireSphere(enemySpawn, 0.5f);
        Gizmos.color = Color.white;
        Gizmos.DrawLine(playerSpawn, enemySpawn);
    }

    /// <summary>
    /// Combat sounds. Swing whooshes are played by PlayerCombat / EnemyCombat on the
    /// impact frame (CombatAudio.SwingOnCue); impacts and clashes are played here.
    /// </summary>
    void HookSounds()
    {
        CombatAudio.Prewarm();
        if (playerHealth != null) playerHealth.OnParried += heavy =>
        {
            CombatAudio.Play(CombatAudio.Kind.Block, 1.2f);
            Sfx.Play(SfxType.Bell, 0.35f);
        };
        if (playerController != null) playerController.OnDodged += () => Sfx.Play(SfxType.Dodge, 0.8f);

        // Enemy (greatsword) hits the player.
        if (playerHealth != null) playerHealth.OnDamaged += (dmg, blocked, heavy) =>
        {
            if (blocked) CombatAudio.Play(heavy ? CombatAudio.Kind.GuardBreak : CombatAudio.Kind.Block);
            else CombatAudio.Play(heavy ? CombatAudio.Kind.EnemyHitsHeavy : CombatAudio.Kind.EnemyHitsLight);
        };
        // Player (sword) hits the enemy.
        if (enemyHealth != null) enemyHealth.OnDamaged += (dmg, blocked, heavy) =>
        {
            if (blocked) CombatAudio.Play(heavy ? CombatAudio.Kind.GuardBreak : CombatAudio.Kind.Block);
            else CombatAudio.Play(heavy ? CombatAudio.Kind.PlayerHitsHeavy : CombatAudio.Kind.PlayerHitsLight);
        };
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------------------------------------------------------- helpers

    void ResetActors()
    {
        playerHealth.ResetHealth();
        enemyHealth.ResetHealth();

        if (playerController != null) playerController.ResetController();
        if (playerCombat != null) playerCombat.ResetCombat();
        if (enemyCombat != null) enemyCombat.ResetCombat(false);

        player.SetPositionAndRotation(playerStartPosition, playerStartRotation);
        if (enemyController != null) enemyController.ResetToHome();

        ResetAnimator(playerCombat != null ? playerCombat.animator : null);
        ResetAnimator(enemyCombat != null ? enemyCombat.animator : null);

        Physics.SyncTransforms();

        if (cameraFollow != null) cameraFollow.SnapBehindTarget();
    }

    static void ResetAnimator(Animator a)
    {
        if (a == null) return;
        a.Rebind();
        a.Update(0f);
    }

    static void LockCursor(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}

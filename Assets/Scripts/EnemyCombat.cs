using System.Collections;
using UnityEngine;

/// <summary>
/// Enemy combat driven by the AdaptiveBrain instead of fixed random odds.
/// The enemy only fights while the player is inside its awareness area.
/// </summary>
public class EnemyCombat : MonoBehaviour
{
    public EnemyAwareness awareness;
    public Transform attackPoint;
    public LayerMask playerLayer;

    public float attackRange = 1.5f;

    public float normalAttackDamage = 10f;
    public float normalAttackCooldown = 1f;

    public float heavyAttackDamage = 25f;
    public float heavyAttackCooldown = 2f;

    [Header("Hit Timing (synced to the animation)")]
    [Tooltip("Point in the Normal Attack animation (0 = start, 1 = end) where the hit lands.")]
    [Range(0f, 1f)] public float normalImpactPoint = 0.45f;
    [Tooltip("Point in the Heavy Attack animation where the hit lands (later = more time to react).")]
    [Range(0f, 1f)] public float heavyImpactPoint = 0.55f;
    [Tooltip("The enemy can move again once the swing reaches this point.")]
    [Range(0f, 1f)] public float recoveryPoint = 0.85f;
    [Tooltip("Only used if the attack animation state can't be found.")]
    public float normalHitDelay = 0.4f;
    public float heavyHitDelay = 0.8f;

    [Header("Block")]
    public float minBlockTime = 0.5f;
    public float maxBlockTime = 1.0f;
    [Tooltip("Human-like delay before reacting to a player attack.")]
    public float reactionTime = 0.12f;

    [Header("Adaptive AI")]
    [Tooltip("Off = Classic baseline: same moves and damage, fixed random tactics (for evaluation).")]
    public bool adaptive = true;
    public AdaptiveBrain brain = new AdaptiveBrain();

    [Header("Prediction counters (SRS 2.2 counter table)")]
    [Tooltip("Act on TRUSTED next-action predictions (Tier 1 habit seen 3+ times, or a confident Tier 2 tree).")]
    public bool usePredictionCounters = true;
    [Tooltip("How far the lunging gap-closer can travel (m).")]
    public float lungeDistance = 2.5f;
    public float sidestepDistance = 1.6f;
    [Tooltip("How long a parry staggers the enemy (s).")]
    public float parryStaggerTime = 1.1f;

    /// <summary>Last counter-manoeuvre chosen from a prediction (for the HUD / diagnostic overlay).</summary>
    public string LastCounter { get; private set; } = "-";
    public float LastCounterTime { get; private set; } = -10f;
    /// <summary>(counter name, predicted player action)</summary>
    public event System.Action<string, string> OnCounter;

    public string ModeName => adaptive ? "Adaptive" : "Classic";
    float K => adaptive ? brain.adaptationStrength : 0f;

    /// <summary>Enemy action taken: "light", "heavy", "block", "reactive_block", "wait" (for logging).</summary>
    public event System.Action<string> OnAction;
    /// <summary>How the player answered an enemy attack: "blocked", "dodged", "hit".</summary>
    public event System.Action<string> OnDefence;

    public bool isBlocking = false;

    public Animator animator;

    private float nextActionTime = 0f;
    private Coroutine actionRoutine;
    private bool isAttacking;

    private PlayerCombat subscribedCombat;
    private PlayerController subscribedController;
    private float lastPlayerDodgeTime = -10f;
    private float counterUntil;           // a prediction counter is running until then (don't override it)
    bool Countering => Time.time < counterUntil;
    private int lastCounteredAction = -1; // one counter per prediction
    private EnemyController mover;

    public bool IsBusy => isAttacking || isBlocking;

    void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        mover = GetComponent<EnemyController>();
    }

    void OnDestroy()
    {
        Unsubscribe();
    }

    void Update()
    {
        EnsureSubscribed();

        if (awareness == null)
            return;

        if (!GameManager.IsFighting || !awareness.playerDetected)
        {
            if (!isAttacking)
                SetBlocking(false);
            return;
        }

        if (!IsBusy && Time.time >= nextActionTime)
        {
            // 1) A trusted prediction of the player's next move -> matching counter (SRS 2.2).
            // 2) Otherwise the existing style-based adaptive behaviour (AdaptiveBrain).
            if (TryCounterPrediction()) return;
            if (PlayerInRange(out _)) MakeDecision();
        }
    }

    // ------------------------------------------------------------ listening

    void EnsureSubscribed()
    {
        if (subscribedCombat != null) return;

        Transform player = null;
        if (GameManager.Instance != null) player = GameManager.Instance.player;
        if (player == null && awareness != null) player = awareness.player;
        if (player == null) return;

        subscribedCombat = player.GetComponent<PlayerCombat>();
        subscribedController = player.GetComponent<PlayerController>();

        if (subscribedCombat != null)
        {
            subscribedCombat.OnAttackStarted += HandlePlayerAttack;
            subscribedCombat.OnBlockStarted += HandlePlayerBlock;
        }
        if (subscribedController != null)
            subscribedController.OnDodged += HandlePlayerDodge;
    }

    void Unsubscribe()
    {
        if (subscribedCombat != null)
        {
            subscribedCombat.OnAttackStarted -= HandlePlayerAttack;
            subscribedCombat.OnBlockStarted -= HandlePlayerBlock;
        }
        if (subscribedController != null)
            subscribedController.OnDodged -= HandlePlayerDodge;
    }

    void HandlePlayerAttack(bool heavy)
    {
        if (!GameManager.IsFighting) return;

        if (heavy) brain.RecordPlayerHeavy();
        else brain.RecordPlayerNormal();

        // Reactive block: only if free, player is close, and the learned
        // chance says this player tends to use this attack.
        if (isAttacking || Countering || awareness == null || !awareness.playerDetected) return;
        if (!PlayerInRange(out _, 1.0f)) return;

        if (Random.value < brain.ReactiveBlockChance(heavy, K))
        {
            OnAction?.Invoke("reactive_block");
            StartAction(ReactiveBlock());
        }
    }

    void HandlePlayerBlock()
    {
        if (GameManager.IsFighting) brain.RecordPlayerBlock();
    }

    void HandlePlayerDodge()
    {
        if (!GameManager.IsFighting) return;
        brain.RecordPlayerDodge();
        lastPlayerDodgeTime = Time.time;
    }

    // ------------------------------------------------------------- deciding

    void MakeDecision()
    {
        switch (brain.ChooseAction(K))
        {
            case AdaptiveBrain.EnemyAction.Normal: StartAction(AttackRoutine(false)); break;
            case AdaptiveBrain.EnemyAction.Heavy:  StartAction(AttackRoutine(true));  break;
            case AdaptiveBrain.EnemyAction.Block:  StartAction(ProactiveBlock());     break;
            case AdaptiveBrain.EnemyAction.Wait:   StartAction(WaitAndPunish());      break;
        }
    }

    void StartAction(IEnumerator routine)
    {
        if (actionRoutine != null) StopCoroutine(actionRoutine);
        actionRoutine = StartCoroutine(routine);
    }

    IEnumerator AttackRoutine(bool heavy, float delayScale = 1f)
    {
        SetBlocking(false);
        isAttacking = true;

        if (animator != null)
            animator.SetTrigger(heavy ? "HeavyAttack" : "NormalAttack");

        Debug.Log(heavy ? "Enemy used Heavy Attack" : "Enemy used Normal Attack");
        OnAction?.Invoke(heavy ? "heavy" : "light");

        float swingStart = Time.time;
        string[] states = heavy ? AnimSync.HeavyAttackStates : AnimSync.LightAttackStates;

        // Greatsword whoosh, timed to peak on the impact frame.
        StartCoroutine(CombatAudio.SwingOnCue(animator, states,
            heavy ? heavyImpactPoint : normalImpactPoint, heavy, true,
            (heavy ? heavyHitDelay : normalHitDelay) * delayScale));

        // Damage lands on the swing's impact frame.
        yield return AnimSync.WaitFor(animator, states,
            heavy ? heavyImpactPoint : normalImpactPoint,
            (heavy ? heavyHitDelay : normalHitDelay) * delayScale);

        if (GameManager.IsFighting && PlayerInRange(out Health playerHealth))
        {
            // Learn how the player defended against this attack.
            bool dodging = subscribedController != null && subscribedController.IsDodging;
            bool blocking = subscribedCombat != null && subscribedCombat.isBlocking;

            if (dodging) { brain.RecordDefenceDodged(); OnDefence?.Invoke("dodged"); }
            else if (blocking) { brain.RecordDefenceBlocked(); OnDefence?.Invoke("blocked"); }
            else { brain.RecordDefenceHit(); OnDefence?.Invoke("hit"); }

            playerHealth.TakeDamage(heavy ? heavyAttackDamage : normalAttackDamage, heavy);
        }
        else if (lastPlayerDodgeTime >= swingStart)
        {
            // Player dodged out of range during the wind-up.
            brain.RecordDefenceDodged();
            OnDefence?.Invoke("dodged");
        }

        nextActionTime = Time.time + (heavy ? heavyAttackCooldown : normalAttackCooldown)
                         + Random.Range(0.05f, 0.35f);

        // Let the swing animation finish before moving again (no sliding mid-swing).
        yield return AnimSync.WaitFor(animator, states, recoveryPoint, 0.25f);
        isAttacking = false;
        actionRoutine = null;
    }

    IEnumerator ProactiveBlock()
    {
        SetBlocking(true);
        Debug.Log("Enemy is Blocking");
        OnAction?.Invoke("block");

        yield return new WaitForSeconds(Random.Range(minBlockTime, maxBlockTime));

        SetBlocking(false);
        nextActionTime = Time.time + 0.2f;
        actionRoutine = null;
    }

    IEnumerator ReactiveBlock()
    {
        yield return new WaitForSeconds(reactionTime);

        SetBlocking(true);
        Debug.Log("Enemy reacted with Block");

        // Hold the block for as long as the player's swing lasts (+ a little).
        float until = Time.time + 2.5f;
        while (Time.time < until && subscribedCombat != null && subscribedCombat.IsAttacking)
            yield return null;
        yield return new WaitForSeconds(0.15f);

        SetBlocking(false);
        // Counter-attack window right after a successful read.
        nextActionTime = Time.time + 0.1f;
        actionRoutine = null;
    }

    IEnumerator WaitAndPunish()
    {
        // Hold position to bait a dodge, then strike fast when it ends.
        OnAction?.Invoke("wait");
        SetBlocking(false);
        isAttacking = true; // counts as busy so the enemy stands still
        float waitUntil = Time.time + Random.Range(0.4f, 0.7f);

        while (Time.time < waitUntil)
        {
            bool dodging = subscribedController != null && subscribedController.IsDodging;
            if (!dodging && Time.time - lastPlayerDodgeTime < 0.5f)
                break; // dodge just ended -> punish now
            yield return null;
        }

        isAttacking = false;
        actionRoutine = null;

        if (GameManager.IsFighting && PlayerInRange(out _, 0.75f))
            StartAction(AttackRoutine(false, 0.7f));
        else
            nextActionTime = Time.time + 0.2f;
    }

    // ------------------------------------------------ prediction counters (SRS 2.2)

    /// <summary>
    /// If the predictor has a TRUSTED guess of the player's next action, start the boss
    /// counter from the SRS counter table. Untrusted guesses (not yet a habit) are ignored,
    /// so the boss only "reads" the player after a pattern has repeated 3+ times.
    /// </summary>
    bool TryCounterPrediction()
    {
        if (!adaptive || !usePredictionCounters || AdaptivePredictor.Instance == null) return false;
        PredictionResult p = AdaptivePredictor.Instance.TrustedPrediction();
        if (p == null || p.forAction == lastCounteredAction) return false;
        Transform player = PlayerTransform();
        if (player == null) return false;

        string name;
        IEnumerator routine;
        switch (p.predicted_action)
        {
            case ActionVocab.LightAttack:
                if (!PlayerInRange(out _, 1.0f)) return false;
                name = "Parry & riposte"; routine = ParryRiposte(); break;
            case ActionVocab.HeavyAttack:
                if (!PlayerInRange(out _, 1.0f)) return false;
                name = "Sidestep & flank punish"; routine = SidestepPunish(player); break;
            case ActionVocab.Block:
                if (!PlayerInRange(out _)) return false;
                name = "Guard-break strike"; routine = AttackRoutine(true); break;
            case ActionVocab.Dodge:
                if (!PlayerInRange(out _, 1.0f)) return false;
                name = "Delayed tracking swing"; routine = WaitAndPunish(); break;
            case ActionVocab.MoveForward:
                if (!PlayerInRange(out _, 0.8f)) return false;
                name = "Frontal thrust"; routine = AttackRoutine(false, 0.8f); break;
            case ActionVocab.MoveBack:
                if (!PlayerInRange(out _, lungeDistance)) return false;
                name = "Lunging gap-closer"; routine = Lunge(player); break;
            case ActionVocab.MoveLeft:
            case ActionVocab.MoveRight:
                if (!PlayerInRange(out _, 0.6f)) return false;
                bool left = p.predicted_action == ActionVocab.MoveLeft;
                name = left ? "Left-arc sweep" : "Right-arc sweep";
                routine = ArcSweep(player, left); break;
            default:
                return false;
        }

        lastCounteredAction = p.forAction;
        LastCounter = name;
        LastCounterTime = Time.time;
        OnAction?.Invoke("counter");
        OnCounter?.Invoke(name, p.predicted_action);
        Debug.Log($"[AI] Predicted {p.predicted_action} ({p.source}, x{p.support}) -> {name}");
        StartAction(CounterWrapper(routine));
        return true;
    }

    IEnumerator CounterWrapper(IEnumerator routine)
    {
        // Time-based guard: some counters hand over to a new action routine, so a flag
        // cleared at the end could be skipped; a deadline can't get stuck.
        counterUntil = Time.time + 2.5f;
        yield return routine;
        counterUntil = 0f;
    }

    /// <summary>Predicted light attack: raise the guard before it lands, then answer instantly.</summary>
    IEnumerator ParryRiposte()
    {
        SetBlocking(true);
        float until = Time.time + 0.9f;
        bool sawSwing = false;
        while (Time.time < until)
        {
            bool swinging = subscribedCombat != null && subscribedCombat.IsAttacking;
            if (swinging) sawSwing = true;
            else if (sawSwing) break;                         // their swing is over: riposte
            yield return null;
        }
        SetBlocking(false);
        yield return Riposte(0.6f);
    }

    /// <summary>Predicted heavy attack: step out of its path, let it whiff, punish the recovery.</summary>
    IEnumerator SidestepPunish(Transform player)
    {
        isAttacking = true;                                   // busy: stand still, no other decisions
        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        Vector3 side = Vector3.Cross(Vector3.up, toPlayer.normalized) * (Random.value < 0.5f ? 1f : -1f);
        yield return Displace(side * sidestepDistance, 0.28f);

        float until = Time.time + 0.7f;                       // wait for the heavy to commit...
        while (Time.time < until && (subscribedCombat == null || !subscribedCombat.IsAttacking)) yield return null;
        until = Time.time + 0.5f;                             // ...and pass its impact frame
        while (Time.time < until && subscribedCombat != null && subscribedCombat.IsAttacking) yield return null;
        isAttacking = false;
        yield return Riposte(0.7f);
    }

    /// <summary>Predicted retreat: close the gap before the player gets away, then strike.</summary>
    IEnumerator Lunge(Transform player)
    {
        isAttacking = true;
        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        float travel = Mathf.Clamp(toPlayer.magnitude - attackRange * 0.8f, 0f, lungeDistance);
        yield return Displace(toPlayer.normalized * travel, 0.22f);
        isAttacking = false;
        yield return Riposte(0.7f);
    }

    /// <summary>Predicted strafe: swing towards where the player is going, not where they are.</summary>
    IEnumerator ArcSweep(Transform player, bool playerGoesLeft)
    {
        Vector3 toBoss = transform.position - player.position;
        toBoss.y = 0f;
        Vector3 playerRight = Vector3.Cross(Vector3.up, toBoss.normalized);
        Vector3 lead = (playerGoesLeft ? -playerRight : playerRight) * 0.9f;
        if (mover != null) mover.AimOffset(lead, 0.6f);
        yield return AttackRoutine(false, 0.85f);
    }

    /// <summary>Fast follow-up attack if the player is still close; otherwise reset.</summary>
    IEnumerator Riposte(float delayScale)
    {
        if (GameManager.IsFighting && PlayerInRange(out _, 0.75f))
            yield return AttackRoutine(false, delayScale);
        else
            nextActionTime = Time.time + 0.2f;
        actionRoutine = null;
    }

    IEnumerator Displace(Vector3 delta, float seconds)
    {
        if (mover != null) mover.ForcedMoveAnim = 1f;
        float t = 0f;
        Vector3 done = Vector3.zero;
        while (t < seconds)
        {
            t += Time.deltaTime;
            Vector3 target = delta * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / seconds));
            Vector3 step = target - done;
            done = target;
            if (mover != null) mover.Shift(step); else transform.position += step;
            yield return null;
        }
        if (mover != null) mover.ForcedMoveAnim = 0f;
    }

    // ------------------------------------------------------------------- parry

    /// <summary>The player parried: cancel the swing, knock back a little, stay open for a moment.</summary>
    public void Stagger()
    {
        StartCoroutine(StaggerNextFrame());
    }

    IEnumerator StaggerNextFrame()
    {
        yield return null;                                    // let the current attack step finish first
        if (actionRoutine != null) StopCoroutine(actionRoutine);
        counterUntil = 0f;
        if (mover != null) mover.ForcedMoveAnim = 0f;
        SetBlocking(false);
        isAttacking = true;
        actionRoutine = StartCoroutine(StaggerRoutine());
    }

    IEnumerator StaggerRoutine()
    {
        OnAction?.Invoke("staggered");
        if (animator != null)
        {
            animator.ResetTrigger("NormalAttack");
            animator.ResetTrigger("HeavyAttack");
            if (animator.HasState(0, Animator.StringToHash("Idle"))) animator.CrossFadeInFixedTime("Idle", 0.12f);
        }
        Transform player = PlayerTransform();
        if (player != null)
        {
            Vector3 away = transform.position - player.position;
            away.y = 0f;
            yield return Displace(away.normalized * 0.5f, 0.15f);
            if (mover != null) mover.ForcedMoveAnim = 0f;
        }
        yield return new WaitForSeconds(parryStaggerTime);
        isAttacking = false;
        nextActionTime = Time.time + 0.2f;
        actionRoutine = null;
    }

    // -------------------------------------------------------------- helpers

    Transform PlayerTransform()
    {
        if (GameManager.Instance != null && GameManager.Instance.player != null) return GameManager.Instance.player;
        return awareness != null ? awareness.player : null;
    }

    bool PlayerInRange(out Health playerHealth, float extraRange = 0f)
    {
        playerHealth = null;
        if (attackPoint == null) return false;

        Collider[] players = Physics.OverlapSphere(
            attackPoint.position,
            attackRange + extraRange,
            playerLayer,
            QueryTriggerInteraction.Ignore
        );

        foreach (Collider c in players)
        {
            playerHealth = c.GetComponentInParent<Health>();
            if (playerHealth != null) return true;
        }
        return false;
    }

    void SetBlocking(bool value)
    {
        isBlocking = value;
        UpdateBlockAnimation();
    }

    void UpdateBlockAnimation()
    {
        if (animator != null)
            animator.SetBool("Block", isBlocking);
    }

    /// <summary>Called by GameManager between rounds. Brain memory is kept
    /// across rounds so the enemy keeps adapting during a match.</summary>
    public void ResetCombat(bool resetBrain)
    {
        StopAllCoroutines();
        actionRoutine = null;
        isAttacking = false;
        counterUntil = 0f;
        lastCounteredAction = -1;
        if (mover != null) mover.ForcedMoveAnim = 0f;
        SetBlocking(false);
        nextActionTime = Time.time + 0.5f;
        lastPlayerDodgeTime = -10f;
        if (resetBrain) brain.Reset();
    }

    void OnDrawGizmosSelected()
    {
        if (attackPoint == null) return;
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(attackPoint.position, attackRange);
    }
}

using UnityEngine;

/// <summary>
/// Turns what the player does into the 8-action vocabulary (SRS 2.2) and hands each
/// token to the AdaptivePredictor. Added at runtime by GameManager.
///
///   light_attack / heavy_attack  - PlayerCombat.OnAttackStarted
///   block                        - PlayerCombat.OnBlockStarted (a parry is a timed block, ISS-05)
///   dodge                        - PlayerController.OnDodged
///   move_forward / move_back / move_left / move_right
///       movement RELATIVE TO THE BOSS (towards it = forward, circling it = left/right).
///       A token is emitted when the movement direction changes, or when the player
///       starts moving again after stopping / attacking - not every frame - so one
///       strafe is one action, the same granularity as an attack.
/// </summary>
public class PlayerTelemetry : MonoBehaviour
{
    [Tooltip("Below this speed (m/s) the player counts as standing still.")]
    public float moveThreshold = 0.6f;
    [Tooltip("Must stand still this long before the same direction counts as a new move.")]
    public float stopTime = 0.25f;
    [Tooltip("A direction must be held this long before it is logged (filters jitter).")]
    public float holdTime = 0.12f;

    Transform player, boss;
    PlayerController controller;
    AdaptivePredictor predictor;

    Vector3 lastPos;
    string lastMove;            // last movement token emitted (null = standing / interrupted)
    string candidate;
    float candidateSince, stillSince;

    public void Init(Transform playerT, Transform bossT, PlayerCombat combat, PlayerController ctrl, AdaptivePredictor pred)
    {
        player = playerT;
        boss = bossT;
        controller = ctrl;
        predictor = pred;
        lastPos = player.position;

        if (combat != null)
        {
            combat.OnAttackStarted += heavy => Emit(heavy ? ActionVocab.HeavyAttack : ActionVocab.LightAttack);
            combat.OnBlockStarted += () => Emit(ActionVocab.Block);
        }
        if (ctrl != null) ctrl.OnDodged += () => Emit(ActionVocab.Dodge);
    }

    void Emit(string token)
    {
        if (!GameManager.IsFighting || predictor == null || player == null || boss == null) return;
        // Only the Adaptive enemy learns; Classic matches are not logged or predicted.
        if (GameManager.Instance != null && !GameManager.Instance.EnemyIsAdaptive) return;
        if (!ActionVocab.IsMove(token)) lastMove = null;      // moving again after an action counts as a new move
        predictor.Record(token, Vector3.Distance(player.position, boss.position));
    }

    void Update()
    {
        if (player == null || boss == null) return;

        Vector3 p = player.position;
        Vector3 v = (p - lastPos) / Mathf.Max(Time.deltaTime, 0.0001f);
        lastPos = p;
        v.y = 0f;

        if (!GameManager.IsFighting || (controller != null && controller.IsBusyDodging))
        {
            candidate = null;
            return;
        }

        if (v.magnitude < moveThreshold || v.magnitude > 20f)     // standing (or teleported)
        {
            candidate = null;
            if (stillSince < 0f) stillSince = Time.time;
            if (Time.time - stillSince >= stopTime) lastMove = null;
            return;
        }
        stillSince = -1f;

        string dir = Classify(v, p);
        if (dir != candidate)
        {
            candidate = dir;
            candidateSince = Time.time;
        }
        if (dir != lastMove && Time.time - candidateSince >= holdTime)
        {
            lastMove = dir;
            Emit(dir);
            lastMove = dir;                                        // Emit cleared it only for non-moves
        }
    }

    string Classify(Vector3 velocity, Vector3 playerPos)
    {
        Vector3 toBoss = boss.position - playerPos;
        toBoss.y = 0f;
        if (toBoss.sqrMagnitude < 0.0001f) toBoss = player.forward;
        toBoss.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, toBoss);         // player's right while facing the boss

        float f = Vector3.Dot(velocity, toBoss);
        float s = Vector3.Dot(velocity, right);
        if (Mathf.Abs(f) >= Mathf.Abs(s))
            return f >= 0f ? ActionVocab.MoveForward : ActionVocab.MoveBack;
        return s >= 0f ? ActionVocab.MoveRight : ActionVocab.MoveLeft;
    }
}

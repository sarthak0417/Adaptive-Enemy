using UnityEngine;

/// <summary>
/// Enemy movement. The enemy guards a fixed area (the AwarenessArea trigger):
///  - player inside the area  -> walk toward the player, never leaving the area
///  - player leaves the area  -> walk back home and face the original direction
/// </summary>
public class EnemyController : MonoBehaviour
{
    public EnemyAwareness awareness;

    public float rotationSpeed = 8f;

    [Header("Movement")]
    public float moveSpeed = 2.3f;
    [Tooltip("Stop this far from the player (center to center).")]
    public float stopDistance = 1.6f;
    [Tooltip("Keep this far inside the edge of the awareness area.")]
    public float areaEdgeMargin = 0.5f;
    public float speedDampTime = 0.1f;
    [Tooltip("Move speed (m/s) at which the Walk animation plays at normal speed. Raise it if feet move too fast, lower it if they slide.")]
    public float walkAnimReferenceSpeed = 2f;

    private EnemyCombat combat;
    private Animator animator;

    private Vector3 homePosition;
    private Quaternion homeRotation;
    private Vector3 areaCenter;
    private float areaRadius = 6f;

    // Scripted moves used by the prediction counters (sidestep, lunge, arc sweeps).
    /// <summary>While > 0 the Walk animation plays at this blend even though combat is busy.</summary>
    public float ForcedMoveAnim { get; set; }
    private Vector3 aimOffset;
    private float aimUntil;

    /// <summary>Face a point offset from the player for a moment (leading a strafing target).</summary>
    public void AimOffset(Vector3 worldOffset, float seconds)
    {
        aimOffset = worldOffset;
        aimUntil = Time.time + seconds;
    }

    /// <summary>Move by delta, kept inside the awareness area (the boss never leaves its zone).</summary>
    public void Shift(Vector3 delta)
    {
        delta.y = 0f;
        transform.position = ClampToArea(transform.position + delta, transform.position.y);
    }

    Vector3 ClampToArea(Vector3 next, float y)
    {
        float leash = Mathf.Max(0f, areaRadius - areaEdgeMargin);
        Vector3 fromCenter = next - areaCenter;
        fromCenter.y = 0f;
        if (fromCenter.magnitude > leash)
        {
            fromCenter = fromCenter.normalized * leash;
            next = new Vector3(areaCenter.x + fromCenter.x, y, areaCenter.z + fromCenter.z);
        }
        return next;
    }

    void Awake()
    {
        // The enemy is moved/rotated by script, not physics. Kinematic stops
        // the player shoving it out of its area, but still blocks the player.
        Rigidbody rb = GetComponent<Rigidbody>();
        if (rb != null)
            rb.isKinematic = true;

        combat = GetComponent<EnemyCombat>();
        animator = combat != null && combat.animator != null
            ? combat.animator
            : GetComponentInChildren<Animator>();

        homePosition = transform.position;
        homeRotation = transform.rotation;

        if (awareness != null)
        {
            // The awareness area is a child of the enemy in the scene. Detach
            // it so the area stays fixed in the world instead of moving with
            // the enemy (otherwise the enemy could drag its area anywhere).
            if (awareness.transform.IsChildOf(transform))
                awareness.transform.SetParent(null, true);

            areaCenter = awareness.transform.position;

            SphereCollider sphere = awareness.GetComponent<SphereCollider>();
            if (sphere != null)
            {
                Vector3 s = awareness.transform.lossyScale;
                areaRadius = sphere.radius * Mathf.Max(s.x, Mathf.Max(s.y, s.z));
                areaCenter = awareness.transform.TransformPoint(sphere.center);
            }
        }
        else
        {
            areaCenter = homePosition;
        }
    }

    void Update()
    {
        float speed = 0f;

        bool fighting = GameManager.IsFighting;
        bool busy = combat != null && combat.IsBusy;
        bool playerInArea = awareness != null && awareness.playerDetected && awareness.player != null;

        if (fighting && playerInArea)
        {
            FaceTarget(awareness.player.position + (Time.time < aimUntil ? aimOffset : Vector3.zero));

            if (!busy)
            {
                Vector3 toPlayer = awareness.player.position - transform.position;
                toPlayer.y = 0f;

                if (toPlayer.magnitude > stopDistance)
                    speed = MoveToward(awareness.player.position);
            }
        }
        else if (fighting && !busy)
        {
            // Return home when the player leaves the area.
            Vector3 toHome = homePosition - transform.position;
            toHome.y = 0f;

            if (toHome.magnitude > 0.1f)
            {
                FaceTarget(homePosition);
                speed = MoveToward(homePosition);
            }
            else
            {
                transform.rotation = Quaternion.Slerp(
                    transform.rotation, homeRotation, rotationSpeed * Time.deltaTime);
            }
        }

        if (ForcedMoveAnim > 0f) speed = Mathf.Max(speed, ForcedMoveAnim);

        if (animator != null)
        {
            animator.SetFloat("Speed", speed, speedDampTime, Time.deltaTime);
            // Walk cadence follows the actual move speed (no foot sliding).
            animator.SetFloat("MoveAnimSpeed", Mathf.Clamp(moveSpeed / walkAnimReferenceSpeed, 0.5f, 2.5f));
        }
    }

    /// <summary>Moves one frame toward target, clamped inside the area.
    /// Returns the normalized speed actually used (for the animator).</summary>
    float MoveToward(Vector3 target)
    {
        Vector3 pos = transform.position;
        Vector3 dir = target - pos;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return 0f;

        Vector3 next = pos + dir.normalized * moveSpeed * Time.deltaTime;

        // Clamp to the guarded area (flat XZ circle).
        float leash = Mathf.Max(0f, areaRadius - areaEdgeMargin);
        Vector3 fromCenter = next - areaCenter;
        fromCenter.y = 0f;
        if (fromCenter.magnitude > leash)
        {
            fromCenter = fromCenter.normalized * leash;
            next = new Vector3(areaCenter.x + fromCenter.x, pos.y, areaCenter.z + fromCenter.z);
        }

        float moved = Vector3.Distance(pos, next);
        transform.position = next;

        return Mathf.Clamp01(moved / (moveSpeed * Mathf.Max(Time.deltaTime, 0.0001f)));
    }

    void FaceTarget(Vector3 target)
    {
        Vector3 direction = target - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction);

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                targetRotation,
                rotationSpeed * Time.deltaTime
            );
        }
    }

    /// <summary>Moves the enemy's guard post (and its awareness area with it).</summary>
    public void SetHome(Vector3 position, Quaternion rotation)
    {
        Vector3 delta = position - homePosition;
        homePosition = position;
        homeRotation = rotation;
        areaCenter += delta;
        if (awareness != null) awareness.transform.position += delta;
        ResetToHome();
    }

    /// <summary>Called by GameManager between rounds.</summary>
    public void ResetToHome()
    {
        transform.SetPositionAndRotation(homePosition, homeRotation);
        if (animator != null) animator.SetFloat("Speed", 0f);
    }

    void OnDrawGizmosSelected()
    {
        Vector3 c = Application.isPlaying ? areaCenter :
            (awareness != null ? awareness.transform.position : transform.position);
        Gizmos.color = new Color(1f, 0.5f, 0f);
        Gizmos.DrawWireSphere(c, Application.isPlaying ? areaRadius - areaEdgeMargin : 5.5f);
    }
}

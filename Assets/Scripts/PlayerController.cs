using System;
using System.Collections;
using UnityEngine;

public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    public float moveSpeed = 3.2f;
    public float rotationSpeed = 10f;
    public Transform cameraTransform;

    [Header("Dodge")]
    [Tooltip("How far the dodge travels (m). The Dodge clip itself covers ~2.2 m; staying close to that keeps the feet from sliding.")]
    public float dodgeTravelDistance = 2.3f;
    public float dodgeCooldown = 1f;
    [Tooltip("Clip progress (0-1) where invulnerability ends. The fast backward hop is roughly 0.15-0.62 of the clip.")]
    [Range(0.3f, 0.9f)] public float dodgeInvulnerableUntil = 0.62f;
    [Tooltip("Clip progress (0-1) where the player can move/attack again. Must match the Dodge -> Idle exit time in the Animator (0.8).")]
    [Range(0.5f, 1f)] public float dodgeRecoverAt = 0.8f;
    [Tooltip("Seconds to turn so the backward hop goes in the chosen direction.")]
    public float dodgeTurnTime = 0.08f;
    [Tooltip("Only used if the Dodge animation state can't be found.")]
    public float dodgeFallbackDuration = 0.8f;

    [Header("Animation")]
    public Animator animator;
    [Tooltip("Smoothing for the Idle <-> Walk blend (seconds).")]
    public float speedDampTime = 0.08f;
    [Tooltip("Move speed (m/s) at which the Walk animation plays at normal speed. Raise it if feet move too fast, lower it if they slide.")]
    public float walkAnimReferenceSpeed = 2f;

    private float nextDodgeTime = 0f;
    private bool isDodging = false;
    private bool isDodgeRecovering = false;

    /// <summary>True during the dodge's invulnerable hop (used by Health and the enemy AI).</summary>
    public bool IsDodging => isDodging;
    /// <summary>True for the whole dodge animation, including the short landing recovery.</summary>
    public bool IsBusyDodging => isDodging || isDodgeRecovering;

    // The adaptive enemy listens to this.
    public event Action OnDodged;

    private PlayerCombat playerCombat;
    private Rigidbody rb;

    void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        playerCombat = GetComponent<PlayerCombat>();
        rb = GetComponent<Rigidbody>();

        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;
    }

    // Movement is transform-driven, so clear any velocity the physics
    // engine adds after bumping into the enemy (prevents drifting).
    void FixedUpdate()
    {
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
        }
    }

    void Update()
    {
        if (!GameManager.IsFighting)
        {
            if (animator != null)
                animator.SetFloat("Speed", 0f, speedDampTime, Time.deltaTime);
            return;
        }

        float h = Input.GetAxisRaw("Horizontal");
        float v = Input.GetAxisRaw("Vertical");

        Vector3 input = new Vector3(h, 0f, v).normalized;
        Vector3 move = input;

        // Convert input into camera-relative movement.
        if (cameraTransform != null)
        {
            Vector3 forward = cameraTransform.forward;
            Vector3 right = cameraTransform.right;

            forward.y = 0f;
            right.y = 0f;

            forward.Normalize();
            right.Normalize();

            move = (forward * v + right * h).normalized;
        }

        bool isAttacking = playerCombat != null && playerCombat.IsAttacking;

        if (animator != null)
        {
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            isAttacking |= IsAttackState(state);

            if (animator.IsInTransition(0))
                isAttacking |= IsAttackState(animator.GetNextAnimatorStateInfo(0));
        }

        bool isBlocking = playerCombat != null && playerCombat.isBlocking;

        // Remember the wanted direction for dodging even while standing still
        // is blocked by attack/block.
        Vector3 wantedMove = move;

        if (isAttacking || IsBusyDodging || isBlocking)
            move = Vector3.zero;

        if (animator != null)
        {
            animator.SetFloat("Speed", move.magnitude, speedDampTime, Time.deltaTime);
            // Walk cadence follows the actual move speed (no foot sliding).
            animator.SetFloat("MoveAnimSpeed", Mathf.Clamp(moveSpeed / walkAnimReferenceSpeed, 0.5f, 2.5f));
        }

        if (!IsBusyDodging)
        {
            transform.Translate(move * moveSpeed * Time.deltaTime, Space.World);

            if (move.sqrMagnitude > 0.001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(move);

                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    rotationSpeed * Time.deltaTime
                );
            }
        }

        if (Input.GetKeyDown(KeyCode.Space) &&
            Time.time >= nextDodgeTime &&
            !IsBusyDodging &&
            !isAttacking &&
            !isBlocking)
        {
            // No direction held -> dodge backwards.
            Vector3 dir = wantedMove.sqrMagnitude > 0.001f ? wantedMove : -transform.forward;

            StartCoroutine(Dodge(dir));
            nextDodgeTime = Time.time + dodgeCooldown;
        }
    }

    bool IsAttackState(AnimatorStateInfo state)
    {
        return state.IsName("Normal Attack") ||
               state.IsName("Heavy Attack") ||
               state.IsName("NormalAttack") ||
               state.IsName("HeavyAttack");
    }

    // How far the Dodge clip's hips have travelled (0..1) at each 5% of the clip.
    // Measured from Animations/Player/Dodge.fbx. Driving the transform with this
    // curve makes the body move exactly when the feet push off, so nothing slides.
    static readonly float[] DodgeClipTravel =
    {
        0f, 0.006f, 0.030f, 0.068f, 0.095f, 0.124f, 0.181f, 0.295f, 0.416f, 0.539f, 0.685f,
        0.806f, 0.890f, 0.914f, 0.954f, 0.981f, 0.993f, 0.999f, 1f, 1f, 1f
    };

    static float ClipTravel(float normalizedTime)
    {
        float x = Mathf.Clamp01(normalizedTime) * (DodgeClipTravel.Length - 1);
        int i = Mathf.Min((int)x, DodgeClipTravel.Length - 2);
        return Mathf.Lerp(DodgeClipTravel[i], DodgeClipTravel[i + 1], x - i);
    }

    /// <summary>Progress (0..1) of the Dodge state, or -1 if the animator isn't in it.</summary>
    float DodgeStateTime()
    {
        if (animator == null || !animator.isActiveAndEnabled) return -1f;
        AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
        if (cur.IsName("Dodge")) return cur.normalizedTime;
        if (animator.IsInTransition(0))
        {
            AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
            if (next.IsName("Dodge")) return next.normalizedTime;
        }
        return -1f;
    }

    IEnumerator Dodge(Vector3 direction)
    {
        direction.y = 0f;
        direction = direction.sqrMagnitude > 0.0001f ? direction.normalized : -transform.forward;

        isDodging = true;
        isDodgeRecovering = false;
        OnDodged?.Invoke();

        if (animator != null)
        {
            animator.ResetTrigger("NormalAttack");
            animator.ResetTrigger("HeavyAttack");
            animator.SetTrigger("Dodge");
        }

        // The Dodge clip is a backward hop, so turn the back towards the dodge direction.
        Quaternion startRot = transform.rotation;
        Quaternion hopRot = Quaternion.LookRotation(-direction);

        float elapsed = 0f;
        float startProgress = -1f;      // clip time when the dodge state started
        float applied = 0f;             // distance already moved
        bool entered = false;

        while (elapsed < 4f)            // safety net
        {
            elapsed += Time.deltaTime;

            float n = DodgeStateTime();
            if (n >= 0f)
            {
                entered = true;
                if (startProgress < 0f) startProgress = Mathf.Min(n, 0.3f);
            }
            else if (entered)
            {
                break;                  // animator left the dodge (interrupted / round reset)
            }
            else if (elapsed < 0.3f && animator != null && animator.isActiveAndEnabled)
            {
                n = -1f;                // transition hasn't started yet; wait a frame or two
            }
            else
            {
                // No usable Dodge state: run on a timer with the same curve.
                if (startProgress < 0f) startProgress = 0.15f;
                n = Mathf.Lerp(startProgress, 1f, elapsed / Mathf.Max(0.1f, dodgeFallbackDuration));
            }

            // Turn quickly at the start of the hop.
            transform.rotation = Quaternion.Slerp(startRot, hopRot, Mathf.Clamp01(elapsed / Mathf.Max(0.01f, dodgeTurnTime)));

            if (n >= 0f)
            {
                float from = ClipTravel(startProgress);
                float to = ClipTravel(dodgeRecoverAt);
                float wanted = Mathf.Clamp01((ClipTravel(n) - from) / Mathf.Max(0.001f, to - from)) * dodgeTravelDistance;

                // Move by the delta (not to an absolute point) so GroundFollower can
                // still follow steps and stop the hop at walls.
                transform.position += direction * (wanted - applied);
                applied = wanted;

                if (isDodging && n >= dodgeInvulnerableUntil)
                {
                    isDodging = false;          // i-frames over, still landing
                    isDodgeRecovering = true;
                }
                if (n >= dodgeRecoverAt) break;
            }

            yield return null;
        }

        isDodging = false;
        isDodgeRecovering = false;
    }

    /// <summary>Called by GameManager between rounds.</summary>
    public void ResetController()
    {
        StopAllCoroutines();
        isDodging = false;
        isDodgeRecovering = false;
        nextDodgeTime = 0f;
    }
}

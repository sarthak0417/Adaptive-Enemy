using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PlayerCombat : MonoBehaviour
{
    public Transform attackPoint;
    public LayerMask enemyLayer;

    public float attackRange = 2f;

    public float normalAttackDamage = 10f;
    public float normalAttackCooldown = 0.7f;

    public float heavyAttackDamage = 25f;
    public float heavyAttackCooldown = 1.5f;

    [Header("Hit Timing (synced to the animation)")]
    [Tooltip("Point in the Normal Attack animation (0 = start, 1 = end) where the hit lands.")]
    [Range(0f, 1f)] public float normalImpactPoint = 0.45f;
    [Tooltip("Point in the Heavy Attack animation (0 = start, 1 = end) where the hit lands.")]
    [Range(0f, 1f)] public float heavyImpactPoint = 0.5f;
    [Tooltip("The player can act again once the swing reaches this point.")]
    [Range(0f, 1f)] public float recoveryPoint = 0.85f;
    [Tooltip("Only used if the attack animation state can't be found.")]
    public float normalHitDelay = 0.35f;
    public float heavyHitDelay = 0.8f;

    [Header("Parry (SRS feature 6)")]
    [Tooltip("Start blocking within this many seconds before an enemy hit lands = PARRY: no damage, the enemy is staggered.")]
    public float parryWindow = 0.25f;
    private float blockStartTime = -10f;

    /// <summary>True for the first moments of a block - a hit landing now is parried.</summary>
    public bool InParryWindow => isBlocking && Time.time - blockStartTime <= parryWindow;

    [Header("Auto-aim")]
    [Tooltip("When attacking, snap to face the enemy if it is within this distance.")]
    public float autoFaceRange = 3.5f;

    public Animator animator;

    private float nextAttackTime = 0f;

    public bool isBlocking = false;

    // Events the adaptive enemy listens to: (isHeavy)
    public event Action<bool> OnAttackStarted;
    public event Action OnBlockStarted;

    private PlayerController controller;
    private Coroutine attackRoutine;
    private bool wasBlocking;

    public bool IsAttacking => attackRoutine != null;

    void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        controller = GetComponent<PlayerController>();
    }

    void Update()
    {
        if (!GameManager.IsFighting)
        {
            isBlocking = false;
            wasBlocking = false;
            if (animator != null) animator.SetBool("Block", false);
            return;
        }

        // Whole dodge incl. the landing: no blocking/attacking until the player is back on their feet.
        bool dodging = controller != null && controller.IsBusyDodging;

        // BLOCK (can't block mid-dodge or mid-swing)
        isBlocking = Input.GetKey(KeyCode.E) && !dodging && !IsAttacking;

        if (isBlocking && !wasBlocking)
        {
            blockStartTime = Time.time;
            OnBlockStarted?.Invoke();
        }
        wasBlocking = isBlocking;

        if (animator != null)
            animator.SetBool("Block", isBlocking);

        if (isBlocking || dodging || IsAttacking)
            return;

        // Don't attack on the click that re-locks the cursor.
        if (Cursor.lockState != CursorLockMode.Locked)
            return;

        // NORMAL ATTACK
        if (Input.GetMouseButtonDown(0) && Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + normalAttackCooldown;
            attackRoutine = StartCoroutine(Attack(false));
        }
        // HEAVY ATTACK
        else if (Input.GetMouseButtonDown(1) && Time.time >= nextAttackTime)
        {
            nextAttackTime = Time.time + heavyAttackCooldown;
            attackRoutine = StartCoroutine(Attack(true));
        }
    }


    IEnumerator Attack(bool heavy)
    {
        FaceEnemy();

        if (animator != null)
            animator.SetTrigger(heavy ? "HeavyAttack" : "NormalAttack");

        Debug.Log(heavy ? "Player used Heavy Attack" : "Player used Normal Attack");
        OnAttackStarted?.Invoke(heavy);

        string[] states = heavy ? AnimSync.HeavyAttackStates : AnimSync.LightAttackStates;

        // Sword whoosh, timed to peak on the impact frame.
        StartCoroutine(CombatAudio.SwingOnCue(animator, states,
            heavy ? heavyImpactPoint : normalImpactPoint, heavy, false,
            heavy ? heavyHitDelay : normalHitDelay));

        // Damage lands on the swing's impact frame.
        yield return AnimSync.WaitFor(animator, states,
            heavy ? heavyImpactPoint : normalImpactPoint,
            heavy ? heavyHitDelay : normalHitDelay);

        if (GameManager.IsFighting)
            DamageEnemy(heavy ? heavyAttackDamage : normalAttackDamage, heavy);

        // Stay committed until the swing has (mostly) finished.
        yield return AnimSync.WaitFor(animator, states, recoveryPoint, 0.25f);
        attackRoutine = null;
    }

    void FaceEnemy()
    {
        Transform enemy = GameManager.Instance != null ? GameManager.Instance.enemy : null;
        if (enemy == null) return;

        Vector3 dir = enemy.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f && dir.magnitude <= autoFaceRange)
            transform.rotation = Quaternion.LookRotation(dir);
    }

    void DamageEnemy(float damage, bool heavy)
    {
        if (attackPoint == null) return;

        Collider[] hits = Physics.OverlapSphere(
            attackPoint.position,
            attackRange,
            enemyLayer,
            QueryTriggerInteraction.Ignore
        );

        // One hit per target even if it has several colliders.
        HashSet<Health> damaged = new HashSet<Health>();

        foreach (Collider hit in hits)
        {
            Health enemyHealth = hit.GetComponentInParent<Health>();

            if (enemyHealth != null && enemyHealth != GetComponent<Health>() &&
                damaged.Add(enemyHealth))
            {
                enemyHealth.TakeDamage(damage, heavy);
            }
        }
    }

    /// <summary>Called by GameManager between rounds.</summary>
    public void ResetCombat()
    {
        StopAllCoroutines();
        attackRoutine = null;
        isBlocking = false;
        wasBlocking = false;
        blockStartTime = -10f;
        nextAttackTime = 0f;
    }

    void OnDrawGizmosSelected()
    {
        if (attackPoint == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(attackPoint.position, attackRange);
    }
}

using System;
using UnityEngine;

public class Health : MonoBehaviour
{
    public float maxHealth = 100f;

    [Header("Block")]
    [Tooltip("Damage multiplier when a NORMAL attack is blocked.")]
    public float blockedNormalMultiplier = 0.3f;
    [Tooltip("Damage multiplier when a HEAVY attack is blocked (guard break).")]
    public float blockedHeavyMultiplier = 0.6f;

    private float currentHealth;

    // Fired after damage is applied: (finalDamage, wasBlocked, wasHeavy)
    public event Action<float, bool, bool> OnDamaged;
    // Fired when an attack is completely avoided (dodge i-frames)
    public event Action OnAvoided;
    // Fired when the player parries an attack (timed block): (wasHeavy)
    public event Action<bool> OnParried;


    private PlayerCombat playerCombat;
    private PlayerController playerController;
    private EnemyCombat enemyCombat;

    // Awake (not Start) so health is valid before GameManager.Start reads it.
    void Awake()
    {
        currentHealth = maxHealth;
        playerCombat = GetComponent<PlayerCombat>();
        playerController = GetComponent<PlayerController>();
        enemyCombat = GetComponent<EnemyCombat>();
    }

    public bool IsDead => currentHealth <= 0f;

    public bool IsBlocking =>
        (playerCombat != null && playerCombat.isBlocking) ||
        (enemyCombat != null && enemyCombat.isBlocking);

    // Kept for compatibility with older calls (treated as a normal attack).
    public void TakeDamage(float damage)
    {
        TakeDamage(damage, false);
    }

    public void TakeDamage(float damage, bool heavy)
    {
        // Already dead: ignore further hits.
        if (IsDead)
            return;

        // Dodge gives full invulnerability while it lasts.
        if (playerController != null && playerController.IsDodging)
        {
            OnAvoided?.Invoke();
            Debug.Log(gameObject.name + " dodged the attack");
            return;
        }

        bool blocked = IsBlocking;

        // Parry: the player started blocking just before the hit landed -> no damage,
        // the attacker gets staggered (handled by GameManager via OnParried).
        if (blocked && playerCombat != null && playerCombat.InParryWindow)
        {
            OnParried?.Invoke(heavy);
            return;
        }

        if (blocked)
            damage *= heavy ? blockedHeavyMultiplier : blockedNormalMultiplier;

        currentHealth -= damage;

        if (currentHealth <= 0)
        {
            currentHealth = 0;
            Die();
        }

        OnDamaged?.Invoke(damage, blocked, heavy);

        Debug.Log(gameObject.name + " HP: " + currentHealth +
                  (blocked ? " (blocked)" : ""));
    }

    void Die()
    {
        Debug.Log(gameObject.name + " died");
    }

    public float GetCurrentHealth()
    {
        return currentHealth;
    }

    public float GetHealthPercent()
    {
        return maxHealth > 0f ? currentHealth / maxHealth : 0f;
    }

    public void ResetHealth()
    {
        currentHealth = maxHealth;
    }
}

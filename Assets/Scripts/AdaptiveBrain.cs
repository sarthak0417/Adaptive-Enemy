using UnityEngine;

/// <summary>
/// Learns the player's fighting style and turns it into enemy action weights.
///
/// Two things are tracked with exponentially-decayed counters (recent behaviour
/// matters more than old behaviour, so the enemy keeps re-adapting):
///   1. What the player DOES:      normal attacks, heavy attacks, blocks, dodges
///   2. How the player DEFENDS when the enemy attacks: blocked / dodged / got hit
///
/// The counters are converted into rates (0..1) and used to bias the enemy:
///   player attacks a lot        -> enemy blocks more (reactive + proactive)
///   player blocks enemy attacks -> enemy uses more heavy (guard-break) attacks
///   player dodges enemy attacks -> enemy waits out the dodge, then punishes
///   player gets hit often       -> enemy keeps pressing with fast normal attacks
/// </summary>
[System.Serializable]
public class AdaptiveBrain
{
    [Tooltip("How fast old observations fade (closer to 1 = longer memory).")]
    [Range(0.5f, 0.99f)] public float memoryDecay = 0.9f;

    [Tooltip("How strongly learned behaviour changes the enemy (0 = random enemy).")]
    [Range(0f, 2f)] public float adaptationStrength = 1f;

    // --- Player action counters ---
    [SerializeField] float normalCount, heavyCount, blockCount, dodgeCount;
    // --- Player defence outcome counters (vs enemy attacks) ---
    [SerializeField] float defBlocked, defDodged, defHit;

    public int TotalObservations { get; private set; }

    // ---------------------------------------------------------------- record

    public void RecordPlayerNormal() { DecayActions(); normalCount += 1f; TotalObservations++; }
    public void RecordPlayerHeavy()  { DecayActions(); heavyCount  += 1f; TotalObservations++; }
    public void RecordPlayerBlock()  { DecayActions(); blockCount  += 1f; TotalObservations++; }
    public void RecordPlayerDodge()  { DecayActions(); dodgeCount  += 1f; TotalObservations++; }

    public void RecordDefenceBlocked() { DecayDefence(); defBlocked += 1f; }
    public void RecordDefenceDodged()  { DecayDefence(); defDodged  += 1f; }
    public void RecordDefenceHit()     { DecayDefence(); defHit     += 1f; }

    void DecayActions()
    {
        normalCount *= memoryDecay; heavyCount *= memoryDecay;
        blockCount  *= memoryDecay; dodgeCount *= memoryDecay;
    }

    void DecayDefence()
    {
        defBlocked *= memoryDecay; defDodged *= memoryDecay; defHit *= memoryDecay;
    }

    public void Reset()
    {
        normalCount = heavyCount = blockCount = dodgeCount = 0f;
        defBlocked = defDodged = defHit = 0f;
        TotalObservations = 0;
    }

    // ---------------------------------------------------------------- rates

    float ActionTotal => normalCount + heavyCount + blockCount + dodgeCount;
    float DefenceTotal => defBlocked + defDodged + defHit;

    static float Rate(float x, float total) => total > 0.01f ? x / total : 0f;

    public float NormalRate => Rate(normalCount, ActionTotal);
    public float HeavyRate  => Rate(heavyCount, ActionTotal);
    public float BlockRate  => Rate(blockCount, ActionTotal);
    public float DodgeRate  => Rate(dodgeCount, ActionTotal);
    public float AggressionRate => NormalRate + HeavyRate;

    public float DefBlockRate => Rate(defBlocked, DefenceTotal);
    public float DefDodgeRate => Rate(defDodged, DefenceTotal);
    public float DefHitRate   => Rate(defHit, DefenceTotal);

    // ------------------------------------------------------------- decisions

    public enum EnemyAction { Normal, Heavy, Block, Wait }

    /// <summary>Weighted choice of the enemy's next proactive action.</summary>
    public EnemyAction ChooseAction() => ChooseAction(adaptationStrength);

    /// <summary>k = 0 gives the Classic (non-adaptive) baseline with fixed weights.</summary>
    public EnemyAction ChooseAction(float k)
    {
        float wNormal = 1.0f + k * (1.2f * DefHitRate);
        float wHeavy  = 0.5f + k * (2.0f * DefBlockRate + 0.8f * BlockRate);
        float wBlock  = 0.3f + k * (1.2f * AggressionRate);
        float wWait   = 0.15f + k * (1.5f * DefDodgeRate);

        float total = wNormal + wHeavy + wBlock + wWait;
        float r = Random.value * total;

        if ((r -= wNormal) < 0f) return EnemyAction.Normal;
        if ((r -= wHeavy) < 0f) return EnemyAction.Heavy;
        if ((r -= wBlock) < 0f) return EnemyAction.Block;
        return EnemyAction.Wait;
    }

    /// <summary>
    /// Chance that the enemy blocks in reaction to a player attack it sees
    /// starting. Grows with how often the player uses that attack.
    /// </summary>
    public float ReactiveBlockChance(bool heavy) => ReactiveBlockChance(heavy, adaptationStrength);

    public float ReactiveBlockChance(bool heavy, float k)
    {
        float learned = heavy ? HeavyRate : NormalRate;
        return Mathf.Clamp(0.15f + k * 0.6f * learned, 0f, 0.8f);
    }

    // ---------------------------------------------------------------- report

    public string PlayerStyle()
    {
        if (TotalObservations < 4) return "Observing...";
        if (DodgeRate > 0.35f) return "Evasive (dodges a lot)";
        if (BlockRate > 0.35f) return "Defensive (blocks a lot)";
        if (HeavyRate > NormalRate && HeavyRate > 0.3f) return "Heavy hitter";
        if (AggressionRate > 0.6f) return "Aggressive (spams attacks)";
        return "Balanced";
    }

    public string EnemyCounter()
    {
        if (TotalObservations < 4) return "Default behaviour";
        if (DefDodgeRate > 0.35f) return "Waiting out dodges, then punishing";
        if (DefBlockRate > 0.35f || BlockRate > 0.35f) return "Using guard-breaking heavy attacks";
        if (AggressionRate > 0.6f) return "Blocking more often";
        if (DefHitRate > 0.5f) return "Pressing with fast attacks";
        return "Mixing attacks";
    }

    public string DebugSummary()
    {
        return
            $"Player style: {PlayerStyle()}\n" +
            $"Enemy adapts: {EnemyCounter()}\n" +
            $"Player actions  N {NormalRate:P0}  H {HeavyRate:P0}  B {BlockRate:P0}  D {DodgeRate:P0}\n" +
            $"Vs enemy hits   Blocked {DefBlockRate:P0}  Dodged {DefDodgeRate:P0}  Hit {DefHitRate:P0}";
    }
}

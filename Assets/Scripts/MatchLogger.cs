using System;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

/// <summary>
/// Collects per-round statistics through events (no changes to combat code needed)
/// and writes one CSV row per round, for comparing the Adaptive and Classic enemy.
///
/// Editor: [project folder]/EvaluationLogs/session_*.csv
/// Build:  %USERPROFILE%/AppData/LocalLow/[company]/[product]/EvaluationLogs/
/// </summary>
public class MatchLogger
{
    // ---- per-round counters
    int pLight, pHeavy, pBlocks, pDodges, pHitsLanded, pHitsBlocked;
    int eLight, eHeavy, eBlocks, eReactive, eWaits, eHitsLanded, eBlockedByPlayer, eDodgedByPlayer;
    float dmgToEnemy, dmgToPlayer, roundStart;
    // ---- adaptive AI pipeline (per round)
    int pParries, eCounters, eStaggered;
    int predScored0, predCorrect0, trustScored0, trustCorrect0;
    readonly System.Collections.Generic.Dictionary<string, int> roundSources = new System.Collections.Generic.Dictionary<string, int>();
    AdaptivePredictor predictor;
    int match;

    string filePath;
    public string FilePath => filePath;

    const string Header =
        "session,timestamp,match,mode,round,winner,duration_s,dmg_to_enemy,dmg_to_player,player_hp_left,enemy_hp_left," +
        "p_light,p_heavy,p_blocks,p_dodges,p_hits_landed,p_hits_blocked_by_enemy," +
        "e_light,e_heavy,e_blocks,e_reactive_blocks,e_waits,e_hits_landed,e_hits_blocked_by_player,e_hits_dodged_by_player," +
        "detected_style,enemy_counter," +
        "p_parries,e_counters,e_staggered,ai_online,pred_scored,pred_correct,pred_accuracy," +
        "trusted_scored,trusted_correct,trusted_accuracy,main_source,run,levels_cleared";

    public void Attach(PlayerCombat pc, PlayerController ctrl, Health playerHealth, Health enemyHealth, EnemyCombat ec)
    {
        if (pc != null)
        {
            pc.OnAttackStarted += heavy => { if (GameManager.IsFighting) { if (heavy) pHeavy++; else pLight++; } };
            pc.OnBlockStarted += () => { if (GameManager.IsFighting) pBlocks++; };
        }
        if (ctrl != null) ctrl.OnDodged += () => { if (GameManager.IsFighting) pDodges++; };

        if (enemyHealth != null)
            enemyHealth.OnDamaged += (dmg, blocked, heavy) =>
            {
                dmgToEnemy += dmg;
                if (blocked) pHitsBlocked++; else pHitsLanded++;
            };
        if (playerHealth != null)
        {
            playerHealth.OnDamaged += (dmg, blocked, heavy) => dmgToPlayer += dmg;
            playerHealth.OnParried += heavy => { if (GameManager.IsFighting) pParries++; };
        }

        if (ec != null)
        {
            ec.OnAction += a =>
            {
                if (!GameManager.IsFighting) return;
                switch (a)
                {
                    case "light": eLight++; break;
                    case "heavy": eHeavy++; break;
                    case "block": eBlocks++; break;
                    case "reactive_block": eReactive++; break;
                    case "wait": eWaits++; break;
                    case "counter": eCounters++; break;
                    case "staggered": eStaggered++; break;
                }
            };
            ec.OnDefence += d =>
            {
                switch (d)
                {
                    case "blocked": eBlockedByPlayer++; break;
                    case "dodged": eDodgedByPlayer++; break;
                    case "hit": eHitsLanded++; break;
                }
            };
        }
    }

    public void AttachPredictor(AdaptivePredictor p)
    {
        predictor = p;
        p.OnPrediction += r =>
        {
            if (!GameManager.IsFighting || r == null) return;
            string k = r.source ?? "?";
            roundSources.TryGetValue(k, out int c);
            roundSources[k] = c + 1;
        };
    }

    public void BeginMatch() => match++;

    public void BeginRound()
    {
        pLight = pHeavy = pBlocks = pDodges = pHitsLanded = pHitsBlocked = 0;
        eLight = eHeavy = eBlocks = eReactive = eWaits = eHitsLanded = eBlockedByPlayer = eDodgedByPlayer = 0;
        dmgToEnemy = dmgToPlayer = 0f;
        roundStart = Time.time;
        pParries = eCounters = eStaggered = 0;
        roundSources.Clear();
        if (predictor != null)
        {
            predScored0 = predictor.Scored; predCorrect0 = predictor.Correct;
            trustScored0 = predictor.TrustedScored; trustCorrect0 = predictor.TrustedCorrect;
        }
    }

    public void EndRound(string mode, int round, bool playerWon, Health player, Health enemy, AdaptiveBrain brain)
    {
        try
        {
            EnsureFile();
            var c = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append(Path.GetFileNameWithoutExtension(filePath)).Append(',')
              .Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", c)).Append(',')
              .Append(match).Append(',').Append(mode).Append(',').Append(round).Append(',')
              .Append(playerWon ? "player" : "enemy").Append(',')
              .Append((Time.time - roundStart).ToString("F1", c)).Append(',')
              .Append(dmgToEnemy.ToString("F0", c)).Append(',').Append(dmgToPlayer.ToString("F0", c)).Append(',')
              .Append(player.GetCurrentHealth().ToString("F0", c)).Append(',').Append(enemy.GetCurrentHealth().ToString("F0", c)).Append(',')
              .Append(pLight).Append(',').Append(pHeavy).Append(',').Append(pBlocks).Append(',').Append(pDodges).Append(',')
              .Append(pHitsLanded).Append(',').Append(pHitsBlocked).Append(',')
              .Append(eLight).Append(',').Append(eHeavy).Append(',').Append(eBlocks).Append(',').Append(eReactive).Append(',')
              .Append(eWaits).Append(',').Append(eHitsLanded).Append(',').Append(eBlockedByPlayer).Append(',').Append(eDodgedByPlayer).Append(',')
              .Append(Quote(brain != null ? brain.PlayerStyle() : "")).Append(',')
              .Append(Quote(brain != null ? brain.EnemyCounter() : ""));
            AppendAi(sb, c);
            File.AppendAllText(filePath, sb.ToString() + "\n");
        }
        catch (Exception e)
        {
            Debug.LogWarning("[MatchLogger] Could not write log: " + e.Message);
        }
    }

    void AppendAi(StringBuilder sb, CultureInfo c)
    {
        int ps = 0, pc = 0, ts = 0, tc = 0;
        if (predictor != null)
        {
            ps = Mathf.Max(0, predictor.Scored - predScored0);
            pc = Mathf.Max(0, predictor.Correct - predCorrect0);
            ts = Mathf.Max(0, predictor.TrustedScored - trustScored0);
            tc = Mathf.Max(0, predictor.TrustedCorrect - trustCorrect0);
        }
        string main = "";
        int best = 0;
        foreach (var kv in roundSources) if (kv.Value > best) { best = kv.Value; main = kv.Key; }

        sb.Append(',').Append(pParries).Append(',').Append(eCounters).Append(',').Append(eStaggered).Append(',')
          .Append(predictor != null && predictor.Online ? 1 : 0).Append(',')
          .Append(ps).Append(',').Append(pc).Append(',').Append(ps > 0 ? ((float)pc / ps).ToString("F3", c) : "").Append(',')
          .Append(ts).Append(',').Append(tc).Append(',').Append(ts > 0 ? ((float)tc / ts).ToString("F3", c) : "").Append(',')
          .Append(main).Append(',')
          .Append(predictor != null ? predictor.Run : 0).Append(',')
          .Append(predictor != null ? predictor.LevelsCleared : 0);
    }

    void EnsureFile()
    {
        if (filePath != null) return;
        string dir = Application.isEditor
            ? Path.Combine(Directory.GetParent(Application.dataPath).FullName, "EvaluationLogs")
            : Path.Combine(Application.persistentDataPath, "EvaluationLogs");
        Directory.CreateDirectory(dir);
        filePath = Path.Combine(dir, "session_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".csv");
        File.WriteAllText(filePath, Header + "\n");
    }

    static string Quote(string s) => "\"" + s.Replace("\"", "'") + "\"";
}

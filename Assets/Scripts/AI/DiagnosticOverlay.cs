using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Developer diagnostic overlay (SRS 3.1) - press F1 in game.
/// Shows live what the AI pipeline is doing, for testing and for the project review:
/// backend status and round-trip latency, the last action sent, the predicted next
/// action with its source tier, whether it is trusted (3-repetition rule), the counter
/// the boss chose, and the live prediction accuracy against chance (12.5 %).
/// </summary>
public class DiagnosticOverlay : MonoBehaviour
{
    public KeyCode toggleKey = KeyCode.F1;

    GameManager gm;
    EnemyCombat enemy;
    GameObject panel;
    TextMeshProUGUI text;
    readonly StringBuilder sb = new StringBuilder();
    float refresh;

    public void Init(GameManager manager)
    {
        gm = manager;
        enemy = gm.enemy != null ? gm.enemy.GetComponent<EnemyCombat>() : null;

        var canvasGO = new GameObject("Diagnostic Overlay", typeof(RectTransform));
        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 80;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        panel = new GameObject("Panel", typeof(RectTransform));
        panel.transform.SetParent(canvasGO.transform, false);
        var r = (RectTransform)panel.transform;
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(1, 0);
        r.anchoredPosition = new Vector2(-40, 40);
        r.sizeDelta = new Vector2(620, 430);
        var bg = panel.AddComponent<Image>();
        bg.color = new Color(0.02f, 0.025f, 0.035f, 0.88f);
        bg.raycastTarget = false;

        var tgo = new GameObject("Text", typeof(RectTransform));
        tgo.transform.SetParent(panel.transform, false);
        var tr = (RectTransform)tgo.transform;
        tr.anchorMin = Vector2.zero;
        tr.anchorMax = Vector2.one;
        tr.offsetMin = new Vector2(20, 16);
        tr.offsetMax = new Vector2(-20, -16);
        text = tgo.AddComponent<TextMeshProUGUI>();
        text.fontSize = 19;
        text.alignment = TextAlignmentOptions.TopLeft;
        text.color = new Color(0.92f, 0.9f, 0.85f);
        text.richText = true;
        text.raycastTarget = false;

        panel.SetActive(false);
    }

    void Update()
    {
        if (panel == null) return;
        if (Input.GetKeyDown(toggleKey) && !GameUI.TypingInField) panel.SetActive(!panel.activeSelf);
        if (!panel.activeSelf) return;

        refresh -= Time.unscaledDeltaTime;
        if (refresh > 0f) return;
        refresh = 0.1f;
        text.text = Build();
    }

    string Build()
    {
        sb.Clear();
        sb.Append("<b><color=#E0B25A>AI DIAGNOSTICS</color></b>   <size=15><color=#A9A294>F1 to hide</color></size>\n");

        AdaptivePredictor p = gm.Predictor;
        if (!gm.EnemyIsAdaptive)
        {
            sb.Append("<color=#A9A294>Classic enemy: AI pipeline is off.\nNo telemetry, predictions or counters - pick ADAPTIVE in Match Setup.</color>");
            return sb.ToString();
        }
        if (p == null)
        {
            sb.Append("AI pipeline disabled (GameManager > Enable Ai Pipeline).");
            return sb.ToString();
        }

        sb.Append("Backend: ").Append(p.Online ? "<color=#4FBF7A>ONLINE</color>" : "<color=#E8A33D>OFFLINE</color>")
          .Append(p.Online && p.LastLatencyMs >= 0f ? $"   round-trip {p.LastLatencyMs:0} ms" : "").Append('\n');
        sb.Append("Player: ").Append(p.Username).Append("   run ").Append(p.Run)
          .Append("   arenas cleared ").Append(p.LevelsCleared)
          .Append("   Tier 2 model: ").Append(p.ModelReady ? "ready" : "not yet").Append('\n');
        sb.Append("Actions this run: ").Append(p.ActionsThisRun)
          .Append("   last: <b>").Append(p.LastAction ?? "-").Append("</b>\n\n");

        PredictionResult c = p.Current;
        if (c == null)
        {
            sb.Append("Prediction: waiting for the first action...\n");
        }
        else
        {
            sb.Append("Predicted next: <b><color=#8FB7FF>").Append(c.predicted_action).Append("</color></b>\n");
            sb.Append("Source: <b>").Append(SourceLabel(c)).Append("</b>");
            if (c.support > 0) sb.Append("   habit seen x").Append(c.support);
            if (c.confidence > 0f) sb.Append($"   conf {c.confidence:0.00}");
            sb.Append('\n');
            sb.Append("Trusted (boss may counter): ")
              .Append(c.trusted ? "<color=#4FBF7A>YES</color>" : "<color=#A9A294>no - not a habit yet</color>").Append('\n');
            if (!c.offline && c.server_ms > 0f) sb.Append($"Server time {c.server_ms:0.0} ms\n");
        }

        if (enemy != null)
        {
            bool recent = Time.time - enemy.LastCounterTime < 3f;
            sb.Append("\nBoss counter: ")
              .Append(recent ? "<b><color=#D9534F>" + enemy.LastCounter + "</color></b>" : "<color=#A9A294>" + enemy.LastCounter + "</color>")
              .Append(enemy.adaptive ? "" : "   (Classic enemy: counters off)").Append('\n');
        }

        if (p.Scored > 0)
        {
            sb.Append($"\nAccuracy this run: <b>{100f * p.Correct / p.Scored:0.0}%</b> of {p.Scored}   (chance 12.5%)\n");
            if (p.TrustedScored > 0)
                sb.Append($"When trusted: <b>{100f * p.TrustedCorrect / p.TrustedScored:0.0}%</b> of {p.TrustedScored}\n");
        }

        sb.Append("\n<size=15><color=#A9A294>").Append(p.Status).Append("</color></size>");
        return sb.ToString();
    }

    static string SourceLabel(PredictionResult c)
    {
        switch (c.source)
        {
            case "sklearn": return "Tier 2 decision tree (" + c.engine + ")";
            case "tally": return "Tier 1 tally, " + c.engine + " (server)";
            case "local_tally": return "Tier 1 tally, " + c.engine + " (local, offline)";
            case "onnx_global": return "Tier 2 global model (boss_model.onnx)";
            case "mode": return "Most frequent action (fallback)";
            case "baseline": return "Tier 0 static matrix (server)";
            case "tier0": return "Tier 0 static matrix (local, offline)";
            default: return c.source;
        }
    }
}

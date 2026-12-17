using System;

/// <summary>
/// The fixed 8-action vocabulary (SRS 2.2) - identical strings and order in Unity,
/// the database and the models (Backend/app/vocab.py). Alphabetical order = the
/// one-hot feature order and the decision tree's class order.
/// </summary>
public static class ActionVocab
{
    public const string Block = "block";
    public const string Dodge = "dodge";
    public const string HeavyAttack = "heavy_attack";
    public const string LightAttack = "light_attack";
    public const string MoveBack = "move_back";
    public const string MoveForward = "move_forward";
    public const string MoveLeft = "move_left";
    public const string MoveRight = "move_right";

    public static readonly string[] All =
        { Block, Dodge, HeavyAttack, LightAttack, MoveBack, MoveForward, MoveLeft, MoveRight };

    public static int IndexOf(string action) => Array.IndexOf(All, action);
    public static bool IsValid(string action) => IndexOf(action) >= 0;
    public static bool IsMove(string action) => action != null && action.StartsWith("move_");
}

/// <summary>
/// Tier 0 - static hand-crafted transition matrix (same numbers as Backend/app/baseline.py).
/// Zero memory: the control condition, and the fallback when nothing better is available.
/// </summary>
public static class Tier0Baseline
{
    // Rows = previous action, columns = next action, both in ActionVocab.All order.
    static readonly float[,] Matrix =
    {
        { 0.15f, 0.10f, 0.10f, 0.35f, 0.10f, 0.10f, 0.05f, 0.05f },   // block
        { 0.05f, 0.15f, 0.25f, 0.25f, 0.05f, 0.15f, 0.05f, 0.05f },   // dodge
        { 0.15f, 0.20f, 0.10f, 0.15f, 0.20f, 0.05f, 0.075f, 0.075f }, // heavy_attack
        { 0.10f, 0.10f, 0.15f, 0.40f, 0.05f, 0.10f, 0.05f, 0.05f },   // light_attack
        { 0.15f, 0.10f, 0.05f, 0.05f, 0.25f, 0.25f, 0.075f, 0.075f }, // move_back
        { 0.05f, 0.05f, 0.15f, 0.40f, 0.05f, 0.20f, 0.05f, 0.05f },   // move_forward
        { 0.05f, 0.05f, 0.10f, 0.25f, 0.05f, 0.15f, 0.15f, 0.20f },   // move_left
        { 0.05f, 0.05f, 0.10f, 0.25f, 0.05f, 0.15f, 0.20f, 0.15f },   // move_right
    };

    public static string Predict(string previous, out float probability)
    {
        int row = ActionVocab.IndexOf(previous);
        if (row < 0) { probability = 1f / 8f; return ActionVocab.LightAttack; }
        int best = 0;
        for (int c = 1; c < 8; c++) if (Matrix[row, c] > Matrix[row, best]) best = c;
        probability = Matrix[row, best];
        return ActionVocab.All[best];
    }
}

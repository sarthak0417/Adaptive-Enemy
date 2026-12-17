using System.Collections.Generic;

/// <summary>
/// Tier 1 In-Run Tally Predictor - C# mirror of Backend/app/tally.py, used when the
/// backend is offline (and for side-by-side checks). Same rules:
///   bigram (A[t-2], A[t-1]) then unigram (A[t-1]) back-off;
///   a habit is trusted only when the same continuation happened >= 3 times
///   (3-Repetition Habit Rule) and is at least half of what followed that context.
/// Memory is for the current run only; Reset() on defeat / new run.
/// </summary>
public class LocalTally
{
    public int minCount = 3;
    public float minShare = 0.5f;

    readonly Dictionary<string, Dictionary<string, int>> bigram = new Dictionary<string, Dictionary<string, int>>();
    readonly Dictionary<string, Dictionary<string, int>> unigram = new Dictionary<string, Dictionary<string, int>>();
    readonly Dictionary<string, int> counts = new Dictionary<string, int>();
    readonly List<string> history = new List<string>();

    public int Count => history.Count;
    public string Last => history.Count > 0 ? history[history.Count - 1] : null;

    public void Observe(string action)
    {
        int n = history.Count;
        if (n >= 1) Bump(unigram, history[n - 1], action);
        if (n >= 2) Bump(bigram, history[n - 2] + "|" + history[n - 1], action);
        history.Add(action);
        counts.TryGetValue(action, out int c);
        counts[action] = c + 1;
    }

    public void Reset()
    {
        bigram.Clear(); unigram.Clear(); counts.Clear(); history.Clear();
    }

    /// <summary>True if a trusted habit exists. context = "bigram"/"unigram", support = habit count.</summary>
    public bool TryPredict(out string action, out string context, out int support, out float confidence)
    {
        int n = history.Count;
        if (n >= 2 && Pick(bigram, history[n - 2] + "|" + history[n - 1], out action, out support, out confidence))
        { context = "bigram"; return true; }
        if (n >= 1 && Pick(unigram, history[n - 1], out action, out support, out confidence))
        { context = "unigram"; return true; }
        action = null; context = null; support = 0; confidence = 0f;
        return false;
    }

    public string Mode()
    {
        string best = null; int bestN = 0;
        foreach (var kv in counts) if (kv.Value > bestN) { best = kv.Key; bestN = kv.Value; }
        return best;
    }

    bool Pick(Dictionary<string, Dictionary<string, int>> table, string key, out string action, out int support, out float confidence)
    {
        action = null; support = 0; confidence = 0f;
        if (!table.TryGetValue(key, out var next)) return false;
        int total = 0, best = 0;
        foreach (var kv in next)
        {
            total += kv.Value;
            if (kv.Value > best) { best = kv.Value; action = kv.Key; }
        }
        if (best < minCount || (float)best / total < minShare) { action = null; return false; }
        support = best;
        confidence = (float)best / total;
        return true;
    }

    static void Bump(Dictionary<string, Dictionary<string, int>> table, string key, string action)
    {
        if (!table.TryGetValue(key, out var next)) table[key] = next = new Dictionary<string, int>();
        next.TryGetValue(action, out int c);
        next[action] = c + 1;
    }
}

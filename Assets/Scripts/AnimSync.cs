using System.Collections;
using UnityEngine;

/// <summary>
/// Syncs gameplay to animation progress instead of fixed timers, so damage
/// lands on the actual impact frame of each swing, whatever the clip length
/// or playback speed.
/// </summary>
public static class AnimSync
{
    public static readonly string[] LightAttackStates = { "Normal Attack", "NormalAttack", "Light Attack" };
    public static readonly string[] HeavyAttackStates = { "Heavy Attack", "HeavyAttack" };

    /// <summary>
    /// Waits until the animator is in one of <paramref name="states"/> and has
    /// reached <paramref name="normalizedTime"/> (0..1 of the clip).
    /// Falls back to <paramref name="fallbackSeconds"/> if the state never starts.
    /// </summary>
    public static IEnumerator WaitFor(Animator animator, string[] states, float normalizedTime, float fallbackSeconds)
    {
        if (animator == null || !animator.isActiveAndEnabled)
        {
            yield return new WaitForSeconds(fallbackSeconds);
            yield break;
        }

        float start = Time.time;
        bool entered = false;

        while (true)
        {
            AnimatorStateInfo cur = animator.GetCurrentAnimatorStateInfo(0);
            bool inCur = Matches(cur, states);

            if (inCur)
            {
                entered = true;
                if (cur.normalizedTime >= normalizedTime) yield break;
            }
            else if (animator.IsInTransition(0))
            {
                AnimatorStateInfo next = animator.GetNextAnimatorStateInfo(0);
                if (Matches(next, states))
                {
                    entered = true;
                    if (next.normalizedTime >= normalizedTime) yield break;
                }
                else if (entered) yield break;   // already transitioning out
            }
            else if (entered)
            {
                yield break;                     // left the state early (interrupted)
            }

            float elapsed = Time.time - start;
            if (!entered && elapsed > 0.3f)
            {
                // State never started (e.g. renamed): use the timer instead.
                float rest = fallbackSeconds - elapsed;
                if (rest > 0f) yield return new WaitForSeconds(rest);
                yield break;
            }
            if (elapsed > 6f) yield break;       // safety net

            yield return null;
        }
    }

    static bool Matches(AnimatorStateInfo info, string[] states)
    {
        foreach (string s in states)
            if (info.IsName(s)) return true;
        return false;
    }
}

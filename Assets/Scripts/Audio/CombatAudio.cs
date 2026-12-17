using System;
using System.Collections;
using UnityEngine;

/// <summary>
/// Weapon sounds for both fighters (replaces the old Sfx swing/hit/block sounds).
///  - Player: one-handed sword -> quick, bright whooshes.
///  - Enemy: two-handed sword -> slower, deeper whooshes with a low "vwoom", heavier impacts.
/// Swings are timed to the animation so the whoosh peaks on the impact frame
/// (see <see cref="SwingOnCue"/>), not when the button is pressed.
/// Each sound has several variations and small pitch changes so repeats don't grate.
/// </summary>
public static class CombatAudio
{
    public enum Kind
    {
        PlayerSwingLight, PlayerSwingHeavy, EnemySwingLight, EnemySwingHeavy,
        PlayerHitsLight, PlayerHitsHeavy, EnemyHitsLight, EnemyHitsHeavy,
        Block, GuardBreak
    }

    public static float Volume = 0.9f;

    const int Variations = 3;
    static AudioClip[][] clips;
    static float[] peakTime;                 // seconds from clip start to the loudest point (swings)
    static int[] lastVariation;
    static AudioSource[] pool;
    static int poolIndex;

    // Relative loudness per kind (mix balance).
    static readonly float[] Gain = { 0.55f, 0.75f, 0.65f, 0.85f, 0.85f, 1.0f, 0.9f, 1.0f, 0.7f, 0.9f };

    /// <summary>Build all clips up front (called at game start) so the first swing doesn't hitch.</summary>
    public static void Prewarm() => Init();

    static void Init()
    {
        if (pool != null && pool[0] != null) return;

        var go = new GameObject("CombatAudio");
        UnityEngine.Object.DontDestroyOnLoad(go);
        pool = new AudioSource[10];
        for (int i = 0; i < pool.Length; i++)
        {
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;
            pool[i] = s;
        }

        int kinds = Enum.GetValues(typeof(Kind)).Length;
        clips = new AudioClip[kinds][];
        peakTime = new float[kinds];
        lastVariation = new int[kinds];

        // dur, fStart, fPeak, fEnd, peakAt, q, sub, flutter
        Build(Kind.PlayerSwingLight, 0.24, 0.55, s => AttackSynth.Whoosh(0.24, 900, 3200, 1400, 0.55, 2.2, 0.0, 0, s));
        Build(Kind.PlayerSwingHeavy, 0.42, 0.60, s => AttackSynth.Whoosh(0.42, 500, 2200, 700, 0.60, 1.8, 0.4, 0, s));
        Build(Kind.EnemySwingLight, 0.36, 0.58, s => AttackSynth.Whoosh(0.36, 380, 1600, 520, 0.58, 1.6, 0.6, 22, s));
        Build(Kind.EnemySwingHeavy, 0.58, 0.62, s => AttackSynth.Whoosh(0.58, 260, 1200, 360, 0.62, 1.4, 1.0, 16, s));

        Build(Kind.PlayerHitsLight, 0, 0, s => AttackSynth.Hit(false, 0.0, s));
        Build(Kind.PlayerHitsHeavy, 0, 0, s => AttackSynth.Hit(true, 0.2, s));
        Build(Kind.EnemyHitsLight, 0, 0, s => AttackSynth.Hit(false, 0.7, s));
        Build(Kind.EnemyHitsHeavy, 0, 0, s => AttackSynth.Hit(true, 1.0, s));

        Build(Kind.Block, 0, 0, s => AttackSynth.Clash(false, s));
        Build(Kind.GuardBreak, 0, 0, s => AttackSynth.Clash(true, s));
    }

    static void Build(Kind kind, double dur, double peakAt, Func<int, float[]> make)
    {
        var set = new AudioClip[Variations];
        for (int v = 0; v < Variations; v++)
        {
            float[] data = make(1000 + (int)kind * 17 + v * 101);
            set[v] = AudioClip.Create(kind + "_" + v, data.Length, 1, MusicSynth.Rate, false);
            set[v].SetData(data, 0);
        }
        clips[(int)kind] = set;
        peakTime[(int)kind] = (float)(dur * peakAt);
        lastVariation[(int)kind] = -1;
    }

    public static void Play(Kind kind, float volume = 1f)
    {
        Init();
        AudioClip[] set = clips[(int)kind];
        int v = UnityEngine.Random.Range(0, set.Length);
        if (v == lastVariation[(int)kind]) v = (v + 1) % set.Length;    // never the same one twice
        lastVariation[(int)kind] = v;

        AudioSource src = pool[poolIndex];
        poolIndex = (poolIndex + 1) % pool.Length;
        src.pitch = UnityEngine.Random.Range(0.95f, 1.05f);
        src.PlayOneShot(set[v], volume * Gain[(int)kind] * Volume * Sfx.Volume);
    }

    /// <summary>Plays a swing whoosh so its loudest point lands on the attack's impact frame.</summary>
    public static IEnumerator SwingOnCue(Animator animator, string[] states, float impactPoint, bool heavy, bool enemy, float fallbackDelay)
    {
        Init();
        Kind kind = enemy ? (heavy ? Kind.EnemySwingHeavy : Kind.EnemySwingLight)
                          : (heavy ? Kind.PlayerSwingHeavy : Kind.PlayerSwingLight);
        float lead = peakTime[(int)kind];
        float start = Time.time;
        bool entered = false;

        while (animator != null && animator.isActiveAndEnabled && Time.time - start < 4f)
        {
            AnimatorStateInfo info = animator.GetCurrentAnimatorStateInfo(0);
            bool found = Matches(info, states);
            if (!found && animator.IsInTransition(0))
            {
                info = animator.GetNextAnimatorStateInfo(0);
                found = Matches(info, states);
            }

            if (!found && entered) yield break;                          // swing was interrupted: stay silent

            if (found)
            {
                entered = true;
                float leadNorm = lead / Mathf.Max(0.05f, info.length);   // length includes the state speed
                if (info.normalizedTime >= impactPoint - leadNorm)
                {
                    Play(kind);
                    yield break;
                }
            }
            else if (Time.time - start > 0.3f)
            {
                break;                                                    // state never started: use the timer
            }
            yield return null;
        }

        float rest = fallbackDelay - lead - (Time.time - start);
        if (rest > 0f) yield return new WaitForSeconds(rest);
        Play(kind);
    }

    static bool Matches(AnimatorStateInfo info, string[] states)
    {
        foreach (string s in states)
            if (info.IsName(s)) return true;
        return false;
    }
}

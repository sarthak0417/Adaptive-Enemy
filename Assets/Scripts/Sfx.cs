using UnityEngine;

public enum SfxType { Swing, HeavySwing, Hit, HeavyHit, Block, GuardBreak, Dodge, Click, Bell, Win, Lose }

/// <summary>
/// Procedurally generated sound effects, so the game has audio without any
/// sound files. Replace with real clips later if you like.
/// </summary>
public static class Sfx
{
    const int Rate = 44100;
    static AudioSource source;
    static AudioClip[] clips;

    public static float Volume = 0.8f;

    static void Init()
    {
        if (source != null) return;

        GameObject go = new GameObject("SFX");
        Object.DontDestroyOnLoad(go);
        source = go.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f;

        clips = new AudioClip[System.Enum.GetValues(typeof(SfxType)).Length];
        clips[(int)SfxType.Swing]      = Noise("swing", 0.16f, 0.5f, 2600f, 900f);
        clips[(int)SfxType.HeavySwing] = Noise("heavyswing", 0.28f, 0.6f, 1500f, 400f);
        clips[(int)SfxType.Hit]        = Thump("hit", 0.14f, 140f, 0.55f);
        clips[(int)SfxType.HeavyHit]   = Thump("heavyhit", 0.25f, 90f, 0.8f);
        clips[(int)SfxType.Block]      = Metal("block", 0.22f, 900f, 0.5f);
        clips[(int)SfxType.GuardBreak] = Metal("guardbreak", 0.4f, 520f, 0.75f);
        clips[(int)SfxType.Dodge]      = Noise("dodge", 0.2f, 0.35f, 1200f, 2400f);
        clips[(int)SfxType.Click]      = Tone("click", 0.05f, 1400f, 0.25f);
        clips[(int)SfxType.Bell]       = Metal("bell", 1.0f, 660f, 0.45f);
        clips[(int)SfxType.Win]        = Arp("win", new[] { 523f, 659f, 784f, 1046f }, 0.12f);
        clips[(int)SfxType.Lose]       = Arp("lose", new[] { 392f, 330f, 262f, 196f }, 0.16f);
    }

    public static void Play(SfxType type, float volume = 1f)
    {
        Init();
        AudioClip c = clips[(int)type];
        if (c == null) return;
        source.pitch = Random.Range(0.93f, 1.07f);
        source.PlayOneShot(c, volume * Volume);
    }

    // ---------------------------------------------------------- synthesis

    static AudioClip Make(string name, float[] data)
    {
        AudioClip c = AudioClip.Create(name, data.Length, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }

    // Filtered noise with a sweeping cutoff (whooshes).
    static AudioClip Noise(string name, float dur, float vol, float f0, float f1)
    {
        int n = (int)(dur * Rate);
        float[] d = new float[n];
        float lp = 0f;
        var rng = new System.Random(name.GetHashCode());
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / n;
            float cutoff = Mathf.Lerp(f0, f1, t);
            float a = Mathf.Clamp01(2f * Mathf.PI * cutoff / Rate);
            float white = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += a * (white - lp);
            float env = Mathf.Sin(Mathf.PI * t) * (1f - t * 0.3f);
            d[i] = lp * env * vol * 2.2f;
        }
        return Make(name, d);
    }

    // Low sine drop + noise burst (body hits).
    static AudioClip Thump(string name, float dur, float freq, float vol)
    {
        int n = (int)(dur * Rate);
        float[] d = new float[n];
        var rng = new System.Random(name.GetHashCode());
        float phase = 0f;
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float k = (float)i / n;
            float f = freq * (1.6f - 0.8f * k);
            phase += 2f * Mathf.PI * f / Rate;
            float env = Mathf.Exp(-k * 7f);
            float noise = (float)(rng.NextDouble() * 2.0 - 1.0) * Mathf.Exp(-t * 60f);
            d[i] = (Mathf.Sin(phase) * 0.9f + noise * 0.5f) * env * vol;
        }
        return Make(name, d);
    }

    // Inharmonic partials (metal clang / bell).
    static AudioClip Metal(string name, float dur, float freq, float vol)
    {
        int n = (int)(dur * Rate);
        float[] d = new float[n];
        float[] ratios = { 1f, 2.76f, 5.4f, 8.93f };
        float[] amps = { 1f, 0.6f, 0.35f, 0.2f };
        for (int i = 0; i < n; i++)
        {
            float t = (float)i / Rate;
            float k = (float)i / n;
            float s = 0f;
            for (int p = 0; p < ratios.Length; p++)
                s += Mathf.Sin(2f * Mathf.PI * freq * ratios[p] * t) * amps[p] * Mathf.Exp(-k * (3f + p * 2f));
            float attack = Mathf.Clamp01(t * 400f);
            d[i] = s * 0.45f * attack * vol;
        }
        return Make(name, d);
    }

    static AudioClip Tone(string name, float dur, float freq, float vol)
    {
        int n = (int)(dur * Rate);
        float[] d = new float[n];
        for (int i = 0; i < n; i++)
        {
            float k = (float)i / n;
            d[i] = Mathf.Sin(2f * Mathf.PI * freq * i / Rate) * (1f - k) * vol;
        }
        return Make(name, d);
    }

    static AudioClip Arp(string name, float[] notes, float step)
    {
        int per = (int)(step * Rate);
        int n = per * notes.Length + Rate / 3;
        float[] d = new float[n];
        for (int j = 0; j < notes.Length; j++)
        {
            for (int i = 0; i < n - j * per; i++)
            {
                float t = (float)i / Rate;
                float env = Mathf.Exp(-t * 5f) * Mathf.Clamp01(t * 200f);
                float s = Mathf.Sin(2f * Mathf.PI * notes[j] * t) + 0.3f * Mathf.Sin(4f * Mathf.PI * notes[j] * t);
                d[j * per + i] += s * env * 0.18f;
            }
        }
        return Make(name, d);
    }
}

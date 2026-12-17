using System;

/// <summary>
/// Generates the game's music and ambience in code (no audio files needed).
/// Pure math, no Unity API, so it can run on a background thread.
/// Every track is written into a circular buffer, so notes that ring past the
/// end wrap to the start and the loop is seamless.
/// </summary>
public static class MusicSynth
{
    public const int Rate = 44100;

    // ------------------------------------------------------------------ tracks

    /// <summary>Battle theme: D minor, 112 BPM, 8 bars, taiko drums + bass + strings + plucked ostinato.</summary>
    public static float[] Combat()
    {
        const double bpm = 112;
        double beat = 60.0 / bpm;
        int bars = 8;
        var buf = new float[(int)(bars * 4 * beat * Rate)];
        var rng = new Random(7);

        // i - VI - VII - v - i - VI - iv - V   (Dm Bb C Am Dm Bb Gm A)
        int[] roots = { 50, 46, 48, 45, 50, 46, 43, 45 };
        int[][] chords =
        {
            new[] { 0, 3, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 }, new[] { 0, 3, 7 },
            new[] { 0, 3, 7 }, new[] { 0, 4, 7 }, new[] { 0, 3, 7 }, new[] { 0, 4, 7 },
        };

        for (int bar = 0; bar < bars; bar++)
        {
            double t0 = bar * 4 * beat;
            int root = roots[bar];
            int[] ch = chords[bar];

            // Strings pad (one bar, slow attack).
            foreach (int iv in ch) Pad(buf, t0, Midi(root + 12 + iv), 4 * beat, 0.075f, 0.25);
            Pad(buf, t0, Midi(root), 4 * beat, 0.05f, 0.25);

            // Bass: driving eighths with an octave jump.
            for (int e = 0; e < 8; e++)
            {
                int n = (e == 3 || e == 7) ? root : root - 12;
                Bass(buf, t0 + e * beat * 0.5, Midi(n), beat * 0.45, e % 2 == 0 ? 0.30f : 0.22f);
            }

            // Plucked ostinato in sixteenths over chord tones (up an octave).
            int[] pattern = { 0, 1, 2, 1, 0, 2, 1, 2, 0, 1, 2, 1, 2, 1, 0, 1 };
            for (int s = 0; s < 16; s++)
            {
                int iv = ch[pattern[s]] + (s >= 8 && bar % 2 == 1 ? 12 : 0);
                Pluck(buf, t0 + s * beat * 0.25, Midi(root + 24 + iv), 0.35, s % 4 == 0 ? 0.20f : 0.13f, rng);
            }

            // Drums.
            for (int b = 0; b < 4; b++)
            {
                double tb = t0 + b * beat;
                if (b == 0 || b == 2) Kick(buf, tb, 0.85f);
                if (b == 1 || b == 3) Clap(buf, tb, 0.32f, rng);
                Hat(buf, tb + beat * 0.5, 0.10f, rng);
                Hat(buf, tb, 0.06f, rng);
            }
            Taiko(buf, t0 + 2.5 * beat, 160, 0.45f, rng);
            if (bar % 2 == 1)
            {
                // Fill at the end of every second bar.
                Taiko(buf, t0 + 3.0 * beat, 190, 0.40f, rng);
                Taiko(buf, t0 + 3.5 * beat, 150, 0.45f, rng);
                Taiko(buf, t0 + 3.75 * beat, 130, 0.50f, rng);
            }
        }

        Master(buf, 0.85f);
        return buf;
    }

    /// <summary>Menu theme: calm D minor, 72 BPM, 8 bars, strings + soft harp arpeggio + low pulse.</summary>
    public static float[] Menu()
    {
        const double bpm = 72;
        double beat = 60.0 / bpm;
        int bars = 8;
        var buf = new float[(int)(bars * 4 * beat * Rate)];
        var rng = new Random(3);

        // Dm - Bb - F - C - Dm - Gm - Bb - A
        int[] roots = { 50, 46, 41, 48, 50, 43, 46, 45 };
        int[][] chords =
        {
            new[] { 0, 3, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 },
            new[] { 0, 3, 7 }, new[] { 0, 3, 7 }, new[] { 0, 4, 7 }, new[] { 0, 4, 7 },
        };

        for (int bar = 0; bar < bars; bar++)
        {
            double t0 = bar * 4 * beat;
            int root = roots[bar];
            int[] ch = chords[bar];

            foreach (int iv in ch) Pad(buf, t0, Midi(root + 12 + iv), 4 * beat + 0.4, 0.085f, 0.9);
            Pad(buf, t0, Midi(root - 12), 4 * beat + 0.4, 0.07f, 0.9);

            // Harp: rising arpeggio in eighths.
            int[] arp = { 0, 1, 2, 3, 2, 1, 2, 3 };
            for (int e = 0; e < 8; e++)
            {
                int k = arp[e];
                int note = root + 24 + (k == 3 ? 12 : ch[k]);
                Pluck(buf, t0 + e * beat * 0.5, Midi(note), 1.2, 0.12f, rng);
            }

            // Heartbeat pulse.
            Kick(buf, t0, 0.35f);
            Kick(buf, t0 + 2 * beat, 0.25f);
        }

        Master(buf, 0.8f);
        return buf;
    }

    /// <summary>Victory fanfare (~4 s, plays once).</summary>
    public static float[] Victory()
    {
        var buf = new float[(int)(4.2 * Rate)];
        var rng = new Random(11);
        double b = 0.18;
        int[] line = { 62, 66, 69, 74 };            // D major arpeggio
        for (int i = 0; i < line.Length; i++)
            Brass(buf, i * b, Midi(line[i]), i == line.Length - 1 ? 2.4 : b * 1.1, 0.30f);
        foreach (int n in new[] { 50, 62, 66, 69 }) Pad(buf, 3 * b, Midi(n), 2.6, 0.09f, 0.1);
        Kick(buf, 3 * b, 0.9f);
        Taiko(buf, 3 * b, 140, 0.6f, rng);
        for (int i = 0; i < 6; i++) Pluck(buf, 3 * b + i * 0.09, Midi(74 + new[] { 0, 4, 7, 12, 7, 12 }[i]), 1.0, 0.12f, rng);
        Master(buf, 0.85f, false);
        return buf;
    }

    /// <summary>Defeat sting (~4.5 s, plays once).</summary>
    public static float[] Defeat()
    {
        var buf = new float[(int)(4.6 * Rate)];
        var rng = new Random(13);
        int[] line = { 62, 60, 58, 57 };            // falling minor line
        for (int i = 0; i < line.Length; i++)
            Brass(buf, i * 0.42, Midi(line[i]), i == line.Length - 1 ? 2.2 : 0.46, 0.22f);
        foreach (int n in new[] { 38, 50, 53, 57 }) Pad(buf, 1.26, Midi(n), 3.0, 0.08f, 0.4);
        Taiko(buf, 1.26, 90, 0.7f, rng);
        Master(buf, 0.8f, false);
        return buf;
    }

    /// <summary>Arena ambience: wind + distant low rumble + lava crackles (10 s seamless loop).</summary>
    public static float[] Ambience()
    {
        int n = 10 * Rate;
        var buf = new float[n];
        var rng = new Random(5);

        // Wind: brown noise with two slow gusts. Generate 1 s extra and crossfade that tail
        // into the start, so sample 0 continues naturally from the last sample (seamless loop).
        int fade = Rate;
        var wind = new float[n + fade];
        double brown = 0, lp = 0;
        for (int i = -2 * Rate; i < wind.Length; i++)          // 2 s warm-up settles the filters
        {
            brown = (brown + 0.02 * (rng.NextDouble() * 2 - 1)) / 1.02;
            lp += 0.08 * (brown - lp);
            if (i < 0) continue;
            double t = (double)i / Rate;
            double gust = 0.55 + 0.30 * Math.Sin(2 * Math.PI * t / 10.0) + 0.15 * Math.Sin(2 * Math.PI * t / 5.0 + 1.3);
            wind[i] = (float)(brown * 3.0 * gust + lp * 2.0);
        }
        for (int i = 0; i < n; i++)
        {
            if (i < fade)
            {
                double k = (double)i / fade;
                buf[i] += (float)(wind[i] * Math.Sqrt(k) + wind[n + i] * Math.Sqrt(1 - k));
            }
            else buf[i] += wind[i];
        }

        // Low rumble: two detuned sines that complete whole cycles in 10 s.
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            buf[i] += (float)(0.10 * Math.Sin(2 * Math.PI * 41.0 * t) * (0.7 + 0.3 * Math.Sin(2 * Math.PI * 0.1 * t))
                            + 0.06 * Math.Sin(2 * Math.PI * 55.3 * t));
        }

        // Lava / fire crackles.
        for (int k = 0; k < 70; k++)
        {
            int start = rng.Next(n);
            int len = (int)(Rate * (0.004 + rng.NextDouble() * 0.012));
            float amp = (float)(0.05 + rng.NextDouble() * 0.12);
            for (int i = 0; i < len; i++)
            {
                double env = Math.Exp(-i / (len * 0.3));
                Add(buf, start + i, (float)((rng.NextDouble() * 2 - 1) * env * amp));
            }
        }

        Master(buf, 0.7f, false);
        return buf;
    }

    // ------------------------------------------------------------------ voices & foley

    /// <summary>
    /// Pained "uh!" grunt: falling-pitch pulse train through two vowel formants.
    /// growl (0..1) adds rasp for the enemy.
    /// </summary>
    public static float[] Grunt(double fromHz, double toHz, double dur, int seed, double growl, double formantScale = 1.0)
    {
        int n = (int)(dur * Rate);
        var buf = new float[n];
        var rng = new Random(seed);
        var f1 = new Resonator(650 * formantScale, 6);
        var f2 = new Resonator(1080 * formantScale, 8);
        var f3 = new Resonator(2500 * formantScale, 10);
        double ph = 0;
        for (int i = 0; i < n; i++)
        {
            double k = (double)i / n;
            double f = fromHz + (toHz - fromHz) * k * k;
            f *= 1 + growl * 0.06 * Math.Sin(2 * Math.PI * 31 * i / Rate);   // rough vibrato
            ph += f / Rate;
            double src = Saw(ph) + (rng.NextDouble() * 2 - 1) * (0.25 + growl * 0.6);
            double env = Math.Min(1, k * 25) * Math.Pow(1 - k, 1.6);
            double s = f1.Process(src) * 1.0 + f2.Process(src) * 0.55 + f3.Process(src) * 0.2;
            buf[i] = (float)(s * env);
        }
        Master(buf, 0.75f, false);
        return buf;
    }

    /// <summary>Stone footstep: soft heel thump + gritty scuff. Different seeds = variations.</summary>
    public static float[] Footstep(int seed)
    {
        var rng = new Random(seed);
        int n = (int)(0.16 * Rate);
        var buf = new float[n];
        double lp = 0, hpPrev = 0, ph = 0;
        double scuffDelay = 0.012 + rng.NextDouble() * 0.02;
        double tone = 70 + rng.NextDouble() * 30;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double w = rng.NextDouble() * 2 - 1;
            lp += 0.15 * (w - lp);
            double grit = w - hpPrev; hpPrev = w;
            ph += 2 * Math.PI * tone / Rate;
            double thump = Math.Sin(ph) * Math.Exp(-t * 45) + lp * 1.4 * Math.Exp(-t * 60);
            double scuff = t > scuffDelay ? grit * 0.25 * Math.Exp(-(t - scuffDelay) * 70) : 0;
            buf[i] = (float)((thump + scuff) * Math.Min(1, t * 2000));
        }
        Master(buf, 0.7f, false);
        return buf;
    }

    /// <summary>Body hitting the ground (death).</summary>
    public static float[] BodyFall()
    {
        var rng = new Random(21);
        int n = (int)(0.9 * Rate);
        var buf = new float[n];
        double lp = 0, ph = 0;
        for (int i = 0; i < n; i++)
        {
            double t = (double)i / Rate;
            double w = rng.NextDouble() * 2 - 1;
            lp += 0.06 * (w - lp);
            ph += 2 * Math.PI * (55 + 40 * Math.Exp(-t * 12)) / Rate;
            // Two impacts: knees, then body.
            double e1 = Math.Exp(-t * 18);
            double t2 = t - 0.17;
            double e2 = t2 > 0 ? Math.Exp(-t2 * 9) * 1.3 : 0;
            buf[i] = (float)((Math.Sin(ph) * 0.8 + lp * 3.0) * (e1 * 0.6 + e2) * Math.Min(1, t * 1500));
        }
        Master(buf, 0.85f, false);
        return buf;
    }

    /// <summary>Two-pole band-pass resonator (vowel formant).</summary>
    class Resonator
    {
        readonly double a1, a2, gain;
        double y1, y2;

        public Resonator(double freq, double q)
        {
            double r = Math.Exp(-Math.PI * (freq / q) / Rate);
            a1 = 2 * r * Math.Cos(2 * Math.PI * freq / Rate);
            a2 = -r * r;
            gain = 1 - r;
        }

        public double Process(double x)
        {
            double y = gain * x + a1 * y1 + a2 * y2;
            y2 = y1; y1 = y;
            return y;
        }
    }

    // ------------------------------------------------------------------ instruments

    static readonly float[] SawTable = BuildSaw(2048, 8);

    static float[] BuildSaw(int size, int harmonics)
    {
        var t = new float[size];
        for (int i = 0; i < size; i++)
        {
            double ph = 2 * Math.PI * i / size, s = 0;
            for (int h = 1; h <= harmonics; h++) s += Math.Sin(ph * h) / h;
            t[i] = (float)(s * 0.55);
        }
        return t;
    }

    static float Saw(double phase01)
    {
        double p = phase01 - Math.Floor(phase01);
        return SawTable[(int)(p * SawTable.Length) & (SawTable.Length - 1)];
    }

    /// <summary>Detuned saw ensemble, low-passed, slow attack: strings.</summary>
    static void Pad(float[] buf, double start, double freq, double dur, float amp, double attack)
    {
        int s0 = (int)(start * Rate), len = (int)((dur + 0.5) * Rate);
        double[] det = { 0.996, 1.0, 1.004 };
        double[] ph = { 0.0, 0.33, 0.67 };
        double lp = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            double env = t < attack ? t / attack : (t < dur ? 1.0 : Math.Max(0, 1 - (t - dur) / 0.5));
            double s = 0;
            for (int d = 0; d < 3; d++) { ph[d] += freq * det[d] / Rate; s += Saw(ph[d]); }
            lp += 0.12 * (s - lp);
            Add(buf, s0 + i, (float)(lp * env * amp));
        }
    }

    static void Bass(float[] buf, double start, double freq, double dur, float amp)
    {
        int s0 = (int)(start * Rate), len = (int)((dur + 0.05) * Rate);
        double ph = 0, lp = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            ph += freq / Rate;
            double env = Math.Min(1, t * 200) * Math.Exp(-t * 3) * (t > dur ? Math.Max(0, 1 - (t - dur) / 0.05) : 1);
            double s = Saw(ph) * 0.6 + Math.Sin(2 * Math.PI * ph) * 0.8;
            double cutoff = 0.05 + 0.25 * Math.Exp(-t * 18);         // filter "pluck"
            lp += cutoff * (s - lp);
            Add(buf, s0 + i, (float)(lp * env * amp));
        }
    }

    /// <summary>Karplus-Strong plucked string (harp / guitar).</summary>
    static void Pluck(float[] buf, double start, double freq, double dur, float amp, Random rng)
    {
        // The averaging filter adds half a sample of delay, so subtract it to stay in tune.
        int period = Math.Max(2, (int)Math.Round(Rate / freq - 0.5));
        var line = new float[period];
        for (int i = 0; i < period; i++) line[i] = (float)(rng.NextDouble() * 2 - 1);
        int s0 = (int)(start * Rate), len = (int)(dur * Rate), idx = 0;
        for (int i = 0; i < len; i++)
        {
            int next = (idx + 1) % period;
            float v = line[idx];
            line[idx] = 0.497f * (v + line[next]);               // damping
            idx = next;
            double fade = i > len - 2000 ? (len - i) / 2000.0 : 1.0;
            Add(buf, s0 + i, (float)(v * amp * fade));
        }
    }

    static void Brass(float[] buf, double start, double freq, double dur, float amp)
    {
        int s0 = (int)(start * Rate), len = (int)((dur + 0.3) * Rate);
        double ph = 0, ph2 = 0.5, lp = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            ph += freq / Rate; ph2 += freq * 1.005 / Rate;
            double env = Math.Min(1, t / 0.04) * (t < dur ? 1.0 - 0.25 * (t / Math.Max(dur, 0.01)) : Math.Max(0, 0.75 * (1 - (t - dur) / 0.3)));
            double bright = 0.08 + 0.25 * Math.Min(1, t / 0.08);
            double s = Saw(ph) + Saw(ph2);
            lp += bright * (s - lp);
            Add(buf, s0 + i, (float)(lp * env * amp));
        }
    }

    static void Kick(float[] buf, double start, float amp)
    {
        int s0 = (int)(start * Rate), len = (int)(0.45 * Rate);
        double ph = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            double f = 45 + 85 * Math.Exp(-t * 30);
            ph += 2 * Math.PI * f / Rate;
            Add(buf, s0 + i, (float)(Math.Sin(ph) * Math.Exp(-t * 7) * Math.Min(1, t * 1000) * amp));
        }
    }

    static void Taiko(float[] buf, double start, double freq, float amp, Random rng)
    {
        int s0 = (int)(start * Rate), len = (int)(0.7 * Rate);
        double ph = 0, lp = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            double f = freq * (0.75 + 0.5 * Math.Exp(-t * 20));
            ph += 2 * Math.PI * f / Rate;
            lp += 0.2 * ((rng.NextDouble() * 2 - 1) - lp);
            double s = Math.Sin(ph) * Math.Exp(-t * 5) + lp * 1.5 * Math.Exp(-t * 35);
            Add(buf, s0 + i, (float)(s * Math.Min(1, t * 800) * amp));
        }
    }

    static void Clap(float[] buf, double start, float amp, Random rng)
    {
        int s0 = (int)(start * Rate), len = (int)(0.2 * Rate);
        double lp1 = 0, lp2 = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            double w = rng.NextDouble() * 2 - 1;
            lp1 += 0.45 * (w - lp1);
            lp2 += 0.08 * (w - lp2);
            double band = lp1 - lp2;                                    // band-pass
            double env = Math.Exp(-t * 22) + 0.4 * Math.Exp(-Math.Pow((t - 0.012) * 400, 2));
            Add(buf, s0 + i, (float)((band * 1.6 + Math.Sin(2 * Math.PI * 190 * t) * 0.3 * Math.Exp(-t * 40)) * env * amp));
        }
    }

    static void Hat(float[] buf, double start, float amp, Random rng)
    {
        int s0 = (int)(start * Rate), len = (int)(0.05 * Rate);
        double prev = 0;
        for (int i = 0; i < len; i++)
        {
            double t = (double)i / Rate;
            double w = rng.NextDouble() * 2 - 1;
            double hp = w - prev; prev = w;                             // high-pass
            Add(buf, s0 + i, (float)(hp * Math.Exp(-t * 90) * amp));
        }
    }

    // ------------------------------------------------------------------ helpers

    static double Midi(int note) => 440.0 * Math.Pow(2, (note - 69) / 12.0);

    /// <summary>Circular write: anything past the end wraps to the start (seamless loops).</summary>
    static void Add(float[] buf, int index, float v)
    {
        int n = buf.Length;
        index %= n; if (index < 0) index += n;
        buf[index] += v;
    }

    /// <summary>Soft-clip and normalise. Short fade at the edges for one-shots.</summary>
    static void Master(float[] buf, float peak, bool loop = true)
    {
        float max = 1e-4f;
        for (int i = 0; i < buf.Length; i++) max = Math.Max(max, Math.Abs(buf[i]));
        float drive = 1.4f / max;
        float norm = (float)Math.Tanh(1.4);
        for (int i = 0; i < buf.Length; i++)
            buf[i] = (float)(Math.Tanh(buf[i] * drive) / norm * peak);

        if (!loop)
        {
            int f = Math.Min(2000, buf.Length / 4);
            for (int i = 0; i < f; i++) buf[buf.Length - 1 - i] *= (float)i / f;
        }
    }
}

using System;

/// <summary>
/// Synthesised weapon sounds: sword whooshes, flesh impacts and steel-on-steel clashes.
/// Each sound is layered the way foley artists build them (transient + body + tail),
/// and every call with a different seed gives a slightly different variation.
/// Pure math (no Unity API).
/// </summary>
public static class AttackSynth
{
    const int R = MusicSynth.Rate;

    // ------------------------------------------------------------------ swings

    /// <summary>
    /// Blade whoosh: noise through a band-pass whose centre sweeps up as the blade
    /// approaches and down as it passes (a Doppler-like "fwip"), plus an optional
    /// low "vwoom" and flutter for big weapons.
    /// </summary>
    /// <param name="peakAt">0..1, where in the clip the blade passes (loudest point).</param>
    public static float[] Whoosh(double dur, double fStart, double fPeak, double fEnd, double peakAt,
                                 double q, double sub, double flutterHz, int seed)
    {
        var rng = new Random(seed);
        int n = (int)(dur * R);
        var buf = new float[n];
        var bpHigh = new BandPass();
        var bpLow = new BandPass();
        double subPh = 0;
        double jitter = 0.9 + rng.NextDouble() * 0.2;

        for (int i = 0; i < n; i++)
        {
            double k = (double)i / n;
            double t = (double)i / R;

            double f, env;
            if (k < peakAt)
            {
                double x = k / peakAt;
                f = fStart + (fPeak - fStart) * x * x;
                env = Math.Pow(x, 2.2);                              // build-up as the blade comes in
            }
            else
            {
                double x = (k - peakAt) / (1 - peakAt);
                f = fPeak + (fEnd - fPeak) * Math.Sqrt(x);
                env = Math.Exp(-x * 4.5) * (1 - x);                  // quick tail as it passes
            }
            f *= jitter;

            if (flutterHz > 0) env *= 0.65 + 0.35 * Math.Sin(2 * Math.PI * flutterHz * t);

            bpHigh.Set(f, q);
            bpLow.Set(f * 0.45, q * 0.6);
            double w = rng.NextDouble() * 2 - 1;
            double s = bpHigh.Process(w) * 1.0 + bpLow.Process(w) * 0.7;

            if (sub > 0)
            {
                subPh += 2 * Math.PI * (55 + 45 * env) / R;
                s += Math.Sin(subPh) * sub * 0.25;
            }
            buf[i] = (float)(s * env);
        }
        return Finish(buf, 0.9f);
    }

    // ------------------------------------------------------------------ impacts

    /// <summary>
    /// Blade hitting a body: sharp crack + cutting hiss + low body thump (+ crunch when heavy).
    /// <paramref name="weight"/> 0 = light sword, 1 = big two-handed blade.
    /// </summary>
    public static float[] Hit(bool heavy, double weight, int seed)
    {
        var rng = new Random(seed);
        double dur = heavy ? 0.55 : 0.32;
        int n = (int)(dur * R);
        var buf = new float[n];

        var slice = new BandPass();
        slice.Set(3400 - 1500 * weight + rng.NextDouble() * 400, 1.4);
        var crunch = new BandPass();
        crunch.Set(700 + rng.NextDouble() * 300, 1.2);

        double thumpFrom = (heavy ? 120 : 160) - 30 * weight;
        double thumpTo = (heavy ? 42 : 60) - 8 * weight;
        double thumpDecay = heavy ? 9 : 16;
        double ph = 0, lp = 0;

        for (int i = 0; i < n; i++)
        {
            double t = (double)i / R;
            double w = rng.NextDouble() * 2 - 1;

            double crack = w * Math.Exp(-t * 900) * 1.2;                         // first ~5 ms
            double cut = slice.Process(w) * Math.Exp(-t * (heavy ? 22 : 32)) * 1.1;

            double f = thumpTo + (thumpFrom - thumpTo) * Math.Exp(-t * 25);
            ph += 2 * Math.PI * f / R;
            double thump = Math.Sin(ph) * Math.Exp(-t * thumpDecay) * (1.0 + 0.4 * weight);

            lp += 0.06 * (w - lp);
            double body = lp * 3.0 * Math.Exp(-t * (heavy ? 14 : 24));

            double grit = 0;
            if (heavy)
                grit = Math.Tanh(crunch.Process(w) * 6) * 0.35 * Math.Exp(-t * 12);

            buf[i] = (float)(crack + cut + thump + body + grit);
        }
        return Finish(buf, 0.95f);
    }

    /// <summary>
    /// Steel on steel: inharmonic ringing partials (struck blade), bright transient
    /// and a short scrape. Guard breaks are lower, longer and add a body thump.
    /// </summary>
    public static float[] Clash(bool guardBreak, int seed)
    {
        var rng = new Random(seed);
        double dur = guardBreak ? 0.9 : 0.55;
        int n = (int)(dur * R);
        var buf = new float[n];

        double baseHz = (guardBreak ? 430 : 780) * (0.94 + rng.NextDouble() * 0.12);
        double[] ratio = { 1.0, 2.32, 4.25, 6.63, 9.38, 12.8 };
        double[] amp = { 1.0, 0.75, 0.55, 0.38, 0.25, 0.15 };
        double[] decay = { 5, 7, 10, 14, 19, 26 };
        int partials = ratio.Length;
        var detune = new double[partials];
        for (int p = 0; p < partials; p++) detune[p] = 1 + (rng.NextDouble() - 0.5) * 0.02;

        var scrape = new BandPass();
        scrape.Set(5200, 2.5);
        var click = new BandPass();
        click.Set(3800, 0.9);
        double ph = 0;

        for (int i = 0; i < n; i++)
        {
            double t = (double)i / R;
            double ring = 0;
            for (int p = 0; p < partials; p++)
            {
                double f = baseHz * ratio[p] * detune[p];
                if (f > R * 0.45) continue;
                double d = decay[p] * (guardBreak ? 0.7 : 1.0);
                // Two slightly detuned copies beat against each other = metallic shimmer.
                ring += amp[p] * Math.Exp(-t * d) *
                        (Math.Sin(2 * Math.PI * f * t) + 0.5 * Math.Sin(2 * Math.PI * f * 1.004 * t + p));
            }

            double w = rng.NextDouble() * 2 - 1;
            double hitT = click.Process(w) * Math.Exp(-t * 400) * 2.5;            // the strike
            double scr = scrape.Process(w) * Math.Exp(-t * 18) * 0.6 * (t > 0.01 ? 1 : 0);

            double thump = 0;
            if (guardBreak)
            {
                ph += 2 * Math.PI * (70 + 60 * Math.Exp(-t * 20)) / R;
                thump = Math.Sin(ph) * Math.Exp(-t * 9) * 1.2;
            }

            buf[i] = (float)(ring * 0.35 + hitT + scr + thump);
        }
        return Finish(buf, 0.9f);
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>RBJ band-pass (0 dB peak), coefficients can change every sample.</summary>
    class BandPass
    {
        double b0, b2, a1, a2, x1, x2, y1, y2;

        public void Set(double freq, double q)
        {
            freq = Math.Max(20, Math.Min(freq, R * 0.45));
            double w = 2 * Math.PI * freq / R;
            double alpha = Math.Sin(w) / (2 * q);
            double a0 = 1 + alpha;
            b0 = alpha / a0;
            b2 = -alpha / a0;
            a1 = -2 * Math.Cos(w) / a0;
            a2 = (1 - alpha) / a0;
        }

        public double Process(double x)
        {
            double y = b0 * x + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x;
            y2 = y1; y1 = y;
            return y;
        }
    }

    /// <summary>Soft-clip, normalise, 2 ms fade-in and 10 ms fade-out (no clicks).</summary>
    static float[] Finish(float[] buf, float peak)
    {
        float max = 1e-5f;
        for (int i = 0; i < buf.Length; i++) max = Math.Max(max, Math.Abs(buf[i]));
        double drive = 1.2 / max, norm = Math.Tanh(1.2);
        // Very short fade-in so impact transients keep their snap.
        int fadeIn = Math.Min(16, buf.Length / 4), fadeOut = Math.Min(R / 100, buf.Length / 4);
        for (int i = 0; i < buf.Length; i++)
        {
            double v = Math.Tanh(buf[i] * drive) / norm * peak;
            if (i < fadeIn) v *= (double)i / fadeIn;
            int fromEnd = buf.Length - 1 - i;
            if (fromEnd < fadeOut) v *= (double)fromEnd / fadeOut;
            buf[i] = (float)v;
        }
        return buf;
    }
}

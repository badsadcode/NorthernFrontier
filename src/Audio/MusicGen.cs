using System;
using static NF.Dsp;

namespace NF;

/// <summary>
/// Sparse generative ambient music: slow pad chords in a modal key over a drone, sometimes a few plucked notes.
/// Each phrase is rendered on a worker thread when it's due (never at startup).
/// </summary>
public static class MusicGen
{
    static readonly int[] Dorian = { 0, 2, 3, 5, 7, 9, 10 };
    static readonly int[] Aeolian = { 0, 2, 3, 5, 7, 8, 10 };
    static readonly int[] Phrygian = { 0, 1, 3, 5, 7, 8, 10 };
    static readonly float[] Roots = { 146.83f, 130.81f, 110f, 123.47f, 164.81f }; // D3 C3 A2 B2 E3

    static float Note(float root, int[] scale, int degree)
    {
        int oct = (int)MathF.Floor(degree / 7f);
        int d = ((degree % 7) + 7) % 7;
        return root * MathF.Pow(2f, (scale[d] + 12 * oct) / 12f);
    }

    /// <param name="dark">0 calm .. 1 tense (night, danger)</param>
    public static float[] Phrase(uint seed, float dark)
    {
        var r = new Rng(seed);
        float len = r.Range(40f, 85f);
        var b = Buf(len);
        var scale = dark > 0.6f ? Phrygian : dark > 0.3f || r.Chance(0.5f) ? Aeolian : Dorian;
        float root = r.Pick(Roots) * (dark > 0.6f ? 0.75f : 1f);
        // chord progression on scale degrees (triads, sometimes add9)
        int[][] progs = { new[] { 0, 5, 3, 4 }, new[] { 0, 3, 5, 4 }, new[] { 0, 6, 5, 3 }, new[] { 0, 2, 3, 0 }, new[] { 0, 4, 5, 3 } };
        var prog = r.Pick(progs);
        int chords = r.Range(3, 5);
        float chordLen = len / chords;
        // drone
        var droneLp = new LP1(dark > 0.5f ? 220 : 320);
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i);
            float dr = Sin(root * 0.5f * t) * 0.5f + Sin(root * 0.5f * 1.003f * t) * 0.35f + Saw(root * 0.25f * t) * 0.12f;
            if (dark > 0.6f) dr += Sin(root * 0.5f * MathF.Pow(2, 1f / 12) * t) * 0.15f * (0.5f + 0.5f * MathF.Sin(t * 0.21f));
            b[i] = droneLp.P(dr) * AR(t, len, 6f, 10f) * 0.35f;
        }
        // pads
        for (int c = 0; c < chords; c++)
        {
            int deg = prog[c % prog.Length];
            int[] voices = { deg, deg + 2, deg + 4, r.Chance(0.4f) ? deg + 8 : deg + 7 };
            float t0 = c * chordLen, d = chordLen + 4f;
            int i0 = (int)(t0 * SR), n = (int)(d * SR);
            foreach (var vdeg in voices)
            {
                float f = Note(root, scale, vdeg);
                var lp = new LP1(dark > 0.5f ? 600 : 900);
                float det = 1 + (r.F() - 0.5f) * 0.006f;
                float lfo = r.Range(0.05f, 0.15f);
                for (int i = 0; i < n && i0 + i < b.Length; i++)
                {
                    float t = T(i);
                    float y = Saw(f * t) * 0.35f + Saw(f * det * t) * 0.35f + Sin(f * t * 0.5f) * 0.3f;
                    float e = AR(t, d, 3.5f, 4f) * (0.8f + 0.2f * MathF.Sin(Tau * lfo * t));
                    b[i0 + i] += lp.P(y) * e * 0.12f;
                }
            }
        }
        // sparse plucked melody (calm moods only)
        if (dark < 0.5f && r.Chance(0.6f))
        {
            int notes = r.Range(5, 12);
            int deg = r.Range(7, 12);
            for (int k = 0; k < notes; k++)
            {
                deg = Math.Clamp(deg + r.Range(-2, 3), 5, 16);
                float at = r.Range(len * 0.15f, len * 0.85f);
                var p = Pluck(3f, Note(root, scale, deg), r, 0.9975f, 0.25f);
                Mix(b, p, at, 0.22f);
            }
        }
        // soft room: a couple of long echoes
        b = Echo(b, 0.37f, 0.3f, 1500);
        Normalize(b, 0.55f);
        return Fade(b, 0.5f, 3f);
    }
}

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using Godot;
using static NF.Dsp;

namespace NF;

/// <summary>
/// Every sound effect in the game, synthesised from noise, oscillators and filters at startup.
/// Each id has 1..n variations; <see cref="Get"/> picks one at random. Generation runs in parallel and is
/// deterministic (fixed seeds), so the game sounds the same every launch.
/// </summary>
public static class SoundBank
{
    record Def(string Id, int Variants, bool Loop, float Peak, Func<Rng, int, float[]> Gen);
    static readonly List<Def> Defs = new();
    static readonly Dictionary<string, AudioStreamWav[]> Streams = new();
    static readonly Dictionary<string, float[][]> Raw = new();
    static readonly Random Pick = new(1234);
    public static double BuildMs;
    public static bool Built;

    static void D(string id, int variants, float peak, Func<Rng, int, float[]> gen, bool loop = false) => Defs.Add(new Def(id, variants, loop, peak, gen));

    public static IEnumerable<string> Ids => Streams.Keys;
    public static bool Has(string id) => Streams.ContainsKey(id);
    public static bool IsLoop(string id) => Streams.TryGetValue(id, out var s) && s[0].LoopMode != AudioStreamWav.LoopModeEnum.Disabled;
    public static AudioStreamWav Get(string id)
    {
        if (!Streams.TryGetValue(id, out var s)) return null;
        lock (Pick) return s[Pick.Next(s.Length)];
    }
    public static float[] GetRaw(string id, int v = 0) => Raw.TryGetValue(id, out var r) ? r[Math.Min(v, r.Length - 1)] : null;

    public static void Build(bool keepRaw = false)
    {
        if (Built) return;
        var sw = Stopwatch.StartNew();
        Register();
        var jobs = new List<(Def d, int v)>();
        foreach (var d in Defs) for (int v = 0; v < d.Variants; v++) jobs.Add((d, v));
        var results = new float[jobs.Count][];
        // longest jobs first keeps the thread pool busy
        Parallel.For(0, jobs.Count, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, System.Environment.ProcessorCount) }, k =>
        {
            var (d, v) = jobs[k];
            var r = new Rng(Hash.Str(d.Id) ^ (uint)(v * 7919 + 1));
            float[] b;
            try { b = d.Gen(r, v); }
            catch (Exception e) { GD.PushError($"[Audio] {d.Id}: {e.Message}"); b = new float[64]; }
            for (int i = 0; i < b.Length; i++) if (float.IsNaN(b[i]) || float.IsInfinity(b[i])) b[i] = 0;
            if (!d.Loop) b = Fade(b, 0.0015f, 0.02f);
            results[k] = Normalize(b, d.Peak);
        });
        int idx = 0;
        foreach (var d in Defs)
        {
            var arr = new AudioStreamWav[d.Variants];
            var raw = new float[d.Variants][];
            for (int v = 0; v < d.Variants; v++, idx++) { arr[v] = ToWav(results[idx], d.Loop); raw[v] = results[idx]; }
            Streams[d.Id] = arr;
            if (keepRaw) Raw[d.Id] = raw;
        }
        Built = true;
        BuildMs = sw.Elapsed.TotalMilliseconds;
        GD.Print($"[Audio] synthesised {Streams.Count} sounds ({jobs.Count} variations) in {BuildMs:F0} ms");
    }

    // ================================================================== definitions
    static void Register()
    {
        if (Defs.Count > 0) return;
        Weapons(); Animals(); Steps(); Actions(); Fishing(); Ui(); Loops(); Ambience(); Misc();
    }

    // ------------------------------------------------------------------ weapons
    static float[] Gunshot(Rng r, float len, float crackDecay, float bodyLp, float bodyDecay, float thumpF, float thumpDecay, float tailLp, float tailDecay, float tailGain, float echoGain)
    {
        var b = Buf(len);
        var hp = Biquad.HP(2500); var body = Biquad.LP(bodyLp, 0.8f); var tail = Biquad.LP(tailLp, 0.6f); var tail2 = new LP1(tailLp * 0.5f);
        float ph = 0;
        var flutter = new LP1(6);
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i), n = Noise(r);
            float crack = hp.P(n) * MathF.Exp(-t / crackDecay) * 1.2f;
            float bd = body.P(n) * MathF.Exp(-t / bodyDecay) * 1.6f;
            ph += thumpF * (1 + 1.8f * MathF.Exp(-t / 0.012f)) / SR;
            float th = MathF.Sin(Tau * ph) * MathF.Exp(-t / thumpDecay) * 0.9f;
            float fl = 0.65f + 0.35f * flutter.P(Noise(r)) * 4f;
            float tl = tail2.P(tail.P(n)) * MathF.Exp(-t / tailDecay) * tailGain * fl * M.SmoothStep(0, 0.02f, t);
            b[i] = crack + bd + th + tl * 2.2f;
        }
        return echoGain > 0 ? Echo(b, 0.11f + r.F() * 0.08f, echoGain, 900) : b;
    }
    static float[] Click(Rng r, float freq, float decay, float noiseAmt = 0.6f, float dur = 0.06f)
    {
        var b = Buf(dur);
        var bp = Biquad.BP(freq, 4);
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i);
            b[i] = (bp.P(Noise(r)) * noiseAmt * 3 + MathF.Sin(Tau * freq * 0.9f * t) * 0.5f) * MathF.Exp(-t / decay);
        }
        return b;
    }
    static float[] Slide(Rng r, float dur, float f0, float f1, float gain = 1)
    {
        var b = Buf(dur);
        var bp = Biquad.BP(f0, 2);
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i), u = t / dur;
            if (i % 64 == 0) bp.Set(M.Lerp(f0, f1, u), 2);
            b[i] = bp.P(Noise(r)) * AR(t, dur, 0.01f, 0.03f) * gain * (0.7f + 0.3f * MathF.Sin(t * 260));
        }
        return b;
    }

    static void Weapons()
    {
        D("shot_rifle", 3, 0.95f, (r, v) => Gunshot(r, 1.7f, 0.004f, 1800, 0.05f, 70, 0.07f, 520, 0.42f, 0.55f, 0.32f));
        D("shot_rifle_big", 3, 0.97f, (r, v) => Gunshot(r, 2.2f, 0.005f, 1500, 0.07f, 55, 0.1f, 420, 0.6f, 0.7f, 0.36f));
        D("shot_22", 3, 0.7f, (r, v) => Gunshot(r, 0.6f, 0.0025f, 3200, 0.018f, 140, 0.02f, 1200, 0.1f, 0.18f, 0.12f));
        D("shot_shotgun", 3, 0.97f, (r, v) => Gunshot(r, 1.9f, 0.006f, 1100, 0.09f, 50, 0.11f, 380, 0.55f, 0.75f, 0.34f));
        D("shot_pistol", 3, 0.85f, (r, v) => Gunshot(r, 1.0f, 0.003f, 2200, 0.035f, 95, 0.04f, 700, 0.25f, 0.35f, 0.22f));
        D("shot_smg", 3, 0.8f, (r, v) => Gunshot(r, 0.55f, 0.003f, 2000, 0.03f, 90, 0.035f, 650, 0.14f, 0.3f, 0.1f));
        D("distant_shot", 3, 0.6f, (r, v) =>
        {
            var b = Gunshot(r, 2.2f, 0.004f, 1500, 0.06f, 50, 0.1f, 300, 0.7f, 0.9f, 0.5f);
            var lp = Biquad.LP(420); var lp2 = Biquad.LP(420);
            for (int i = 0; i < b.Length; i++) b[i] = lp2.P(lp.P(b[i]));
            return b;
        });
        D("bow_release", 3, 0.6f, (r, v) =>
        {
            var b = Buf(0.5f); var bp = Biquad.BP(1800, 1.2f);
            float f = 95 + v * 10;
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i);
                float twang = (MathF.Sin(Tau * f * t) + 0.5f * MathF.Sin(Tau * f * 2.01f * t) + 0.25f * MathF.Sin(Tau * f * 3.02f * t)) * MathF.Exp(-t / 0.09f) * 0.6f;
                float thwip = bp.P(Noise(r)) * MathF.Exp(-t / 0.03f) * 1.5f;
                b[i] = twang + thwip;
            }
            return b;
        });
        D("crossbow", 2, 0.75f, (r, v) =>
        {
            var b = Buf(0.5f); var bp = Biquad.BP(2600, 3);
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i);
                b[i] = bp.P(Noise(r)) * MathF.Exp(-t / 0.012f) * 2 + MathF.Sin(Tau * 140 * t) * MathF.Exp(-t / 0.06f) * 0.6f + MathF.Sin(Tau * 410 * t) * MathF.Exp(-t / 0.04f) * 0.3f;
            }
            return b;
        });
        D("flare", 1, 0.7f, (r, v) =>
        {
            var b = Buf(1.4f); var bp = Biquad.BP(3200, 0.8f); var lp = Biquad.LP(600);
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i), n = Noise(r);
                b[i] = lp.P(n) * MathF.Exp(-t / 0.04f) * 1.5f + bp.P(n) * AR(t, 1.4f, 0.03f, 0.6f) * 0.5f;
            }
            return b;
        });
        D("bolt_cycle", 2, 0.6f, (r, v) =>
        {
            var b = Buf(0.55f);
            Mix(b, Click(r, 3200, 0.008f), 0.0f);
            Mix(b, Slide(r, 0.12f, 1800, 2600, 0.5f), 0.04f);
            Mix(b, Click(r, 2600, 0.01f), 0.17f, 0.8f);
            Mix(b, Slide(r, 0.12f, 2600, 1800, 0.5f), 0.25f);
            Mix(b, Click(r, 3600, 0.009f), 0.38f, 1.1f);
            return b;
        });
        D("pump", 2, 0.7f, (r, v) =>
        {
            var b = Buf(0.5f);
            Mix(b, Slide(r, 0.1f, 900, 1400, 0.8f), 0.0f);
            Mix(b, Click(r, 1200, 0.02f, 1f, 0.08f), 0.1f, 1.2f);
            Mix(b, Slide(r, 0.1f, 1400, 900, 0.8f), 0.18f);
            Mix(b, Click(r, 1500, 0.02f, 1f, 0.08f), 0.3f, 1.3f);
            return b;
        });
        D("reload", 3, 0.55f, (r, v) =>
        {
            var b = Buf(0.6f);
            Mix(b, Slide(r, 0.15f, 1200, 2000, 0.4f), 0.02f);
            Mix(b, Click(r, 1800 + v * 300, 0.012f, 0.8f), 0.2f);
            Mix(b, Click(r, 2600, 0.008f), 0.32f, 0.7f);
            return b;
        });
        D("dry_fire", 1, 0.45f, (r, v) => Click(r, 3000, 0.006f, 0.8f, 0.05f));
        D("impact_flesh", 3, 0.7f, (r, v) =>
        {
            var b = Buf(0.18f); var lp = Biquad.LP(380);
            for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = lp.P(Noise(r)) * MathF.Exp(-t / 0.04f) * 2 + MathF.Sin(Tau * (85 + v * 10) * t) * MathF.Exp(-t / 0.05f); }
            return b;
        });
        D("impact_wood", 3, 0.6f, (r, v) =>
        {
            var b = Buf(0.2f); var bp = Biquad.BP(620 + v * 90, 6); var bp2 = Biquad.BP(1400, 5);
            for (int i = 0; i < b.Length; i++) { float t = T(i), n = Noise(r) * MathF.Exp(-t / 0.004f); b[i] = bp.P(n) * 6 * 1 + bp2.P(n) * 3; }
            return b;
        });
        // a dry twig breaking under a hoof somewhere nearby: two or three sharp cracks
        D("twig_snap", 4, 0.55f, (r, v) =>
        {
            var b = Buf(0.22f); var bp = Biquad.BP(1800 + v * 260, 4); var hp = Biquad.BP(3400, 3);
            int cracks = 2 + v % 2; var at = new float[cracks]; for (int c = 0; c < cracks; c++) at[c] = c * (0.03f + r.F() * 0.04f);
            for (int i = 0; i < b.Length; i++) { float t = T(i), n = 0; foreach (var a in at) if (t >= a) n += Noise(r) * MathF.Exp(-(t - a) / 0.0035f); b[i] = bp.P(n) * 5 + hp.P(n) * 2; }
            return b;
        });
        // something large pushing through undergrowth
        D("brush_rustle", 3, 0.35f, (r, v) =>
        {
            var b = Buf(0.9f); var bp = Biquad.BP(2200 + v * 300, 1.2f);
            for (int i = 0; i < b.Length; i++) { float t = T(i); float env = MathF.Sin(MathF.PI * t / 0.9f) * (0.6f + 0.4f * MathF.Sin(t * 37 + v)); b[i] = bp.P(Noise(r)) * env * (r.F() < 0.3f ? 1.4f : 0.7f); }
            return b;
        });
        D("impact_dirt", 3, 0.55f, (r, v) =>
        {
            var b = Buf(0.25f); var lp = Biquad.LP(1400);
            for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = lp.P(Noise(r)) * (MathF.Exp(-t / 0.03f) + 0.25f * MathF.Exp(-t / 0.12f) * (r.F() < 0.05f ? 1 : 0.4f)); }
            return b;
        });
        D("impact_metal", 3, 0.6f, (r, v) => Bell(0.9f, 900 + v * 230, new[] { (1f, 0.6f, 0.35f), (2.76f, 0.4f, 0.22f), (5.4f, 0.25f, 0.12f), (8.93f, 0.15f, 0.06f) }));
        D("ricochet", 3, 0.5f, (r, v) =>
        {
            var b = Buf(0.6f); float ph = 0;
            for (int i = 0; i < b.Length; i++) { float t = T(i); ph += M.Lerp(3400 - v * 300, 1300, t / 0.6f) / SR; b[i] = MathF.Sin(Tau * ph) * MathF.Exp(-t / 0.18f) * 0.6f + Noise(r) * MathF.Exp(-t / 0.01f) * 0.5f; }
            return b;
        });
        D("bullet_whiz", 2, 0.45f, (r, v) =>
        {
            var b = Buf(0.22f); var bp = Biquad.BP(2500, 3);
            for (int i = 0; i < b.Length; i++) { float t = T(i); if (i % 32 == 0) bp.Set(M.Lerp(3500, 1200, t / 0.22f), 3); b[i] = bp.P(Noise(r)) * MathF.Sin(MathF.PI * t / 0.22f); }
            return b;
        });
    }

    // ------------------------------------------------------------------ animals
    static void Animals()
    {
        D("call_moose", 2, 0.8f, (r, v) => Voice(1.6f + v * 0.3f, t => 120 - 30 * t + 8 * MathF.Sin(t * 3), new[] { (380f, 3f, 1f), (850f, 4f, 0.6f), (2300f, 6f, 0.15f) }, 0.15f, 0.12f, 0.35f, r, 4, 0.01f, 0.03f));
        D("call_reddeer", 2, 0.85f, (r, v) =>
        {
            float d = 2.4f;
            var b = Voice(d, t => t < 0.6f ? M.Lerp(120, 240, t / 0.6f) : M.Lerp(240, 150, (t - 0.6f) / (d - 0.6f)), new[] { (520f, 3f, 1f), (1400f, 4f, 0.6f), (2600f, 5f, 0.25f) }, 0.35f, 0.15f, 0.6f, r, 6, 0.02f, 0.08f);
            var hp = Biquad.HP(150); for (int i = 0; i < b.Length; i++) b[i] = hp.P(b[i]);
            return Echo(b, 0.3f, 0.25f, 1500);
        });
        D("call_roedeer", 2, 0.8f, (r, v) =>
        {
            var b = Buf(1.3f);
            for (int k = 0; k < 2 + v; k++) Mix(b, Voice(0.22f, t => 620 - t * 900, new[] { (900f, 3f, 1f), (2100f, 4f, 0.5f) }, 0.6f, 0.01f, 0.1f, r, 0, 0, 0.1f), k * 0.42f);
            return b;
        });
        D("call_reindeer", 2, 0.7f, (r, v) =>
        {
            var b = Buf(1.1f);
            for (int k = 0; k < 3; k++) { float pf = 85 + r.F() * 10; Mix(b, Voice(0.2f, t => pf, new[] { (300f, 3f, 1f), (700f, 3f, 0.5f) }, 0.5f, 0.02f, 0.1f, r, 0, 0, 0.15f), k * 0.3f + r.F() * 0.05f); }
            return b;
        });
        D("call_boar", 3, 0.75f, (r, v) =>
        {
            var b = Buf(1.4f);
            int n = 3 + (int)(r.F() * 3);
            for (int k = 0; k < n; k++) { float pf = 95 + r.F() * 30; Mix(b, Voice(0.16f, t => pf, new[] { (400f, 2.5f, 1f), (950f, 3f, 0.5f) }, 0.7f, 0.01f, 0.08f, r, 0, 0, 0.3f), k * 0.22f + r.F() * 0.04f); }
            if (v == 2) Mix(b, Voice(0.45f, t => 900 + 300 * MathF.Sin(t * 20), new[] { (1500f, 3f, 1f), (3000f, 4f, 0.4f) }, 0.3f, 0.02f, 0.15f, r), 0.85f, 0.7f);
            return b;
        });
        D("call_bear", 2, 0.9f, (r, v) =>
        {
            float d = v == 0 ? 2.0f : 1.4f;
            return Voice(d, t => (v == 0 ? 70 : 110) + 15 * MathF.Sin(t * 7), new[] { (280f, 2f, 1f), (650f, 3f, 0.6f), (1600f, 4f, 0.2f) }, 0.9f, v == 0 ? 0.3f : 0.08f, 0.5f, r, 0, 0, 0.25f,
                t => 0.65f + 0.35f * MathF.Sin(Tau * 28 * t));
        });
        D("call_wolf_howl", 3, 0.75f, (r, v) =>
        {
            float d = 3.6f + v * 0.5f;
            float a = 330 + v * 25, peak = 520 + v * 40, end = 440;
            var b = Buf(d); float ph = 0;
            var lp = new LP1(2500);
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i), u = t / d;
                float f = u < 0.25f ? M.Lerp(a, peak, M.SmoothStep(0, 0.25f, u)) : M.Lerp(peak, end, M.SmoothStep(0.25f, 1f, u));
                if (u > 0.85f) f -= (u - 0.85f) * 600;
                f *= 1 + 0.012f * MathF.Sin(Tau * 5.2f * t);
                ph += f / SR;
                float y = MathF.Sin(Tau * ph) + 0.35f * MathF.Sin(2 * Tau * ph) + 0.12f * MathF.Sin(3 * Tau * ph) + Noise(r) * 0.03f;
                b[i] = lp.P(y) * AR(t, d, 0.5f, 0.9f);
            }
            return Echo(b, 0.45f, 0.35f, 1400);
        });
        D("call_wolf_growl", 2, 0.75f, (r, v) => Voice(1.1f, t => 120 + 20 * MathF.Sin(t * 9), new[] { (450f, 2f, 1f), (1100f, 3f, 0.5f) }, 0.9f, 0.1f, 0.3f, r, 0, 0, 0.3f, t => 0.6f + 0.4f * MathF.Sin(Tau * 35 * t)));
        D("call_fox", 2, 0.75f, (r, v) =>
        {
            if (v == 0) return Voice(0.75f, t => 950 - t * 400, new[] { (1500f, 2f, 1f), (3200f, 3f, 0.5f) }, 0.4f, 0.02f, 0.3f, r, 9, 0.03f, 0.1f);
            var b = Buf(1.4f);
            for (int k = 0; k < 3; k++) Mix(b, Voice(0.18f, t => 700 - t * 1200, new[] { (1200f, 3f, 1f), (2600f, 3f, 0.4f) }, 0.5f, 0.01f, 0.08f, r), k * 0.4f);
            return b;
        });
        D("call_lynx", 2, 0.7f, (r, v) => Voice(1.2f, t => 380 + 120 * MathF.Sin(t * 4) + 40 * MathF.Sin(t * 17), new[] { (800f, 2.5f, 1f), (2000f, 3f, 0.5f) }, 0.3f, 0.1f, 0.4f, r, 6, 0.04f, 0.1f));
        D("call_beaver_slap", 2, 0.8f, (r, v) =>
        {
            var b = Buf(0.9f); var lp = Biquad.LP(2200); var bp = Biquad.BP(700, 1.2f);
            for (int i = 0; i < b.Length; i++) { float t = T(i), n = Noise(r); b[i] = lp.P(n) * MathF.Exp(-t / 0.015f) * 2 + MathF.Sin(Tau * 75 * t) * MathF.Exp(-t / 0.06f) + bp.P(n) * MathF.Exp(-t / 0.25f) * 0.6f * (r.F() < 0.3f ? 1 : 0.2f); }
            return b;
        });
        D("call_duck", 3, 0.7f, (r, v) =>
        {
            var b = Buf(1.0f);
            int n = 2 + v;
            for (int k = 0; k < n; k++) Mix(b, Voice(0.16f, t => 310 - t * 300, new[] { (1000f, 3f, 1f), (2400f, 5f, 0.4f) }, 0.15f, 0.01f, 0.05f, r, 0, 0, 0.05f), k * 0.2f, 1 - k * 0.15f);
            return b;
        });
        D("call_goose", 3, 0.7f, (r, v) =>
        {
            var b = Buf(1.1f);
            for (int k = 0; k < 2; k++) Mix(b, Voice(0.3f, t => 460 + 60 * MathF.Sin(t * 12), new[] { (1300f, 3f, 1f), (2900f, 4f, 0.35f) }, 0.12f, 0.02f, 0.08f, r), k * 0.45f + r.F() * 0.05f);
            return b;
        });
        D("call_grouse", 2, 0.5f, (r, v) =>
        {
            var b = Buf(1.4f);
            Mix(b, Tone(0.5f, t => 6800 - t * 800), 0);
            Mix(b, Tone(0.35f, t => 6400 + 400 * MathF.Sin(t * 60)), 0.6f, 0.8f);
            Mix(b, Tone(0.25f, t => 5800 - t * 2000), 1.0f, 0.6f);
            return b;
        });
        D("call_capercaillie", 2, 0.6f, (r, v) =>
        {
            var b = Buf(3.0f);
            float t0 = 0;
            for (int k = 0; k < 14; k++) { Mix(b, Click(r, 2200, 0.006f, 1, 0.03f), t0); t0 += M.Lerp(0.3f, 0.07f, k / 14f); }
            Mix(b, Click(r, 900, 0.02f, 1.2f, 0.08f), t0 + 0.05f, 1.5f); // cork pop
            Mix(b, Slide(r, 0.9f, 4500, 5200, 0.35f), t0 + 0.2f);       // whetting
            return b;
        });
        D("wingflap", 3, 0.55f, (r, v) =>
        {
            var b = Buf(0.9f); var lp = Biquad.LP(900);
            for (int i = 0; i < b.Length; i++) { float t = T(i); float ph = t * (9 + v); b[i] = lp.P(Noise(r)) * MathF.Pow(MathF.Max(0, MathF.Sin(Tau * ph)), 3) * MathF.Exp(-t / 0.45f) * 2; }
            return b;
        });
        D("dog_bark", 4, 0.8f, (r, v) =>
        {
            var b = Buf(0.9f);
            int n = 1 + v % 3;
            for (int k = 0; k < n; k++) Mix(b, Voice(0.17f, t => 480 - t * 900, new[] { (800f, 2.5f, 1f), (1800f, 3f, 0.5f) }, 0.5f, 0.005f, 0.07f, r, 0, 0, 0.1f), k * 0.25f);
            return b;
        });
        D("dog_whine", 2, 0.5f, (r, v) => Tone(1.1f, t => 900 + 250 * MathF.Sin(t * 5) - t * 150, 0.15f, 0.3f, 5, 0.02f));
        D("hoof_run", 2, 0.65f, (r, v) =>
        {
            var b = Buf(1.2f);
            for (float t = 0; t < 1.1f; t += 0.36f)
                for (int k = 0; k < 4; k++)
                    Mix(b, Burst(0.08f, r, 0.002f, 0.018f, Biquad.LP(500), 1.2f - k * 0.1f), t + k * 0.06f + r.F() * 0.01f);
            return b;
        });
        D("animal_hit", 3, 0.75f, (r, v) =>
        {
            var b = Buf(0.5f);
            Mix(b, Burst(0.12f, r, 0.001f, 0.03f, Biquad.LP(400), 1.5f), 0);
            Mix(b, Voice(0.3f, t => 260 + v * 80 - t * 200, new[] { (700f, 2.5f, 1f), (1600f, 3f, 0.4f) }, 0.5f, 0.01f, 0.15f, r), 0.02f, 0.8f);
            return b;
        });
        D("animal_death", 2, 0.7f, (r, v) => Voice(1.3f, t => 180 + v * 60 - t * 90, new[] { (500f, 2f, 1f), (1200f, 3f, 0.4f) }, 0.6f, 0.05f, 0.8f, r, 3, 0.03f, 0.1f));
        // birdsong for ambience: FM chirp phrases
        D("bird", 8, 0.45f, (r, v) =>
        {
            var b = Buf(1.8f);
            float t0 = 0; float baseF = 2600 + r.F() * 2600;
            int notes = 3 + (int)(r.F() * 6);
            int style = v % 4;
            for (int k = 0; k < notes; k++)
            {
                float dur = style == 0 ? 0.06f : style == 1 ? 0.12f : 0.09f;
                float f0 = baseF * (1 + (r.F() - 0.5f) * 0.3f), f1 = f0 * (style == 2 ? 1.4f : style == 3 ? 0.7f : 1.1f);
                Mix(b, Tone(dur, t => M.Lerp(f0, f1, t / dur), 0.005f, 0.02f, 40, style == 1 ? 0.06f : 0), t0);
                t0 += dur + 0.03f + r.F() * 0.08f;
                if (t0 > 1.6f) break;
            }
            return b;
        });
        D("crow", 3, 0.6f, (r, v) =>
        {
            var b = Buf(1.4f);
            for (int k = 0; k < 2 + v % 2; k++) Mix(b, Voice(0.28f, t => 520 - t * 250, new[] { (1100f, 2f, 1f), (2500f, 3f, 0.4f) }, 0.5f, 0.02f, 0.1f, r, 0, 0, 0.15f), k * 0.38f);
            return Echo(b, 0.25f, 0.2f, 1500);
        });
        D("owl", 2, 0.55f, (r, v) =>
        {
            var b = Buf(2.0f);
            Mix(b, Tone(0.35f, t => 390 - t * 30, 0.05f, 0.15f), 0);
            Mix(b, Tone(0.18f, t => 400, 0.03f, 0.08f), 0.6f, 0.7f);
            Mix(b, Tone(0.6f, t => 395 - t * 40, 0.08f, 0.3f, 5, 0.01f), 0.85f);
            var lp = new LP1(900); for (int i = 0; i < b.Length; i++) b[i] = lp.P(b[i] + Noise(r) * 0.01f * MathF.Abs(b[i]));
            return Echo(b, 0.35f, 0.25f, 800);
        });
        D("eagle_cry", 2, 0.55f, (r, v) => Echo(Voice(1.0f, t => 2400 - t * 900 + 150 * MathF.Sin(t * 40), new[] { (2800f, 2f, 1f), (4500f, 3f, 0.4f) }, 0.15f, 0.03f, 0.4f, r, 0, 0, 0.05f, null, 0.4f), 0.4f, 0.3f, 2000));
    }

    /// <summary>Pure-ish tone with a pitch function (whistles, chirps, owls).</summary>
    static float[] Tone(float dur, Func<float, float> f, float attack = 0.01f, float release = 0.02f, float vibRate = 0, float vibDepth = 0)
    {
        var b = Buf(dur); float ph = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i);
            ph += f(t) * (1 + vibDepth * MathF.Sin(Tau * vibRate * t)) / SR;
            b[i] = (MathF.Sin(Tau * ph) + 0.15f * MathF.Sin(2 * Tau * ph)) * AR(t, dur, attack, release);
        }
        return b;
    }

    // ------------------------------------------------------------------ footsteps
    static float[] Grains(Rng r, float dur, int count, float hp, float lp, float grainDecay, float bodyLp = 0, float bodyGain = 0)
    {
        var b = Buf(dur);
        var h = Biquad.HP(hp); var l = Biquad.LP(lp);
        var src = new float[b.Length];
        for (int k = 0; k < count; k++)
        {
            int at = (int)(r.F() * r.F() * b.Length * 0.8f);
            float g = 0.4f + r.F() * 0.6f;
            int len = (int)(grainDecay * SR * 4);
            for (int i = 0; i < len && at + i < b.Length; i++) src[at + i] += Noise(r) * g * MathF.Exp(-i / (grainDecay * SR));
        }
        var bl = bodyLp > 0 ? Biquad.LP(bodyLp) : null;
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i);
            b[i] = l.P(h.P(src[i]));
            if (bl != null) b[i] += bl.P(Noise(r)) * Env(t, 0.004f, 0.03f) * bodyGain;
        }
        return b;
    }
    static void Steps()
    {
        D("step_grass", 5, 0.5f, (r, v) => Grains(r, 0.22f, 40, 300, 3500, 0.003f, 300, 0.8f));
        D("step_snow", 5, 0.5f, (r, v) => Grains(r, 0.26f, 90, 600, 4500, 0.0015f, 400, 0.6f));
        D("step_dirt", 5, 0.5f, (r, v) => Grains(r, 0.18f, 18, 120, 1500, 0.004f, 250, 1.2f));
        D("step_gravel", 5, 0.5f, (r, v) => Grains(r, 0.2f, 60, 1200, 6000, 0.0012f, 300, 0.5f));
        D("step_rock", 5, 0.45f, (r, v) => Grains(r, 0.14f, 12, 900, 5000, 0.0015f, 600, 0.8f));
        D("step_wood", 5, 0.55f, (r, v) =>
        {
            var b = Buf(0.22f); var bp = Biquad.BP(180 + v * 15, 4); var bp2 = Biquad.BP(520, 5);
            for (int i = 0; i < b.Length; i++) { float t = T(i), n = Noise(r) * MathF.Exp(-t / 0.006f); b[i] = bp.P(n) * 5 + bp2.P(n) * 2; }
            return b;
        });
        D("step_water", 5, 0.5f, (r, v) => SplashBuf(r, 0.32f, 0.5f));
    }

    static float[] SplashBuf(Rng r, float dur, float size)
    {
        var b = Buf(dur); var bp = Biquad.BP(900 + size * 600, 0.8f); var lp = Biquad.LP(3000);
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i);
            b[i] = lp.P(bp.P(Noise(r))) * Env(t, 0.01f, dur * 0.3f) * 3;
        }
        // bubbles
        int nb = (int)(6 * size) + 2;
        for (int k = 0; k < nb; k++) { float bf = 600 + r.F() * 900; Mix(b, Tone(0.04f, t => bf + t * 6000, 0.002f, 0.02f), r.F() * dur * 0.7f, 0.25f); }
        return b;
    }

    // ------------------------------------------------------------------ player actions
    static void Actions()
    {
        D("jump_land", 2, 0.6f, (r, v) => { var b = Grains(r, 0.25f, 50, 200, 2500, 0.003f, 200, 2f); return b; });
        D("breath_cold", 3, 0.35f, (r, v) =>
        {
            var b = Buf(1.1f); var bp = Biquad.BP(1100, 0.7f);
            for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = bp.P(Noise(r)) * MathF.Sin(MathF.PI * M.Clamp01(t / 1.05f)) * (0.6f + 0.4f * MathF.Sin(t * 3)); }
            return b;
        });
        D("eat", 3, 0.5f, (r, v) =>
        {
            var b = Buf(0.9f);
            for (int k = 0; k < 4; k++) Mix(b, Grains(r, 0.12f, 30, 800, 5000, 0.001f), k * 0.2f + r.F() * 0.04f, 0.8f);
            return b;
        });
        D("drink", 2, 0.5f, (r, v) =>
        {
            var b = Buf(1.0f);
            for (int k = 0; k < 3; k++) { Mix(b, Tone(0.09f, t => 240 + t * 900, 0.01f, 0.04f), k * 0.3f); Mix(b, Burst(0.1f, r, 0.01f, 0.03f, Biquad.BP(600, 2), 0.6f), k * 0.3f + 0.05f); }
            return b;
        });
        D("pickup", 3, 0.45f, (r, v) => Grains(r, 0.2f, 25, 1500, 7000, 0.002f, 400, 0.5f));
        D("equip", 2, 0.5f, (r, v) => { var b = Grains(r, 0.3f, 30, 1200, 6000, 0.002f); Mix(b, Click(r, 2400, 0.01f), 0.18f, 0.8f); return b; });
        D("craft", 2, 0.5f, (r, v) => { var b = Grains(r, 0.7f, 70, 900, 5000, 0.002f); Mix(b, Click(r, 900, 0.02f, 1, 0.08f), 0.3f); Mix(b, Click(r, 1100, 0.02f, 1, 0.08f), 0.5f); return b; });
        D("chop", 3, 0.75f, (r, v) =>
        {
            var b = Buf(0.45f); var bp = Biquad.BP(450 + v * 60, 3); var hp = Biquad.HP(2000);
            for (int i = 0; i < b.Length; i++) { float t = T(i), n = Noise(r); b[i] = bp.P(n) * MathF.Exp(-t / 0.05f) * 4 + hp.P(n) * MathF.Exp(-t / 0.006f) + MathF.Sin(Tau * 110 * t) * MathF.Exp(-t / 0.04f) * 0.5f; }
            return Echo(b, 0.15f, 0.2f, 1500);
        });
        D("knife_cut", 3, 0.45f, (r, v) => Slide(r, 0.25f, 3000, 1800, 1f));
        D("saw", 2, 0.5f, (r, v) =>
        {
            var b = Buf(1.4f); var bp = Biquad.BP(2200, 1.5f);
            for (int i = 0; i < b.Length; i++) { float t = T(i); float stroke = MathF.Abs(MathF.Sin(MathF.PI * t / 0.35f)); b[i] = bp.P(Noise(r)) * stroke * (0.7f + 0.3f * MathF.Sin(Tau * 90 * t)) * AR(t, 1.4f, 0.02f, 0.05f); }
            return b;
        });
        D("hammer", 2, 0.65f, (r, v) =>
        {
            var b = Buf(1.0f);
            for (int k = 0; k < 3; k++) Mix(b, Bell(0.25f, 700 + k * 20, new[] { (1f, 0.5f, 0.05f), (2.4f, 0.4f, 0.03f), (4.1f, 0.2f, 0.02f) }), k * 0.3f);
            for (int k = 0; k < 3; k++) Mix(b, Burst(0.1f, r, 0.001f, 0.015f, Biquad.LP(800), 1.5f), k * 0.3f);
            return b;
        });
        D("splash", 3, 0.65f, (r, v) => SplashBuf(r, 0.8f, 1.2f));
        D("swim", 3, 0.45f, (r, v) => SplashBuf(r, 0.6f, 0.7f));
        D("body_fall", 2, 0.7f, (r, v) => { var b = Grains(r, 0.5f, 60, 100, 2000, 0.004f, 150, 3f); return b; });
        D("hurt", 3, 0.6f, (r, v) => Voice(0.32f, t => 150 + v * 20 - t * 80, new[] { (600f, 2f, 1f), (1200f, 3f, 0.6f), (2500f, 4f, 0.2f) }, 0.6f, 0.01f, 0.15f, r, 0, 0, 0.1f));
        D("heartbeat", 1, 0.6f, (r, v) =>
        {
            var b = Buf(0.9f);
            Mix(b, Tone(0.12f, t => 55 - t * 60, 0.005f, 0.08f), 0); Mix(b, Tone(0.12f, t => 50 - t * 60, 0.005f, 0.08f), 0.22f, 0.7f);
            return b;
        });
        D("cough", 2, 0.55f, (r, v) =>
        {
            var b = Buf(0.9f);
            for (int k = 0; k < 2 + v; k++) Mix(b, Burst(0.18f, r, 0.005f, 0.05f, Biquad.BP(700, 1.2f), 1.5f), k * 0.25f);
            return b;
        });
        D("zipper", 1, 0.45f, (r, v) =>
        {
            var b = Buf(0.5f);
            for (float t = 0; t < 0.4f; t += 0.008f + r.F() * 0.004f) Mix(b, Click(r, 4000, 0.0015f, 1, 0.01f), t, 0.6f);
            return b;
        });
        D("door_open", 2, 0.55f, (r, v) => { var b = Creak(r, 0.9f, 220 + v * 60); Mix(b, Click(r, 1800, 0.01f), 0, 0.7f); return b; });
        D("door_close", 2, 0.65f, (r, v) =>
        {
            var b = Buf(0.5f); var bp = Biquad.BP(160, 2); var lp = Biquad.LP(900);
            for (int i = 0; i < b.Length; i++) { float t = T(i), n = Noise(r) * MathF.Exp(-t / 0.01f); b[i] = bp.P(n) * 6 + lp.P(n) * 0.5f; }
            Mix(b, Click(r, 2000, 0.01f), 0.03f, 0.8f);
            return b;
        });
        D("door_locked", 1, 0.5f, (r, v) => { var b = Buf(0.5f); for (int k = 0; k < 3; k++) Mix(b, Click(r, 1400 + k * 200, 0.015f, 1, 0.06f), k * 0.12f); return b; });
        D("ladder", 3, 0.5f, (r, v) => { var b = Buf(0.25f); var bp = Biquad.BP(380, 5); for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = bp.P(Noise(r) * MathF.Exp(-t / 0.005f)) * 5; } return b; });
        D("match_strike", 2, 0.5f, (r, v) =>
        {
            var b = Buf(1.0f); var hp = Biquad.HP(2500); var bp = Biquad.BP(1500, 0.7f);
            for (int i = 0; i < b.Length; i++) { float t = T(i), n = Noise(r); b[i] = hp.P(n) * AR(t, 0.15f, 0.01f, 0.05f) * 1.2f + bp.P(n) * Env(t - 0.12f < 0 ? 0 : t - 0.12f, 0.03f, 0.25f) * (t > 0.12f ? 0.8f : 0); }
            return b;
        });
        D("campfire_light", 1, 0.6f, (r, v) =>
        {
            var b = Buf(2.0f); var lp = Biquad.LP(700);
            for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = lp.P(Noise(r)) * AR(t, 2f, 0.6f, 1f) * 0.8f + (r.F() < 0.002f * t ? Noise(r) * 0.8f : 0); }
            return b;
        });
        D("cook_sizzle", 1, 0.4f, (r, v) =>
        {
            var b = Buf(1.6f); var hp = Biquad.HP(1800); var lp = new LP1(7000);
            for (int i = 0; i < b.Length; i++) { float t = T(i); float crackle = r.F() < 0.02f ? Noise(r) * 1.5f : 0; b[i] = lp.P(hp.P(Noise(r) * 0.4f + crackle)) * AR(t, 1.6f, 0.05f, 0.3f); }
            return b;
        });
        D("pour", 1, 0.45f, (r, v) =>
        {
            var b = Buf(1.2f); var bp = Biquad.BP(800, 1);
            for (int i = 0; i < b.Length; i++) { float t = T(i); if (i % 128 == 0) bp.Set(700 + t * 500 + r.F() * 200, 1.5f); b[i] = bp.P(Noise(r)) * AR(t, 1.2f, 0.05f, 0.2f); }
            return b;
        });
        D("cash", 2, 0.5f, (r, v) =>
        {
            var b = Buf(0.8f);
            for (int k = 0; k < 5 + v * 2; k++) Mix(b, Bell(0.3f, 2500 + r.F() * 1500, new[] { (1f, 0.5f, 0.08f), (2.7f, 0.3f, 0.05f), (5.1f, 0.15f, 0.03f) }), r.F() * 0.45f, 0.6f);
            return b;
        });
        D("camera_shutter", 1, 0.55f, (r, v) => { var b = Buf(0.3f); Mix(b, Click(r, 3500, 0.006f), 0); Mix(b, Slide(r, 0.05f, 2000, 3000, 0.5f), 0.02f); Mix(b, Click(r, 2800, 0.008f), 0.09f); return b; });
        D("whistle", 1, 0.5f, (r, v) => { var b = Buf(0.9f); Mix(b, Tone(0.3f, t => 2100 + t * 600, 0.02f, 0.05f), 0); Mix(b, Tone(0.35f, t => 2600 - t * 400, 0.02f, 0.08f), 0.4f); return b; });
        D("caller_deer", 2, 0.6f, (r, v) => { var b = Buf(1.0f); for (int k = 0; k < 3; k++) Mix(b, Voice(0.18f, t => 150 - t * 100, new[] { (450f, 3f, 1f), (1000f, 3f, 0.5f) }, 0.4f, 0.01f, 0.08f, r), k * 0.28f); return b; });
        D("caller_predator", 2, 0.55f, (r, v) => Voice(1.4f, t => 1400 + 500 * MathF.Sin(t * 14) * MathF.Sin(t * 2.3f), new[] { (2000f, 2f, 1f), (3500f, 3f, 0.4f) }, 0.15f, 0.05f, 0.2f, r, 0, 0, 0.05f, t => 0.6f + 0.4f * MathF.Abs(MathF.Sin(t * 9))));
        D("caller_duck", 2, 0.6f, (r, v) => { var b = Buf(1.4f); for (int k = 0; k < 5; k++) Mix(b, Voice(0.14f, t => 330 - t * 300, new[] { (1000f, 3f, 1f), (2400f, 5f, 0.4f) }, 0.15f, 0.01f, 0.05f, r), k * 0.19f, 1 - k * 0.12f); return b; });
        D("caller_boar", 2, 0.6f, (r, v) => { var b = Buf(1.2f); for (int k = 0; k < 4; k++) Mix(b, Voice(0.15f, t => 100, new[] { (400f, 2.5f, 1f), (900f, 3f, 0.5f) }, 0.7f, 0.01f, 0.08f, r, 0, 0, 0.2f), k * 0.25f); return b; });
    }

    static float[] Creak(Rng r, float dur, float f0)
    {
        var b = Buf(dur); var bp = Biquad.BP(f0 * 3, 3); var bp2 = Biquad.BP(f0 * 7, 4);
        var jl = new LP1(8);
        float ph = 0;
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i);
            float f = f0 * (1 + 0.3f * MathF.Sin(t * 5) + jl.P(Noise(r)) * 1.5f);
            ph += f / SR;
            // stick-slip friction: a pulse train
            float pulse = (ph - MathF.Floor(ph)) < 0.08f ? 1 : 0;
            b[i] = (bp.P(pulse) * 2 + bp2.P(pulse)) * AR(t, dur, 0.05f, 0.2f);
        }
        return b;
    }

    // ------------------------------------------------------------------ fishing
    static void Fishing()
    {
        D("cast", 2, 0.5f, (r, v) =>
        {
            var b = Slide(r, 0.45f, 600, 2600, 1f);
            var z = Buf(0.7f); Mix(z, b, 0);
            for (float t = 0.3f; t < 0.65f; t += 0.012f) Mix(z, Click(r, 4200, 0.002f, 1, 0.01f), t, 0.15f);
            return z;
        });
        D("reel", 2, 0.45f, (r, v) => { var b = Buf(0.5f); for (float t = 0; t < 0.45f; t += 0.025f) Mix(b, Click(r, 3000 + v * 400, 0.003f, 1, 0.015f), t, 0.7f); return b; });
        D("line_tension", 2, 0.35f, (r, v) => Creak(r, 0.6f, 500 + v * 150));
        D("fish_bite", 2, 0.55f, (r, v) => { var b = Buf(0.35f); Mix(b, Tone(0.08f, t => 700 - t * 4000, 0.002f, 0.04f), 0); Mix(b, SplashBuf(r, 0.25f, 0.2f), 0.02f, 0.5f); return b; });
        D("fish_splash", 2, 0.6f, (r, v) => SplashBuf(r, 0.6f, 0.9f));
    }

    // ------------------------------------------------------------------ ui
    static void Ui()
    {
        D("ui_click", 1, 0.35f, (r, v) => Bell(0.05f, 1800, new[] { (1f, 1f, 0.012f), (2.1f, 0.3f, 0.006f) }));
        D("ui_hover", 1, 0.2f, (r, v) => Bell(0.03f, 2600, new[] { (1f, 1f, 0.006f) }));
        D("ui_open", 1, 0.35f, (r, v) => { var b = Grains(r, 0.25f, 30, 1000, 5000, 0.002f); Mix(b, Bell(0.2f, 880, new[] { (1f, 0.5f, 0.08f), (2f, 0.2f, 0.05f) }), 0.02f, 0.5f); return b; });
        D("ui_close", 1, 0.3f, (r, v) => { var b = Grains(r, 0.2f, 25, 1000, 5000, 0.002f); Mix(b, Bell(0.2f, 660, new[] { (1f, 0.5f, 0.08f), (2f, 0.2f, 0.05f) }), 0.02f, 0.5f); return b; });
        D("ui_error", 1, 0.35f, (r, v) => { var b = Buf(0.35f); Mix(b, Tone(0.12f, t => 220, 0.005f, 0.03f), 0); Mix(b, Tone(0.15f, t => 185, 0.005f, 0.05f), 0.14f); var lp = new LP1(1200); for (int i = 0; i < b.Length; i++) b[i] = lp.P(b[i]); return b; });
        D("ui_confirm", 1, 0.35f, (r, v) => { var b = Buf(0.5f); Mix(b, Bell(0.3f, 660, new[] { (1f, 1f, 0.1f), (3f, 0.15f, 0.05f) }), 0); Mix(b, Bell(0.35f, 990, new[] { (1f, 1f, 0.12f), (3f, 0.15f, 0.05f) }), 0.09f); return b; });
        D("journal", 2, 0.35f, (r, v) =>
        {
            var b = Buf(0.9f); var bp = Biquad.BP(3500, 1.5f); var m = new LP1(14);
            for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = bp.P(Noise(r)) * MathF.Max(0, m.P(Noise(r)) * 6 + 0.3f) * AR(t, 0.9f, 0.03f, 0.1f); }
            return b;
        });
        D("map_open", 2, 0.45f, (r, v) => { var b = Grains(r, 0.7f, 120, 700, 6000, 0.003f); return b; });
        D("level_up", 1, 0.4f, (r, v) =>
        {
            var b = Buf(1.6f);
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f };
            for (int k = 0; k < 4; k++) Mix(b, Bell(1.0f, notes[k], new[] { (1f, 0.7f, 0.4f), (2f, 0.2f, 0.25f), (3.01f, 0.1f, 0.15f) }), k * 0.11f, 0.8f);
            return b;
        });
        D("discovery", 1, 0.4f, (r, v) =>
        {
            var b = Buf(2.6f);
            float[] notes = { 293.66f, 440f, 392f };
            for (int k = 0; k < 3; k++)
            {
                var p = Pluck(1.8f, notes[k], r, 0.997f, 0.3f);
                Mix(b, p, k * 0.42f, 0.8f);
                Mix(b, Bell(1.5f, notes[k] * 2, new[] { (1f, 0.25f, 0.5f) }), k * 0.42f, 0.5f);
            }
            return b;
        });
    }

    // ------------------------------------------------------------------ loops (positional)
    static void Loops()
    {
        D("fire_loop", 1, 0.5f, (r, v) =>
        {
            var b = Buf(6.5f); var lp = Biquad.LP(500); var hp = Biquad.HP(1500); var flick = new LP1(3);
            for (int i = 0; i < b.Length; i++)
            {
                float n = Noise(r);
                float pop = r.F() < 0.0009f ? 1.5f : r.F() < 0.004f ? 0.5f : 0;
                b[i] = lp.P(n) * (0.35f + 0.25f * flick.P(Noise(r)) * 8) + hp.P(pop * Noise(r));
            }
            // decay pops into crackles
            var o = new float[b.Length]; var l2 = new LP1(4000);
            for (int i = 0; i < b.Length; i++) o[i] = l2.P(b[i]);
            return Loop(o, 0.5f);
        }, true);
        D("engine_loop", 1, 0.55f, (r, v) =>
        {
            // whole number of cycles of a 45 Hz firing pulse in 2 s for seamless looping
            var b = Buf(2f); var lp = Biquad.LP(700); var bp = Biquad.BP(180, 2);
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i); float ph = t * 45f;
                float p = MathF.Pow(MathF.Max(0, MathF.Sin(Tau * ph)), 6) + 0.6f * MathF.Pow(MathF.Max(0, MathF.Sin(Tau * ph * 0.5f + 1)), 8);
                b[i] = lp.P(p + Noise(r) * 0.15f) + bp.P(Noise(r)) * 0.3f;
            }
            return Loop(b, 0.2f);
        }, true);
        D("generator_loop", 1, 0.45f, (r, v) =>
        {
            var b = Buf(2f); var lp = Biquad.LP(1200);
            for (int i = 0; i < b.Length; i++) { float t = T(i); float ph = t * 60f; b[i] = lp.P(MathF.Pow(MathF.Max(0, MathF.Sin(Tau * ph)), 4) + MathF.Sin(Tau * 120 * t) * 0.3f + Noise(r) * 0.2f); }
            return Loop(b, 0.2f);
        }, true);
        D("radio_static", 1, 0.35f, (r, v) =>
        {
            var b = Buf(4f); var bp = Biquad.BP(1800, 0.6f); var m = new LP1(2);
            for (int i = 0; i < b.Length; i++) b[i] = bp.P(Noise(r)) * (0.6f + 0.4f * m.P(Noise(r)) * 5) + (r.F() < 0.0005f ? Noise(r) : 0);
            return Loop(b, 0.4f);
        }, true);
        D("stove_loop", 1, 0.4f, (r, v) =>
        {
            var b = Buf(4f); var lp = Biquad.LP(350); var m = new LP1(1.5f);
            for (int i = 0; i < b.Length; i++) b[i] = lp.P(Noise(r)) * (0.8f + 0.2f * m.P(Noise(r)) * 5);
            return Loop(b, 0.4f);
        }, true);
    }

    // ------------------------------------------------------------------ ambience beds (2D loops)
    static void Ambience()
    {
        D("amb_wind", 1, 0.6f, (r, v) =>
        {
            var b = Buf(14f); var lp = Biquad.LP(400, 0.9f); var bp = Biquad.BP(600, 2f); var g = new LP1(0.25f); var g2 = new LP1(0.6f);
            for (int i = 0; i < b.Length; i++)
            {
                if (i % 256 == 0) bp.Set(450 + 400 * MathF.Abs(g2.P(Noise(r)) * 20), 3);
                float gust = 0.55f + MathF.Abs(g.P(Noise(r))) * 40f;
                float n = Noise(r);
                b[i] = (lp.P(n) * 1.2f + bp.P(n) * 0.35f) * gust;
            }
            return Loop(b, 2f);
        }, true);
        D("amb_trees", 1, 0.5f, (r, v) =>
        {
            var b = Buf(12f); var hp = Biquad.HP(1500); var lp = Biquad.LP(5500); var g = new LP1(0.5f); var fl = new LP1(12);
            for (int i = 0; i < b.Length; i++)
            {
                float gust = 0.4f + MathF.Abs(g.P(Noise(r))) * 30f;
                b[i] = lp.P(hp.P(Noise(r))) * gust * (0.7f + 0.3f * fl.P(Noise(r)) * 6);
            }
            return Loop(b, 2f);
        }, true);
        D("amb_rain", 1, 0.55f, (r, v) =>
        {
            var b = Buf(8f); var lp = Biquad.LP(2500); var hp = Biquad.HP(400);
            var drops = new float[b.Length];
            for (int k = 0; k < 9000; k++) { int at = (int)(r.F() * (b.Length - 200)); float g = r.F(); g *= g; for (int i = 0; i < 60; i++) drops[at + i] += Noise(r) * g * MathF.Exp(-i / 8f); }
            for (int i = 0; i < b.Length; i++) b[i] = lp.P(hp.P(Noise(r) * 0.35f + drops[i] * 0.8f));
            return Loop(b, 0.8f);
        }, true);
        D("amb_rain_in", 1, 0.5f, (r, v) =>
        {
            // rain on a roof heard from inside: dull, with occasional drips
            var b = Buf(8f); var lp = Biquad.LP(600); var lp2 = Biquad.LP(600);
            for (int i = 0; i < b.Length; i++) b[i] = lp2.P(lp.P(Noise(r))) * 1.5f;
            for (int k = 0; k < 14; k++) { float bf = 900 + r.F() * 400; Mix(b, Tone(0.05f, t => bf - t * 3000, 0.002f, 0.03f), 0.3f + r.F() * 7f, 0.25f); }
            return Loop(b, 0.8f);
        }, true);
        D("amb_blizzard", 1, 0.6f, (r, v) =>
        {
            var b = Buf(12f); var bp = Biquad.BP(1400, 0.6f); var lp = Biquad.LP(300); var g = new LP1(0.4f); var w = new LP1(0.9f);
            for (int i = 0; i < b.Length; i++)
            {
                if (i % 256 == 0) bp.Set(1000 + 900 * MathF.Abs(w.P(Noise(r)) * 15), 0.8f);
                float gust = 0.5f + MathF.Abs(g.P(Noise(r))) * 35f;
                float n = Noise(r);
                b[i] = (bp.P(n) * 0.8f + lp.P(n) * 1.3f) * gust;
            }
            return Loop(b, 2f);
        }, true);
        D("amb_river", 1, 0.55f, (r, v) =>
        {
            var b = Buf(8f); var lp = Biquad.LP(900); var bp = Biquad.BP(1800, 1.5f); var m = new LP1(4);
            for (int i = 0; i < b.Length; i++) { float n = Noise(r); b[i] = lp.P(n) * 0.9f + bp.P(n) * (0.25f + MathF.Abs(m.P(Noise(r))) * 4f); }
            for (int k = 0; k < 60; k++) { float bf = 500 + r.F() * 700; Mix(b, Tone(0.05f, t => bf + t * 5000, 0.003f, 0.03f), r.F() * 7.8f, 0.12f); }
            return Loop(b, 0.8f);
        }, true);
        D("amb_lake", 1, 0.5f, (r, v) =>
        {
            var b = Buf(10f); var lp = Biquad.LP(500); var hp = Biquad.HP(120);
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i);
                float swell = MathF.Pow(MathF.Max(0, MathF.Sin(Tau * t / 2.5f + MathF.Sin(t) * 0.5f)), 3);
                b[i] = hp.P(lp.P(Noise(r))) * (0.15f + swell);
            }
            for (int k = 0; k < 20; k++) { float bf = 700 + r.F() * 600; Mix(b, Tone(0.04f, t => bf + t * 4000, 0.003f, 0.02f), r.F() * 9.5f, 0.08f); }
            return Loop(b, 1f);
        }, true);
        D("amb_insects", 1, 0.4f, (r, v) =>
        {
            var b = Buf(6f);
            // a few crickets with their own chirp rates
            for (int c = 0; c < 5; c++)
            {
                float f = 3800 + r.F() * 1400, rate = 1.5f + r.F() * 2.5f, g = 0.3f + r.F() * 0.7f, off = r.F();
                for (int i = 0; i < b.Length; i++)
                {
                    float t = T(i);
                    float chirp = (t * rate + off) % 1f < 0.12f ? 1 : 0;
                    float pulse = MathF.Max(0, MathF.Sin(Tau * 30 * t));
                    b[i] += MathF.Sin(Tau * f * t) * chirp * pulse * g * 0.3f;
                }
            }
            var lp = new LP1(6000); for (int i = 0; i < b.Length; i++) b[i] = lp.P(b[i]);
            return Loop(b, 0.5f);
        }, true);
        D("amb_room", 1, 0.3f, (r, v) =>
        {
            var b = Buf(6f); var lp = Biquad.LP(220);
            for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = lp.P(Noise(r)) + MathF.Sin(Tau * 50 * t) * 0.03f; }
            return Loop(b, 0.5f);
        }, true);
        D("amb_town", 1, 0.45f, (r, v) =>
        {
            var b = Buf(10f); var lp = Biquad.LP(350);
            for (int i = 0; i < b.Length; i++) b[i] = lp.P(Noise(r)) * 0.6f;
            // murmur of distant voices
            for (int k = 0; k < 18; k++) { float pf = 120 + r.F() * 80; Mix(b, Voice(0.6f + r.F() * 0.8f, t => pf + 30 * MathF.Sin(t * 7), new[] { (500f, 3f, 1f), (1200f, 4f, 0.5f) }, 0.2f, 0.1f, 0.2f, r, 4, 0.05f, 0.1f), r.F() * 9f, 0.08f); }
            var lp2 = new LP1(1500); for (int i = 0; i < b.Length; i++) b[i] = lp2.P(b[i]);
            return Loop(b, 1f);
        }, true);
    }

    // ------------------------------------------------------------------ misc
    static void Misc()
    {
        // a rifle shot rolling back off the hills: low, slow, lumpy (Player.GunEcho plays it a moment after the shot)
        D("shot_roll", 3, 0.8f, (r, v) =>
        {
            float d = 2.4f + v * 0.3f;
            var b = Buf(d); var lp = Biquad.LP(220); var lp2 = Biquad.LP(260); var m = new LP1(4);
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i);
                float lump = 0.45f + MathF.Abs(m.P(Noise(r))) * 9f;
                float env = M.SmoothStep(0, 0.06f, t) * MathF.Exp(-t / 0.7f);
                b[i] = lp2.P(lp.P(Noise(r))) * 3.5f * lump * env;
            }
            return b;
        });
        D("thunder", 3, 0.95f, (r, v) =>
        {
            float d = 5f;
            var b = Buf(d); var lp = Biquad.LP(160); var lp2 = Biquad.LP(160); var m = new LP1(3); var hp = Biquad.HP(800);
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i);
                float roll = 0.5f + MathF.Abs(m.P(Noise(r))) * 12f;
                float n = Noise(r);
                b[i] = lp2.P(lp.P(n)) * 4f * roll * AR(t, d, 0.08f, 2.5f) + (v == 0 ? hp.P(n) * MathF.Exp(-t / 0.05f) : 0);
            }
            return b;
        });
        D("radio_voice", 3, 0.5f, (r, v) =>
        {
            float d = 2.2f + v * 0.5f;
            var b = Buf(d);
            float t0 = 0.05f;
            while (t0 < d - 0.3f)
            {
                float syl = 0.08f + r.F() * 0.16f;
                float f1 = 400 + r.F() * 500, f2 = 1100 + r.F() * 1200;
                float pitch = 110 + r.F() * 70 + v * 15;
                Mix(b, Voice(syl, t => pitch + 20 * MathF.Sin(t * 20), new[] { (f1, 4f, 1f), (f2, 5f, 0.6f) }, 0.2f, 0.01f, 0.03f, r), t0);
                t0 += syl + (r.F() < 0.2f ? 0.2f : 0.02f);
            }
            var bp = Biquad.BP(1300, 0.7f); var bp2 = Biquad.BP(1300, 0.7f);
            for (int i = 0; i < b.Length; i++) { float y = bp2.P(bp.P(b[i] * 3)); b[i] = MathF.Tanh(y * 2) * 0.8f + Noise(r) * 0.06f; }
            return b;
        });
        D("radio_beep", 1, 0.4f, (r, v) => { var b = Buf(0.5f); Mix(b, Tone(0.12f, t => 1000, 0.003f, 0.01f), 0); Mix(b, Tone(0.12f, t => 1000, 0.003f, 0.01f), 0.22f); return b; });
        D("train_horn_far", 1, 0.55f, (r, v) =>
        {
            float d = 3.5f;
            var b = Buf(d); var lp = Biquad.LP(800);
            float[] f = { 220f, 277.2f, 329.6f };
            for (int i = 0; i < b.Length; i++)
            {
                float t = T(i), y = 0;
                foreach (var ff in f) y += Saw(t * ff * (1 + 0.002f * MathF.Sin(t * 3)));
                b[i] = lp.P(y) * AR(t, 2.6f, 0.15f, 0.5f);
            }
            return Echo(Echo(b, 0.6f, 0.4f, 600), 1.3f, 0.3f, 500);
        });
        D("metal_creak", 2, 0.5f, (r, v) => Creak(r, 1.6f, 90 + v * 40));
    }
}

using System;
using Godot;

namespace NF;

/// <summary>
/// Tiny DSP toolkit for synthesising every sound in the game (no audio files ship with Northern Frontier).
/// Everything is mono float buffers at <see cref="SR"/> Hz, converted to 16-bit AudioStreamWAV at the end.
/// </summary>
public static class Dsp
{
    public const int SR = 22050;
    public const float Tau = MathF.PI * 2f;

    public static float[] Buf(float seconds) => new float[Math.Max(1, (int)(seconds * SR))];
    public static float T(int i) => i / (float)SR;
    public static float Noise(Rng r) => r.F() * 2f - 1f;

    /// <summary>Attack (linear) then exponential decay.</summary>
    public static float Env(float t, float attack, float decay) => t < attack ? t / attack : MathF.Exp(-(t - attack) / decay);
    /// <summary>Attack / sustain / release envelope over a fixed duration (smooth).</summary>
    public static float AR(float t, float dur, float attack, float release)
    {
        if (t < 0 || t > dur) return 0;
        float a = attack > 0 ? M.SmoothStep(0, attack, t) : 1;
        float r = release > 0 ? M.SmoothStep(dur, dur - release, t) : 1;
        return a * r;
    }

    public sealed class LP1
    {
        float _a, _y;
        public LP1(float fc) => Set(fc);
        public void Set(float fc) => _a = 1f - MathF.Exp(-Tau * Math.Clamp(fc, 1f, SR * 0.49f) / SR);
        public float P(float x) { _y += _a * (x - _y); return _y; }
    }
    public sealed class HP1
    {
        readonly LP1 _l;
        public HP1(float fc) => _l = new LP1(fc);
        public float P(float x) => x - _l.P(x);
    }

    /// <summary>RBJ cookbook biquad.</summary>
    public sealed class Biquad
    {
        float b0, b1, b2, a1, a2, x1, x2, y1, y2;
        public int Type; // 0 lp, 1 bp, 2 hp
        public static Biquad LP(float f, float q = 0.707f) { var b = new Biquad { Type = 0 }; b.Set(f, q); return b; }
        public static Biquad BP(float f, float q = 1f) { var b = new Biquad { Type = 1 }; b.Set(f, q); return b; }
        public static Biquad HP(float f, float q = 0.707f) { var b = new Biquad { Type = 2 }; b.Set(f, q); return b; }
        public void Set(float f, float q)
        {
            f = Math.Clamp(f, 10f, SR * 0.45f);
            float w = Tau * f / SR, cs = MathF.Cos(w), sn = MathF.Sin(w), al = sn / (2 * q);
            float a0 = 1 + al;
            switch (Type)
            {
                case 0: b0 = (1 - cs) / 2; b1 = 1 - cs; b2 = (1 - cs) / 2; break;
                case 1: b0 = al; b1 = 0; b2 = -al; break;
                default: b0 = (1 + cs) / 2; b1 = -(1 + cs); b2 = (1 + cs) / 2; break;
            }
            a1 = -2 * cs; a2 = 1 - al;
            b0 /= a0; b1 /= a0; b2 /= a0; a1 /= a0; a2 /= a0;
        }
        public float P(float x)
        {
            float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            x2 = x1; x1 = x; y2 = y1; y1 = y;
            if (float.IsNaN(y) || float.IsInfinity(y)) { x1 = x2 = y1 = y2 = 0; return 0; }
            return y;
        }
    }

    /// <summary>Naive sawtooth from a phase in cycles (0..1). Fine for low pitches; we filter afterwards.</summary>
    public static float Saw(float ph) => 2f * (ph - MathF.Floor(ph)) - 1f;
    public static float Sin(float ph) => MathF.Sin(Tau * ph);
    public static float Tri(float ph) { float p = ph - MathF.Floor(ph); return p < 0.5f ? 4 * p - 1 : 3 - 4 * p; }

    public static float Peak(float[] b) { float m = 0; foreach (var v in b) { float a = MathF.Abs(v); if (a > m) m = a; } return m; }
    public static float Rms(float[] b) { double s = 0; foreach (var v in b) s += v * v; return (float)Math.Sqrt(s / Math.Max(1, b.Length)); }

    public static float[] Normalize(float[] b, float peak)
    {
        float p = Peak(b);
        if (p < 1e-6f) return b;
        float k = peak / p;
        for (int i = 0; i < b.Length; i++) b[i] *= k;
        return b;
    }

    /// <summary>Short fade in/out to avoid clicks.</summary>
    public static float[] Fade(float[] b, float inSec = 0.002f, float outSec = 0.01f)
    {
        int fi = Math.Min(b.Length, (int)(inSec * SR)), fo = Math.Min(b.Length, (int)(outSec * SR));
        for (int i = 0; i < fi; i++) b[i] *= i / (float)fi;
        for (int i = 0; i < fo; i++) b[b.Length - 1 - i] *= i / (float)fo;
        return b;
    }

    /// <summary>Makes a buffer loop seamlessly: crossfades the last <paramref name="fadeSec"/> into the start and trims it.</summary>
    public static float[] Loop(float[] b, float fadeSec)
    {
        int f = Math.Min(b.Length / 3, (int)(fadeSec * SR));
        int n = b.Length - f;
        var o = new float[n];
        Array.Copy(b, o, n);
        for (int i = 0; i < f; i++)
        {
            float t = i / (float)f;
            // equal-power crossfade of the tail into the head
            o[i] = b[i] * MathF.Sin(t * MathF.PI / 2) + b[n + i] * MathF.Cos(t * MathF.PI / 2);
        }
        return o;
    }

    /// <summary>Add a copy of <paramref name="src"/> into <paramref name="dst"/> at an offset.</summary>
    public static void Mix(float[] dst, float[] src, float atSec, float gain = 1)
    {
        int o = (int)(atSec * SR);
        for (int i = 0; i < src.Length && o + i < dst.Length; i++) if (o + i >= 0) dst[o + i] += src[i] * gain;
    }

    /// <summary>Simple outdoor slap-back echo (one low-passed reflection plus a faint second).</summary>
    public static float[] Echo(float[] b, float delaySec, float gain, float lp = 1200f)
    {
        int d = (int)(delaySec * SR);
        var f = new LP1(lp);
        var o = (float[])b.Clone();
        for (int i = d; i < o.Length; i++) o[i] += f.P(b[i - d]) * gain;
        int d2 = d * 2 + d / 3;
        var f2 = new LP1(lp * 0.6f);
        for (int i = d2; i < o.Length; i++) o[i] += f2.P(b[i - d2]) * gain * 0.45f;
        return o;
    }

    public static AudioStreamWav ToWav(float[] b, bool loop)
    {
        var bytes = new byte[b.Length * 2];
        for (int i = 0; i < b.Length; i++)
        {
            float v = b[i];
            if (float.IsNaN(v)) v = 0;
            short s = (short)(Math.Clamp(v, -1f, 1f) * 32767f);
            bytes[i * 2] = (byte)(s & 0xFF);
            bytes[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        var w = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = SR, Stereo = false, Data = bytes };
        if (loop) { w.LoopMode = AudioStreamWav.LoopModeEnum.Forward; w.LoopBegin = 0; w.LoopEnd = b.Length; }
        return w;
    }

    /// <summary>
    /// Formant voice: a buzzy source (saw + noise) through parallel band-pass "vocal tract" filters.
    /// Used for animal calls, grunts, quacks, radio chatter.
    /// </summary>
    public static float[] Voice(float dur, Func<float, float> f0, (float f, float q, float g)[] formants, float noise, float attack, float release,
        Rng r, float vibRate = 0, float vibDepth = 0, float jitter = 0, Func<float, float> amp = null, float sineMix = 0)
    {
        var b = Buf(dur);
        var fs = new Biquad[formants.Length];
        for (int k = 0; k < fs.Length; k++) fs[k] = Biquad.BP(formants[k].f, formants[k].q);
        float ph = 0, jit = 0;
        var jl = new LP1(30);
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i);
            jit = jl.P(Noise(r)) * jitter;
            float f = f0(t) * (1 + vibDepth * MathF.Sin(Tau * vibRate * t) + jit);
            ph += f / SR;
            float src = Saw(ph) * (1 - sineMix) + Sin(ph) * sineMix + Noise(r) * noise;
            float y = 0;
            for (int k = 0; k < fs.Length; k++) y += fs[k].P(src) * formants[k].g;
            if (sineMix > 0) y += Sin(ph) * sineMix * 0.5f;
            float e = AR(t, dur, attack, release) * (amp?.Invoke(t) ?? 1);
            b[i] = y * e;
        }
        return b;
    }

    /// <summary>Struck/bell tone: inharmonic partials with individual decays.</summary>
    public static float[] Bell(float dur, float f, (float ratio, float gain, float decay)[] partials, float attack = 0.002f)
    {
        var b = Buf(dur);
        for (int i = 0; i < b.Length; i++)
        {
            float t = T(i), y = 0;
            foreach (var p in partials) y += MathF.Sin(Tau * f * p.ratio * t) * p.gain * MathF.Exp(-t / p.decay);
            b[i] = y * (t < attack ? t / attack : 1);
        }
        return b;
    }

    /// <summary>Filtered noise burst with an attack/decay envelope.</summary>
    public static float[] Burst(float dur, Rng r, float attack, float decay, Biquad f, float gain = 1)
    {
        var b = Buf(dur);
        for (int i = 0; i < b.Length; i++) { float t = T(i); b[i] = f.P(Noise(r)) * Env(t, attack, decay) * gain; }
        return b;
    }

    /// <summary>Karplus-Strong plucked string.</summary>
    public static float[] Pluck(float dur, float f, Rng r, float damp = 0.996f, float bright = 0.5f)
    {
        var b = Buf(dur);
        int n = Math.Max(2, (int)(SR / f));
        var line = new float[n];
        var lp = new LP1(800 + bright * 4000);
        for (int i = 0; i < n; i++) line[i] = lp.P(Noise(r));
        int idx = 0;
        for (int i = 0; i < b.Length; i++)
        {
            int nx = (idx + 1) % n;
            float v = line[idx];
            line[idx] = (v + line[nx]) * 0.5f * damp;
            b[i] = v;
            idx = nx;
        }
        return b;
    }
}

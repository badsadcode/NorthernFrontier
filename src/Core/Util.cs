using System;
using System.Runtime.CompilerServices;

namespace NF;

/// <summary>Deterministic hashing helpers. Everything procedural in the world derives from these,
/// so the same seed always gives the same geography, buildings and loot tables.</summary>
public static class Hash
{
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint U(uint x)
    {
        x ^= x >> 16; x *= 0x7feb352d; x ^= x >> 15; x *= 0x846ca68b; x ^= x >> 16;
        return x;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static uint U(int a, int b, uint seed = 0) => U((uint)a * 0x9E3779B1u ^ U((uint)b * 0x85EBCA77u ^ seed));
    public static uint U(int a, int b, int c, uint seed = 0) => U(U(a, b, seed) ^ (uint)c * 0xC2B2AE3Du);
    /// <summary>0..1 float from ints</summary>
    public static float F(int a, int b, uint seed = 0) => (U(a, b, seed) & 0xFFFFFF) / 16777216f;
    public static float F(int a, int b, int c, uint seed = 0) => (U(a, b, c, seed) & 0xFFFFFF) / 16777216f;
    public static uint Str(string s)
    {
        uint h = 2166136261;
        foreach (char ch in s) { h ^= ch; h *= 16777619; }
        return U(h);
    }
}

/// <summary>Small fast seeded RNG (xorshift-ish). Not for crypto, perfect for trees.</summary>
public class Rng
{
    uint _s;
    public Rng(uint seed) { _s = seed == 0 ? 0x1234567u : seed; Next(); }
    public Rng(string seed) : this(Hash.Str(seed)) { }
    public uint Next() { _s ^= _s << 13; _s ^= _s >> 17; _s ^= _s << 5; return _s; }
    public float F() => (Next() & 0xFFFFFF) / 16777216f;
    public float Range(float a, float b) => a + (b - a) * F();
    public int Int(int maxExclusive) => maxExclusive <= 0 ? 0 : (int)(Next() % (uint)maxExclusive);
    public int Range(int a, int bExclusive) => a + Int(bExclusive - a);
    public bool Chance(float p) => F() < p;
    public T Pick<T>(T[] a) => a[Int(a.Length)];
    public T Pick<T>(System.Collections.Generic.IList<T> a) => a[Int(a.Count)];
    public float Gauss() { float u = Math.Max(1e-6f, F()), v = F(); return MathF.Sqrt(-2f * MathF.Log(u)) * MathF.Cos(MathF.Tau * v); }
    public T Weighted<T>(System.Collections.Generic.IList<(T item, float w)> items)
    {
        float t = 0; foreach (var i in items) t += i.w;
        float r = F() * t;
        foreach (var i in items) { r -= i.w; if (r <= 0) return i.item; }
        return items[^1].item;
    }
}

/// <summary>2D gradient noise + fractal helpers. Engine-free so world generation can run on worker threads.</summary>
public static class Noise
{
    static readonly float[] GX = new float[16], GY = new float[16];
    static Noise()
    {
        for (int i = 0; i < 16; i++) { float a = i * MathF.Tau / 16f + 0.3f; GX[i] = MathF.Cos(a); GY[i] = MathF.Sin(a); }
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static float Grad(int ix, int iy, float dx, float dy, uint seed)
    {
        uint h = Hash.U(ix, iy, seed) & 15;
        return GX[h] * dx + GY[h] * dy;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static float Fade(float t) => t * t * t * (t * (t * 6 - 15) + 10);

    /// <summary>Perlin-style gradient noise, roughly -1..1</summary>
    public static float Perlin(float x, float y, uint seed)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        float a = Grad(ix, iy, fx, fy, seed), b = Grad(ix + 1, iy, fx - 1, fy, seed);
        float c = Grad(ix, iy + 1, fx, fy - 1, seed), d = Grad(ix + 1, iy + 1, fx - 1, fy - 1, seed);
        float u = Fade(fx), v = Fade(fy);
        return 1.41f * (a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v);
    }
    public static float Fbm(float x, float y, uint seed, int oct, float lac = 2f, float gain = 0.5f)
    {
        float s = 0, amp = 1, norm = 0;
        for (int i = 0; i < oct; i++) { s += Perlin(x, y, seed + (uint)i * 101) * amp; norm += amp; amp *= gain; x *= lac; y *= lac; }
        return s / norm;
    }
    /// <summary>Ridged multifractal 0..1: sharp crests, good for mountain ranges.</summary>
    public static float Ridged(float x, float y, uint seed, int oct)
    {
        float s = 0, amp = 0.5f, w = 1f, norm = 0;
        for (int i = 0; i < oct; i++)
        {
            float n = 1f - MathF.Abs(Perlin(x, y, seed + (uint)i * 131));
            n *= n; n *= w; w = Math.Clamp(n * 2f, 0, 1);
            s += n * amp; norm += amp; amp *= 0.5f; x *= 2.03f; y *= 2.03f;
        }
        return s / norm;
    }
    /// <summary>Value noise 0..1 (cheap, blobby).</summary>
    public static float Value(float x, float y, uint seed)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = Fade(x - ix), fy = Fade(y - iy);
        float a = Hash.F(ix, iy, seed), b = Hash.F(ix + 1, iy, seed), c = Hash.F(ix, iy + 1, seed), d = Hash.F(ix + 1, iy + 1, seed);
        return a + (b - a) * fx + (c - a) * fy + (a - b - c + d) * fx * fy;
    }
}

public static class M
{
    public static float Clamp01(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    public static float Lerp(float a, float b, float t) => a + (b - a) * t;
    public static float SmoothStep(float a, float b, float x) { float t = Clamp01((x - a) / (b - a)); return t * t * (3 - 2 * t); }
    public static float InvLerp(float a, float b, float v) => Clamp01((v - a) / (b - a));
    /// <summary>Distance from point p to segment ab in 2D, plus parameter t along it.</summary>
    public static float SegDist(float px, float pz, float ax, float az, float bx, float bz, out float t)
    {
        float dx = bx - ax, dz = bz - az, l2 = dx * dx + dz * dz;
        t = l2 < 1e-6f ? 0 : Math.Clamp(((px - ax) * dx + (pz - az) * dz) / l2, 0, 1);
        float cx = ax + dx * t - px, cz = az + dz * t - pz;
        return MathF.Sqrt(cx * cx + cz * cz);
    }
    public static float Approach(float v, float target, float delta) => v < target ? MathF.Min(v + delta, target) : MathF.Max(v - delta, target);
    public static float WrapAngle(float a) { while (a > MathF.PI) a -= MathF.Tau; while (a < -MathF.PI) a += MathF.Tau; return a; }
}

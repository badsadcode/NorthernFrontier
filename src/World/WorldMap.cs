using System;
using System.Collections.Generic;

namespace NF;

/// <summary>
/// The finished, immutable geography of the territory: a 16 km square with macro height on an 8 m grid,
/// water levels, region weights and clearance masks, plus the lists of lakes, rivers, roads, settlements
/// and points of interest. Built once by <see cref="WorldGen"/> from the fixed world seed.
/// Coordinates: x east, z south (z = 0 is the northern edge), y up, metres.
/// </summary>
public class WorldMap
{
    public const float Size = 16384f;
    public const int Cell = 8;
    public const int N = (int)(Size / Cell) + 1; // 2049
    public const float NoWater = -9999f;
    public const float DetailStep = 4f; // terrain mesh vertex spacing at full detail

    public uint Seed;
    public float[] H = new float[N * N];
    public float[] Water = new float[N * N];
    public byte[] Region = new byte[N * N];
    public byte[] Clear = new byte[N * N];   // 255 = no vegetation (roads, buildings, water)
    public byte[] Detail = new byte[N * N];  // amplitude of small-scale relief (0 = flat: roads, yards)
    public byte[] Dirt = new byte[N * N];    // terrain paint: worn ground (roads, yards)
    public byte[] Rock = new byte[N * N];    // ruggedness (blended region roughness)

    public List<Lake> Lakes = new();
    public List<River> Rivers = new();
    public List<Road> Roads = new();
    public List<Settlement> Settlements = new();
    public List<Poi> Pois = new();

    public static int Idx(int i, int j) => j * N + i;
    public static bool InGrid(int i, int j) => i >= 0 && j >= 0 && i < N && j < N;

    float SampleF(float[] g, float x, float z)
    {
        float fx = Math.Clamp(x / Cell, 0, N - 1.001f), fz = Math.Clamp(z / Cell, 0, N - 1.001f);
        int i = (int)fx, j = (int)fz; float u = fx - i, v = fz - j;
        int k = j * N + i;
        float a = g[k], b = g[k + 1], c = g[k + N], d = g[k + N + 1];
        return a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v;
    }
    float SampleB(byte[] g, float x, float z)
    {
        float fx = Math.Clamp(x / Cell, 0, N - 1.001f), fz = Math.Clamp(z / Cell, 0, N - 1.001f);
        int i = (int)fx, j = (int)fz; float u = fx - i, v = fz - j;
        int k = j * N + i;
        float a = g[k], b = g[k + 1], c = g[k + N], d = g[k + N + 1];
        return (a + (b - a) * u + (c - a) * v + (a - b - c + d) * u * v) / 255f;
    }

    public float MacroHeight(float x, float z) => SampleF(H, x, z);
    public float ClearAt(float x, float z) => SampleB(Clear, x, z);
    public float DirtAt(float x, float z) => SampleB(Dirt, x, z);
    public float RockAt(float x, float z) => SampleB(Rock, x, z);

    /// <summary>Height of a terrain mesh vertex (on the 4 m lattice, or any coarser multiple).</summary>
    public float VertexHeight(float x, float z)
    {
        float h = SampleF(H, x, z);
        float amp = SampleB(Detail, x, z);
        if (amp > 0.01f)
        {
            float rough = SampleB(Rock, x, z);
            float n = Noise.Fbm(x / 55f, z / 55f, Seed + 77, 3) * (1.6f + 2.5f * rough);
            n += Noise.Perlin(x / 13f, z / 13f, Seed + 91) * (0.25f + 0.6f * rough);
            h += n * amp;
        }
        return h;
    }

    /// <summary>Exact walkable ground height, matching the full-detail mesh triangles.</summary>
    public float GroundHeight(float x, float z)
    {
        const float S = DetailStep;
        float fx = x / S, fz = z / S;
        int i = (int)MathF.Floor(fx), j = (int)MathF.Floor(fz);
        float u = fx - i, v = fz - j;
        float x0 = i * S, z0 = j * S;
        float h00 = VertexHeight(x0, z0), h11 = VertexHeight(x0 + S, z0 + S);
        // mesh splits each quad along the (0,0)-(1,1) diagonal
        if (u >= v) { float h10 = VertexHeight(x0 + S, z0); return h00 + (h10 - h00) * u + (h11 - h10) * v; }
        else { float h01 = VertexHeight(x0, z0 + S); return h00 + (h11 - h01) * u + (h01 - h00) * v; }
    }

    public float GroundNormalY(float x, float z)
    {
        float hx = GroundHeight(x + 1.5f, z) - GroundHeight(x - 1.5f, z);
        float hz = GroundHeight(x, z + 1.5f) - GroundHeight(x, z - 1.5f);
        return 3f / MathF.Sqrt(hx * hx + hz * hz + 9f);
    }

    /// <summary>Water surface height at a point, or NoWater.</summary>
    public float WaterLevel(float x, float z)
    {
        int i = (int)MathF.Round(x / Cell), j = (int)MathF.Round(z / Cell);
        if (!InGrid(i, j)) return NoWater;
        return Water[Idx(i, j)];
    }
    /// <summary>Depth of water above the ground (0 when dry).</summary>
    public float WaterDepth(float x, float z)
    {
        float w = WaterLevel(x, z);
        if (w <= NoWater + 1) return 0;
        return MathF.Max(0, w - GroundHeight(x, z));
    }

    public RegionId RegionAt(float x, float z)
    {
        int i = Math.Clamp((int)MathF.Round(x / Cell), 0, N - 1), j = Math.Clamp((int)MathF.Round(z / Cell), 0, N - 1);
        return (RegionId)Region[Idx(i, j)];
    }

    public bool InBounds(float x, float z, float margin = 0) => x > margin && z > margin && x < Size - margin && z < Size - margin;

    public Settlement NearestSettlement(float x, float z, out float dist)
    {
        Settlement best = null; dist = float.MaxValue;
        foreach (var s in Settlements) { float d = MathF.Sqrt((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z)); if (d < dist) { dist = d; best = s; } }
        return best;
    }

    // ---- Road queries (spatial hash of segments) ----
    Dictionary<long, List<(Road r, int i)>> _roadHash;
    const float RoadHashCell = 128f;
    static long RKey(int a, int b) => ((long)a << 32) ^ (uint)b;
    public void BuildRoadHash()
    {
        _roadHash = new();
        foreach (var r in Roads)
            for (int i = 0; i + 1 < r.Pts.Count; i++)
            {
                var a = r.Pts[i]; var b = r.Pts[i + 1];
                int i0 = (int)MathF.Floor(MathF.Min(a.x, b.x) / RoadHashCell), i1 = (int)MathF.Floor(MathF.Max(a.x, b.x) / RoadHashCell);
                int j0 = (int)MathF.Floor(MathF.Min(a.z, b.z) / RoadHashCell), j1 = (int)MathF.Floor(MathF.Max(a.z, b.z) / RoadHashCell);
                for (int ii = i0; ii <= i1; ii++) for (int jj = j0; jj <= j1; jj++)
                {
                    long k = RKey(ii, jj);
                    if (!_roadHash.TryGetValue(k, out var l)) _roadHash[k] = l = new();
                    l.Add((r, i));
                }
            }
    }
    /// <summary>Nearest road (any kind but rail unless asked) within ~128 m.</summary>
    public float RoadDistance(float x, float z, out Road road, out int seg, bool includeRail = false)
    {
        road = null; seg = -1; float best = 1e9f;
        if (_roadHash == null) return best;
        int ci = (int)MathF.Floor(x / RoadHashCell), cj = (int)MathF.Floor(z / RoadHashCell);
        for (int di = -1; di <= 1; di++) for (int dj = -1; dj <= 1; dj++)
        {
            if (!_roadHash.TryGetValue(RKey(ci + di, cj + dj), out var l)) continue;
            foreach (var (r, i) in l)
            {
                if (r.Kind == RoadKind.Rail && !includeRail) continue;
                var a = r.Pts[i]; var b = r.Pts[i + 1];
                float d = M.SegDist(x, z, a.x, a.z, b.x, b.z, out _);
                if (d < best) { best = d; road = r; seg = i; }
            }
        }
        return best;
    }
}

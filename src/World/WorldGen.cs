using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;

namespace NF;

/// <summary>
/// Builds the territory from the fixed seed. Hand-placed "design" (where regions, rivers, lakes and towns are)
/// plus seeded noise (how they look). Runs in a couple of seconds on worker threads; nothing here touches Godot.
/// Order matters: base relief → lakes → rivers → settlements → roads → railway → POIs → masks.
/// </summary>
public static class WorldGen
{
    public const uint DefaultSeed = 0x5EB1A7u;
    const int N = WorldMap.N, C = WorldMap.Cell;
    static float S => WorldMap.Size;

    public static Action<string> Progress = _ => { };
    static Stopwatch _st = new();
    static void Stage(string name) { if (_st.IsRunning) Godot.GD.Print($"[WorldGen]   {_last}: {_st.ElapsedMilliseconds} ms"); _last = name; _st.Restart(); Progress(name); }
    static string _last = "";

    // Region "anchors": a region is the set of points nearest to one of its anchors (domain-warped).
    static readonly (RegionId r, float x, float z)[] Anchors =
    {
        (RegionId.SouthernTaiga, 5200, 13900), (RegionId.SouthernTaiga, 2000, 14800), (RegionId.SouthernTaiga, 8400, 14600),
        (RegionId.WhitewaterValley, 3000, 9800), (RegionId.WhitewaterValley, 5200, 11000),
        (RegionId.LakeSeverny, 8700, 9300), (RegionId.LakeSeverny, 10200, 10400),
        (RegionId.IronRidge, 3400, 5200), (RegionId.IronRidge, 1400, 7000), (RegionId.IronRidge, 5600, 4600),
        (RegionId.NorthernTundra, 8000, 1500), (RegionId.NorthernTundra, 3000, 1600), (RegionId.NorthernTundra, 13000, 1500),
        (RegionId.ForgottenDistrict, 8600, 5000), (RegionId.ForgottenDistrict, 10800, 5200),
        (RegionId.BlackPine, 12800, 12800), (RegionId.BlackPine, 14800, 15000), (RegionId.BlackPine, 11000, 14800),
        (RegionId.EasternHighlands, 13600, 6400), (RegionId.EasternHighlands, 14800, 9400), (RegionId.EasternHighlands, 14600, 3600),
    };

    public static WorldMap Generate(uint seed = DefaultSeed)
    {
        var sw = Stopwatch.StartNew();
        var w = new WorldMap { Seed = seed };
        Stage("Raising mountains"); BaseRelief(w);
        Stage("Filling lakes"); var lakes = DesignLakes(w); foreach (var l in lakes) CarveLake(w, l); w.Lakes = lakes;
        Stage("Carving rivers"); Rivers(w);
        foreach (var l in lakes) CarveLake(w, l); // tidy shores after river valleys
        Stage("Founding settlements"); Settlements(w);
        Stage("Laying roads"); RoadsBetweenSettlements(w);
        Stage("Laying the railway"); Railway(w);
        Stage("Scattering places"); PlacePois(w);
        Stage("Clearing tracks"); Tracks(w);
        Stage("Finishing"); FinalMasks(w);
        w.BuildRoadHash(); Stage("done"); _st.Reset();
        Godot.GD.Print($"[WorldGen] seed {seed:X} in {sw.ElapsedMilliseconds} ms: {w.Lakes.Count} lakes, {w.Rivers.Count} rivers, {w.Roads.Count} roads, {w.Settlements.Count} settlements, {w.Pois.Count} POIs");
        return w;
    }

    // ------------------------------------------------------------------ relief
    static void BaseRelief(WorldMap w)
    {
        uint sd = w.Seed;
        var regs = RegionInfo.All;
        Parallel.For(0, N, j =>
        {
            Span<float> wt = stackalloc float[8];
            for (int i = 0; i < N; i++)
            {
                float x = i * C, z = j * C;
                // domain warp for organic region borders
                float wx = x + Noise.Fbm(x / 2600f, z / 2600f, sd + 1, 3) * 900f;
                float wz = z + Noise.Fbm(x / 2600f + 31, z / 2600f + 17, sd + 2, 3) * 900f;
                wt.Clear();
                float dmin = 1e9f;
                Span<float> dr = stackalloc float[8];
                for (int r = 0; r < 8; r++) dr[r] = 1e9f;
                foreach (var a in Anchors)
                {
                    float d = MathF.Sqrt((wx - a.x) * (wx - a.x) + (wz - a.z) * (wz - a.z));
                    if (d < dr[(int)a.r]) dr[(int)a.r] = d;
                    if (d < dmin) dmin = d;
                }
                float tot = 0; int best = 0;
                for (int r = 0; r < 8; r++) { float v = MathF.Exp(-(dr[r] - dmin) / 420f); wt[r] = v; tot += v; if (dr[r] <= dmin) best = r; }
                float baseH = 0, hills = 0, mount = 0, rough = 0;
                for (int r = 0; r < 8; r++) { float k = wt[r] / tot; baseH += regs[r].Base * k; hills += regs[r].Hills * k; mount += regs[r].Mountains * k; rough += regs[r].Rough * k; }

                float cont = Noise.Fbm(x / 5200f, z / 5200f, sd + 5, 3) * 45f;
                float hill = Noise.Fbm(x / 760f, z / 760f, sd + 6, 5) * hills;
                float small = Noise.Fbm(x / 190f, z / 190f, sd + 7, 3) * hills * 0.22f;
                float ridge = Noise.Ridged(x / 2100f, z / 2100f, sd + 8, 6);
                float mm = Noise.Fbm(x / 3000f, z / 3000f, sd + 9, 2) * 0.5f + 0.5f; // where mountains are allowed
                float m = ridge * mount * M.SmoothStep(0.25f, 0.75f, mm + mount / 900f);
                float h = baseH + cont + hill + small + m;
                // terraces on rugged ground: rocky benches and small cliffs
                if (rough > 0.55f)
                {
                    float step = 14f;
                    float tq = MathF.Floor(h / step) * step + step * M.SmoothStep(0.7f, 1f, (h / step) - MathF.Floor(h / step));
                    h = M.Lerp(h, tq, (rough - 0.55f) * 0.9f);
                }
                // world rim: mountains that close the territory
                float edge = MathF.Min(MathF.Min(x, S - x), MathF.Min(z, S - z)) + Noise.Fbm(x / 1500f, z / 1500f, sd + 11, 3) * 650f;
                float rim = M.SmoothStep(1100f, 0f, edge);
                h += rim * rim * (260f + 260f * Noise.Ridged(x / 900f, z / 900f, sd + 10, 4));
                int k2 = j * N + i;
                w.H[k2] = h;
                w.Region[k2] = (byte)best;
                w.Rock[k2] = (byte)(Math.Clamp(rough + rim * 0.5f, 0, 1) * 255);
                w.Detail[k2] = 255;
                w.Water[k2] = WorldMap.NoWater;
            }
        });
    }

    static float Slope(WorldMap w, int i, int j)
    {
        i = Math.Clamp(i, 1, N - 2); j = Math.Clamp(j, 1, N - 2);
        float dx = (w.H[WorldMap.Idx(i + 1, j)] - w.H[WorldMap.Idx(i - 1, j)]) / (2 * C);
        float dz = (w.H[WorldMap.Idx(i, j + 1)] - w.H[WorldMap.Idx(i, j - 1)]) / (2 * C);
        return MathF.Sqrt(dx * dx + dz * dz);
    }
    public static float SlopeAt(WorldMap w, float x, float z) => Slope(w, (int)(x / C), (int)(z / C));

    // ------------------------------------------------------------------ lakes
    static List<Lake> DesignLakes(WorldMap w)
    {
        var L = new List<Lake>
        {
            new() { Name = "Lake Severny", X = 8700, Z = 9400, Rx = 1450, Rz = 980, Ang = 0.3f, Main = true },
            new() { Name = "Tikhoye", X = 2800, Z = 13300, Rx = 380, Rz = 270, Ang = 0.6f },
            new() { Name = "Marsh Pond", X = 2100, Z = 11700, Rx = 300, Rz = 230, Ang = -0.4f },
            new() { Name = "Chornoye", X = 12500, Z = 14200, Rx = 420, Rz = 300, Ang = 1.1f },
            new() { Name = "Gornoye", X = 14100, Z = 9500, Rx = 340, Rz = 250, Ang = 0.2f },
            new() { Name = "Rudnichny Tarn", X = 2500, Z = 4300, Rx = 230, Rz = 180, Ang = 0.9f },
            new() { Name = "Old Reservoir", X = 9900, Z = 6700, Rx = 460, Rz = 290, Ang = -0.2f },
            new() { Name = "Belyi Pond", X = 5000, Z = 2100, Rx = 320, Rz = 210, Ang = 0.1f },
            new() { Name = "Dolgoye", X = 11600, Z = 1500, Rx = 520, Rz = 200, Ang = 0.4f },
            new() { Name = "Kruglyi", X = 7000, Z = 3200, Rx = 210, Rz = 200, Ang = 0f },
            new() { Name = "Yamal Pond", X = 13800, Z = 2900, Rx = 260, Rz = 200, Ang = -0.6f },
            new() { Name = "Mokroye", X = 6200, Z = 12300, Rx = 260, Rz = 190, Ang = 0.8f },
        };
        uint k = 0;
        foreach (var l in L)
        {
            l.Seed = w.Seed + 500 + k++;
            // level: a bit below the average shore height
            float sum = 0; int n = 0;
            for (int a = 0; a < 48; a++)
            {
                float t = a / 48f * MathF.Tau;
                LakeLocal(l, MathF.Cos(t) * 1.15f, MathF.Sin(t) * 1.15f, out float x, out float z);
                sum += w.MacroHeight(x, z); n++;
            }
            l.Level = MathF.Round(sum / n - (l.Main ? 6f : 3f), 1);
        }
        return L;
    }
    static void LakeLocal(Lake l, float u, float v, out float x, out float z)
    {
        float c = MathF.Cos(l.Ang), s = MathF.Sin(l.Ang);
        float lx = u * l.Rx, lz = v * l.Rz;
        x = l.X + lx * c - lz * s; z = l.Z + lx * s + lz * c;
    }
    /// <summary>Normalised lake radius at world point (1 = shoreline), with a noisy outline.</summary>
    public static float LakeR(Lake l, float x, float z)
    {
        float dx = x - l.X, dz = z - l.Z, c = MathF.Cos(l.Ang), s = MathF.Sin(l.Ang);
        float u = (dx * c + dz * s) / l.Rx, v = (-dx * s + dz * c) / l.Rz;
        float r = MathF.Sqrt(u * u + v * v);
        float a = MathF.Atan2(v, u);
        float wob = 1f + 0.16f * Noise.Perlin(MathF.Cos(a) * 1.7f + 5, MathF.Sin(a) * 1.7f + 5, l.Seed) + 0.06f * Noise.Perlin(MathF.Cos(a) * 5f, MathF.Sin(a) * 5f, l.Seed + 1);
        return r / wob;
    }
    static void CarveLake(WorldMap w, Lake l)
    {
        float R = MathF.Max(l.Rx, l.Rz) * 1.9f;
        int i0 = Math.Max(0, (int)((l.X - R) / C)), i1 = Math.Min(N - 1, (int)((l.X + R) / C));
        int j0 = Math.Max(0, (int)((l.Z - R) / C)), j1 = Math.Min(N - 1, (int)((l.Z + R) / C));
        float depth = l.Main ? 22f : 7f;
        Parallel.For(j0, j1 + 1, j =>
        {
            for (int i = i0; i <= i1; i++)
            {
                int k = j * N + i; float x = i * C, z = j * C;
                float r = LakeR(l, x, z);
                float h = w.H[k];
                if (r < 1f)
                {
                    float bed = l.Level - 0.6f - depth * MathF.Pow(M.SmoothStep(1f, 0.25f, r), 0.8f);
                    h = MathF.Min(h, bed);
                    w.Water[k] = l.Level;
                    w.Detail[k] = (byte)Math.Min(w.Detail[k], (int)(60 * M.SmoothStep(0.6f, 1f, r)));
                }
                else if (r < 1.7f)
                {
                    // gentle shore that never dips below the water (keeps the lake closed)
                    float shore = l.Level + 0.4f + (r - 1f) * (l.Main ? 30f : 14f);
                    float t = M.SmoothStep(1.7f, 1.0f, r);
                    h = M.Lerp(h, MathF.Max(MathF.Min(h, shore), l.Level + 0.4f), t);
                    if (r < 1.12f) w.Detail[k] = (byte)Math.Min(w.Detail[k], (int)(255 * M.SmoothStep(1f, 1.12f, r) * 0.5f));
                }
                w.H[k] = h;
            }
        });
    }

    // ------------------------------------------------------------------ rivers
    static void Rivers(WorldMap w)
    {
        Lake sev = w.Lakes[0];
        var design = new (string name, float[] pts, float w0, float w1, int endLake, int startLake, int joins)[]
        {
            ("Whitewater", new float[] { 3300, 4700, 2900, 6800, 2500, 8600, 3200, 10000, 4300, 11100, 5800, 10900, 6800, 10200, 7600, 9600 }, 8, 30, 0, -1, -1),
            ("Kholodnaya", new float[] { 13200, 2100, 11300, 3000, 9900, 3600, 9300, 5000, 9050, 6300, 8950, 7600, 8800, 8700 }, 6, 22, 0, -1, -1),
            ("Vostochka", new float[] { 14600, 5200, 13300, 7000, 12000, 8300, 10600, 9100, 10050, 9350 }, 6, 16, 0, -1, -1),
            ("Severka", new float[] { 9900, 9900, 10800, 11000, 11600, 12200, 12600, 13300, 13600, 14900, 14300, 16700 }, 26, 34, -1, 0, -1),
            ("Taiga Creek", new float[] { 1500, 15300, 2600, 13700, 3600, 12400, 4300, 11150 }, 4, 10, -1, -1, 0),
            ("Black Creek", new float[] { 15200, 10100, 13800, 11200, 12700, 12350 }, 4, 9, -1, -1, 3),
        };
        foreach (var d in design)
        {
            var rv = new River { Name = d.name, W0 = d.w0, W1 = d.w1 };
            // subdivide + meander
            var raw = new List<(float x, float z)>();
            for (int p = 0; p + 2 < d.pts.Length; p += 2)
            {
                float ax = d.pts[p], az = d.pts[p + 1], bx = d.pts[p + 2], bz = d.pts[p + 3];
                float len = MathF.Sqrt((bx - ax) * (bx - ax) + (bz - az) * (bz - az));
                int steps = Math.Max(2, (int)(len / 16f));
                float nx = -(bz - az) / len, nz = (bx - ax) / len;
                for (int s = 0; s < steps; s++)
                {
                    float t = s / (float)steps;
                    float x = ax + (bx - ax) * t, z = az + (bz - az) * t;
                    float mea = Noise.Fbm(x / 700f, z / 700f, w.Seed + 33 + (uint)rv.Name.Length, 3) * 160f;
                    float taper = M.SmoothStep(0, 0.15f, t) * M.SmoothStep(1, 0.85f, t);
                    raw.Add((x + nx * mea * (0.35f + 0.65f * taper), z + nz * mea * (0.35f + 0.65f * taper)));
                }
            }
            raw.Add((d.pts[^2], d.pts[^1]));
            // downstream floor
            float endLevel = -1e9f;
            if (d.endLake >= 0) endLevel = w.Lakes[d.endLake].Level;
            if (d.joins >= 0)
            {
                var other = w.Rivers[d.joins];
                float bd = 1e9f; foreach (var q in other.Pts) { float dd = (q.x - raw[^1].x) * (q.x - raw[^1].x) + (q.z - raw[^1].z) * (q.z - raw[^1].z); if (dd < bd) { bd = dd; endLevel = q.level; } }
            }
            // levels: monotonically descending, hugging the (smoothed) terrain
            var hs = raw.Select(p => w.MacroHeight(p.x, p.z)).ToArray();
            for (int it = 0; it < 4; it++) { var c = (float[])hs.Clone(); for (int a = 1; a + 1 < hs.Length; a++) hs[a] = MathF.Min(c[a], (c[a - 1] + c[a] + c[a + 1]) / 3f); }
            float total = 0; var dist = new float[raw.Count];
            for (int a = 1; a < raw.Count; a++) { total += MathF.Sqrt((raw[a].x - raw[a - 1].x) * (raw[a].x - raw[a - 1].x) + (raw[a].z - raw[a - 1].z) * (raw[a].z - raw[a - 1].z)); dist[a] = total; }
            float level = d.startLake >= 0 ? w.Lakes[d.startLake].Level : hs[0] - 1.5f;
            for (int a = 0; a < raw.Count; a++)
            {
                float t = dist[a] / MathF.Max(1, total);
                float ds = a > 0 ? dist[a] - dist[a - 1] : 0;
                float target = hs[a] - 1.2f;
                if (d.startLake >= 0 && a < 30) target = level; // leave the lake level
                level = MathF.Min(level - ds * 0.0006f, target);
                if (endLevel > -1e8f) level = MathF.Max(level, endLevel + (total - dist[a]) * 0.0004f);
                rv.Pts.Add((raw[a].x, raw[a].z, level, M.Lerp(d.w0, d.w1, t)));
            }
            w.Rivers.Add(rv);
            CarveRiver(w, rv);
        }
    }

    static void CarveRiver(WorldMap w, River rv)
    {
        // nearest-segment field within the valley radius, then reshape terrain
        float maxW = MathF.Max(rv.W0, rv.W1);
        float V = 140 + maxW * 6f;
        int n = N * N;
        var best = new Dictionary<int, (float d, float lev, float wid)>();
        for (int a = 0; a + 1 < rv.Pts.Count; a++)
        {
            var p = rv.Pts[a]; var q = rv.Pts[a + 1];
            int i0 = Math.Max(0, (int)((MathF.Min(p.x, q.x) - V) / C)), i1 = Math.Min(N - 1, (int)((MathF.Max(p.x, q.x) + V) / C) + 1);
            int j0 = Math.Max(0, (int)((MathF.Min(p.z, q.z) - V) / C)), j1 = Math.Min(N - 1, (int)((MathF.Max(p.z, q.z) + V) / C) + 1);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float d = M.SegDist(i * C, j * C, p.x, p.z, q.x, q.z, out float t);
                    if (d > V) continue;
                    int k = j * N + i;
                    if (!best.TryGetValue(k, out var b) || d < b.d) best[k] = (d, M.Lerp(p.level, q.level, t), M.Lerp(p.width, q.width, t));
                }
        }
        foreach (var (k, b) in best)
        {
            float h = w.H[k];
            float half = b.wid * 0.5f;
            float vr = 140 + b.wid * 6f;
            float x = (k % N) * C, z = (k / N) * C;
            float slope = 0.07f + 0.05f * (Noise.Perlin(x / 400f, z / 400f, w.Seed + 41) + 1);
            float tgt = b.lev + 0.9f + MathF.Max(0, b.d - half) * slope;
            float blend = M.SmoothStep(vr * 0.45f, vr, b.d);
            h = MathF.Min(h, M.Lerp(tgt, h, blend));
            if (b.d < half)
            {
                float depth = 1.2f + b.wid * 0.07f;
                h = MathF.Min(h, b.lev - 0.4f - depth * (1 - (b.d / half) * (b.d / half)));
                w.Water[k] = MathF.Max(w.Water[k], b.lev);
            }
            else if (b.d < half + 5f)
            {
                h = MathF.Min(h, b.lev + 0.15f + (b.d - half) * 0.25f);
                h = MathF.Max(h, b.lev - 0.6f);
                if (h < b.lev) w.Water[k] = MathF.Max(w.Water[k], b.lev);
            }
            if (b.d < half + 14f) w.Detail[k] = (byte)Math.Min(w.Detail[k], (int)(255 * M.SmoothStep(half, half + 14f, b.d) * 0.6f));
            w.H[k] = h;
        }
    }

    // ------------------------------------------------------------------ settlements
    static void Settlements(WorldMap w)
    {
        var design = new (string name, SettlementKind kind, float x, float z, string faction, string blurb, string[] svc, int pop)[]
        {
            ("Kedrovka", SettlementKind.HuntingVillage, 5200, 13600, "hunters", "A cedar-log hunting village. The Association keeps its lodge here.", new[] { "general", "hunting", "butcher", "tavern", "doctor", "board", "lodging", "realty" }, 9),
            ("Belaya Rechka", SettlementKind.FishingVillage, 3350, 10500, "coop", "Fishermen's huts and smokehouses along the Whitewater.", new[] { "general", "fishing", "butcher", "tavern", "board", "lodging" }, 8),
            ("Ozyorsk", SettlementKind.LakeTown, 7250, 8450, "coop", "The biggest town on Lake Severny. Market, workshops and the Cooperative office.", new[] { "general", "gunsmith", "mechanic", "doctor", "tavern", "board", "lodging", "hunting", "realty", "fishing" }, 14),
            ("Rudny", SettlementKind.MiningSettlement, 4700, 6650, "timber", "A grey mining settlement clinging to Iron Ridge.", new[] { "general", "mechanic", "doctor", "board", "tavern" }, 9),
            ("Polyarny", SettlementKind.TradingPost, 9000, 2400, "traders", "A fur-trading post on the edge of the tundra.", new[] { "general", "hunting", "butcher", "board", "lodging" }, 6),
            ("Perevalnoye", SettlementKind.HighlandVillage, 13100, 7700, "coop", "A pass village where the weather decides everything.", new[] { "general", "doctor", "board", "tavern", "lodging" }, 7),
            ("Lesnoy", SettlementKind.LoggingCamp, 10500, 12950, "timber", "Northern Timber Company's logging camp. Sawdust and diesel.", new[] { "general", "mechanic", "board", "butcher", "tavern" }, 9),
            ("Razyezd 47", SettlementKind.RailwayTown, 11300, 4850, "traders", "A railway siding that refused to die. Free Traders run the market.", new[] { "general", "gunsmith", "board", "tavern", "mechanic", "lodging" }, 8),
        };
        int id = 0;
        foreach (var d in design)
        {
            // search near the design spot for gentle dry ground
            float bx = d.x, bz = d.z, bestScore = 1e9f;
            var rng = new Rng(w.Seed + (uint)id * 97);
            for (int t = 0; t < 160; t++)
            {
                float x = t == 0 ? d.x : d.x + rng.Range(-420f, 420f), z = t == 0 ? d.z : d.z + rng.Range(-420f, 420f);
                if (Wet(w, x, z, 70)) continue;
                float sc = SlopeAt(w, x, z) * 3f + SlopeAt(w, x + 40, z) + SlopeAt(w, x - 40, z) + SlopeAt(w, x, z + 40) + SlopeAt(w, x, z - 40);
                sc += MathF.Sqrt((x - d.x) * (x - d.x) + (z - d.z) * (z - d.z)) / 2000f;
                if (sc < bestScore) { bestScore = sc; bx = x; bz = z; }
            }
            var s = new Settlement
            {
                Id = id++, Name = d.name, Kind = d.kind, X = bx, Z = bz, Radius = d.kind == SettlementKind.LakeTown ? 140 : 105,
                Faction = d.faction, Blurb = d.blurb, Population = d.pop, Region = w.RegionAt(bx, bz), Rot = rng.Range(0, MathF.Tau)
            };
            s.Services.AddRange(d.svc);
            s.Y = Flatten(w, bx, bz, s.Radius, s.Radius * 1.8f, true);
            w.Settlements.Add(s);
        }
    }

    static bool Wet(WorldMap w, float x, float z, float r)
    {
        for (int a = 0; a < 9; a++)
        {
            float t = a / 8f * MathF.Tau; float rr = a == 8 ? 0 : r;
            if (w.WaterLevel(x + MathF.Cos(t) * rr, z + MathF.Sin(t) * rr) > WorldMap.NoWater + 1) return true;
        }
        return false;
    }

    /// <summary>Flatten a pad; returns the pad height. Never fills below water level.</summary>
    static float Flatten(WorldMap w, float x, float z, float r, float falloff, bool dirt, float strength = 1f)
    {
        float sum = 0; int n = 0;
        for (int a = 0; a < 16; a++) { float t = a / 16f * MathF.Tau; sum += w.MacroHeight(x + MathF.Cos(t) * r * 0.5f, z + MathF.Sin(t) * r * 0.5f); n++; }
        float y = (sum / n + w.MacroHeight(x, z)) * 0.5f;
        // never flatten a pad below a nearby lake's surface (keeps shores dry)
        foreach (var l in w.Lakes) if (LakeR(l, x, z) < 2.2f) y = MathF.Max(y, l.Level + 0.8f);
        float wl = w.WaterLevel(x, z);
        float R = r + falloff;
        int i0 = Math.Max(0, (int)((x - R) / C)), i1 = Math.Min(N - 1, (int)((x + R) / C) + 1);
        int j0 = Math.Max(0, (int)((z - R) / C)), j1 = Math.Min(N - 1, (int)((z + R) / C) + 1);
        for (int j = j0; j <= j1; j++)
            for (int i = i0; i <= i1; i++)
            {
                int k = j * N + i;
                float d = MathF.Sqrt((i * C - x) * (i * C - x) + (j * C - z) * (j * C - z));
                if (d > R) continue;
                if (w.Water[k] > WorldMap.NoWater + 1) continue;
                float t = M.SmoothStep(R, r, d) * strength;
                float before = w.H[k];
                w.H[k] = M.Lerp(w.H[k], y, t);
                foreach (var l in w.Lakes) { float lr = LakeR(l, i * C, j * C); if (lr > 1f && lr < 1.4f && w.H[k] < l.Level + 0.4f) w.H[k] = MathF.Max(before, l.Level + 0.4f); }
                float inner = M.SmoothStep(r + falloff * 0.3f, r * 0.6f, d);
                w.Detail[k] = (byte)Math.Min(w.Detail[k], (int)(255 * (1 - inner * 0.9f)));
                if (dirt) w.Dirt[k] = (byte)Math.Max(w.Dirt[k], (int)(inner * 150));
                w.Clear[k] = (byte)Math.Max(w.Clear[k], (int)(255 * M.SmoothStep(r * 1.05f, r * 0.75f, d)));
            }
        return y;
    }

    // ------------------------------------------------------------------ roads
    const int RC = 32; // pathfinding cell
    static int RN => (int)(S / RC);

    static float[] _rh; static byte[] _rw; // pathfinding grid cache: height, water (1 river, 2 lake)
    static void PreparePathGrid(WorldMap w)
    {
        int rn = RN; _rh = new float[rn * rn]; _rw = new byte[rn * rn];
        Parallel.For(0, rn, j =>
        {
            for (int i = 0; i < rn; i++)
            {
                float cx = i * RC + RC / 2, cz = j * RC + RC / 2;
                _rh[j * rn + i] = w.MacroHeight(cx, cz);
                if (w.WaterLevel(cx, cz) > WorldMap.NoWater + 1)
                {
                    byte v = 1; foreach (var l in w.Lakes) if (LakeR(l, cx, cz) < 1.02f) { v = 2; break; }
                    _rw[j * rn + i] = v;
                }
            }
        });
    }
    static List<(float x, float z)> FindPath(WorldMap w, float ax, float az, float bx, float bz, float[] roadBonus, bool rail = false)
    {
        int rn = RN;
        int si = Math.Clamp((int)(ax / RC), 0, rn - 1), sj = Math.Clamp((int)(az / RC), 0, rn - 1);
        int ti = Math.Clamp((int)(bx / RC), 0, rn - 1), tj = Math.Clamp((int)(bz / RC), 0, rn - 1);
        var g = new float[rn * rn]; Array.Fill(g, float.MaxValue);
        var from = new int[rn * rn]; Array.Fill(from, -1);
        var pq = new PriorityQueue<int, float>();
        int s0 = sj * rn + si, goal = tj * rn + ti;
        g[s0] = 0; pq.Enqueue(s0, 0);
        int[] di = { 1, -1, 0, 0, 1, 1, -1, -1, 2, 2, -2, -2, 1, -1, 1, -1 }, dj = { 0, 0, 1, -1, 1, -1, 1, -1, 1, -1, 1, -1, 2, 2, -2, -2 };
        while (pq.Count > 0)
        {
            int cur = pq.Dequeue();
            if (cur == goal) break;
            int ci = cur % rn, cj = cur / rn;
            float hc = _rh[cur];
            for (int k = 0; k < 16; k++)
            {
                int ni = ci + di[k], nj = cj + dj[k];
                if (ni < 1 || nj < 1 || ni >= rn - 1 || nj >= rn - 1) continue;
                float cx = ni * RC + RC / 2, cz = nj * RC + RC / 2;
                float len = MathF.Sqrt(di[k] * di[k] + dj[k] * dj[k]) * RC;
                int nk0 = nj * rn + ni;
                float hn = _rh[nk0];
                float sl = MathF.Abs(hn - hc) / len;
                float cost = len * (1 + sl * 25 + sl * sl * 900);
                if (sl > (rail ? 0.06f : 0.2f)) cost *= 6;
                if (_rw[nk0] == 2) continue;
                if (_rw[nk0] == 1) cost += 600; // bridge
                // rim mountains: avoid
                float edge = MathF.Min(MathF.Min(cx, S - cx), MathF.Min(cz, S - cz));
                if (edge < 500 && !rail) cost *= 3;
                if (roadBonus != null && roadBonus[nj * rn + ni] > 0) cost *= 0.45f;
                float ng = g[cur] + cost;
                int nk = nj * rn + ni;
                if (ng < g[nk])
                {
                    g[nk] = ng; from[nk] = cur;
                    float hx = (ti - ni) * RC, hz = (tj - nj) * RC;
                    pq.Enqueue(nk, ng + MathF.Sqrt(hx * hx + hz * hz) * 0.9f);
                }
            }
        }
        var path = new List<(float x, float z)>();
        int c2 = goal;
        if (from[c2] < 0 && c2 != s0) return path;
        while (c2 >= 0) { path.Add((c2 % rn * RC + RC / 2, c2 / rn * RC + RC / 2)); c2 = from[c2]; }
        path.Reverse();
        path[0] = (ax, az); path[^1] = (bx, bz);
        return path;
    }

    static List<(float x, float z)> Smooth(List<(float x, float z)> p, int iters)
    {
        for (int it = 0; it < iters; it++)
        {
            if (p.Count < 3) return p;
            var q = new List<(float x, float z)> { p[0] };
            for (int i = 0; i + 1 < p.Count; i++)
            {
                var a = p[i]; var b = p[i + 1];
                q.Add((a.x * 0.75f + b.x * 0.25f, a.z * 0.75f + b.z * 0.25f));
                q.Add((a.x * 0.25f + b.x * 0.75f, a.z * 0.25f + b.z * 0.75f));
            }
            q.Add(p[^1]);
            p = q;
        }
        return p;
    }
    static List<(float x, float z)> Resample(List<(float x, float z)> p, float step)
    {
        var o = new List<(float x, float z)> { p[0] };
        float carry = 0;
        for (int i = 0; i + 1 < p.Count; i++)
        {
            var a = p[i]; var b = p[i + 1];
            float len = MathF.Sqrt((b.x - a.x) * (b.x - a.x) + (b.z - a.z) * (b.z - a.z));
            float t = step - carry;
            while (t <= len) { float u = t / len; o.Add((a.x + (b.x - a.x) * u, a.z + (b.z - a.z) * u)); t += step; }
            carry = len - (t - step);
        }
        if (o.Count == 0 || MathF.Abs(o[^1].x - p[^1].x) + MathF.Abs(o[^1].z - p[^1].z) > 1) o.Add(p[^1]);
        return o;
    }

    static Road BuildRoad(WorldMap w, List<(float x, float z)> path, RoadKind kind, float width, int smoothWin)
    {
        var pts = Resample(Smooth(path, kind == RoadKind.Rail ? 5 : 3), 8f);
        var r = new Road { Kind = kind, Width = width };
        var hs = pts.Select(p => w.MacroHeight(p.x, p.z)).ToArray();
        var wet = pts.Select(p => w.WaterLevel(p.x, p.z)).ToArray();
        // deck heights over water: at least 2.2 m above the water surface
        for (int i = 0; i < hs.Length; i++) if (wet[i] > WorldMap.NoWater + 1) hs[i] = MathF.Max(hs[i], wet[i] + 2.2f);
        for (int it = 0; it < 4; it++)
        {
            var c = (float[])hs.Clone();
            for (int i = 0; i < hs.Length; i++)
            {
                float s = 0; int n = 0;
                for (int k = -smoothWin; k <= smoothWin; k++) { int q = Math.Clamp(i + k, 0, hs.Length - 1); s += c[q]; n++; }
                hs[i] = s / n;
                if (wet[i] > WorldMap.NoWater + 1) hs[i] = MathF.Max(hs[i], wet[i] + 2.2f);
            }
        }
        for (int i = 0; i < pts.Count; i++) { r.Pts.Add((pts[i].x, hs[i], pts[i].z)); r.Bridge.Add(wet[i] > WorldMap.NoWater + 1); }
        // widen bridge flags by one sample on each side (abutments)
        var br = r.Bridge.ToArray();
        for (int i = 0; i < br.Length; i++) if (br[i]) { if (i > 0) r.Bridge[i - 1] = true; if (i + 1 < br.Length) r.Bridge[i + 1] = true; }
        return r;
    }

    static void ApplyRoad(WorldMap w, Road r, float falloff)
    {
        float half = r.Width * 0.5f;
        float R = half + falloff;
        var best = new Dictionary<int, (float d, float y)>();
        for (int a = 0; a + 1 < r.Pts.Count; a++)
        {
            if (r.Bridge[a] && r.Bridge[a + 1]) continue;
            var p = r.Pts[a]; var q = r.Pts[a + 1];
            int i0 = Math.Max(0, (int)((MathF.Min(p.x, q.x) - R) / C)), i1 = Math.Min(N - 1, (int)((MathF.Max(p.x, q.x) + R) / C) + 1);
            int j0 = Math.Max(0, (int)((MathF.Min(p.z, q.z) - R) / C)), j1 = Math.Min(N - 1, (int)((MathF.Max(p.z, q.z) + R) / C) + 1);
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    float d = M.SegDist(i * C, j * C, p.x, p.z, q.x, q.z, out float t);
                    if (d > R) continue;
                    int k = j * N + i;
                    if (!best.TryGetValue(k, out var b) || d < b.d) best[k] = (d, M.Lerp(p.y, q.y, t));
                }
        }
        foreach (var (k, b) in best)
        {
            if (w.Water[k] > WorldMap.NoWater + 1) continue;
            float t = M.SmoothStep(half + falloff, half + 1.5f, b.d);
            w.H[k] = M.Lerp(w.H[k], b.y - 0.12f, t);
            float core = M.SmoothStep(half + 5f, half, b.d);
            w.Detail[k] = (byte)Math.Min(w.Detail[k], (int)(255 * (1 - M.SmoothStep(half + 10f, half, b.d))));
            w.Clear[k] = (byte)Math.Max(w.Clear[k], (int)(255 * M.SmoothStep(half + 4f, half + 1f, b.d)));
            if (r.Kind != RoadKind.Rail) w.Dirt[k] = (byte)Math.Max(w.Dirt[k], (int)(core * (r.Kind == RoadKind.Road ? 220 : 150)));
            else w.Dirt[k] = (byte)Math.Max(w.Dirt[k], (int)(core * 90));
        }
    }

    static void RoadsBetweenSettlements(WorldMap w)
    {
        PreparePathGrid(w);
        var links = new (int a, int b)[] { (0, 1), (0, 6), (1, 2), (2, 6), (1, 3), (3, 2), (2, 7), (4, 7), (5, 7), (5, 2) };
        var bonus = new float[RN * RN];
        foreach (var (a, b) in links)
        {
            var A = w.Settlements[a]; var B = w.Settlements[b];
            var path = FindPath(w, A.X, A.Z, B.X, B.Z, bonus);
            if (path.Count < 2) { Godot.GD.PushWarning($"[WorldGen] no road {A.Name}–{B.Name}"); continue; }
            var r = BuildRoad(w, path, RoadKind.Road, 6.5f, 5);
            r.A = a; r.B = b;
            w.Roads.Add(r);
            foreach (var p in r.Pts) { int i = (int)(p.x / RC), j = (int)(p.z / RC); if (i >= 0 && j >= 0 && i < RN && j < RN) bonus[j * RN + i] = 1; }
        }
        foreach (var r in w.Roads) ApplyRoad(w, r, 16f);
    }

    static void Railway(WorldMap w)
    {
        var wp = new (float x, float z)[] { (-40, 7700), (1500, 7500), (3200, 7300), (4700, 7050), (6600, 6300), (8300, 5800), (10000, 5150), (11300, 4950), (12900, 5500), (14600, 5800), (16430, 6000) };
        var path = new List<(float x, float z)>(wp);
        var r = BuildRoad(w, path, RoadKind.Rail, 4.2f, 24);
        w.Roads.Add(r);
        ApplyRoad(w, r, 22f);
    }

    // ------------------------------------------------------------------ points of interest
    static readonly string[] Adj = { "Medvezhy", "Volchiy", "Lisiy", "Kedrovy", "Sosnovy", "Tikhy", "Glukhoy", "Kamenny", "Chorny", "Bely", "Krasny", "Stary", "Dalny", "Ozerny", "Kholodny", "Severny", "Zhelezny", "Yasny", "Gorely", "Berezovy", "Lesnoy", "Sukhoy", "Zabytyi", "Pustoy", "Vetreny", "Mshistyi", "Lunny", "Sinii", "Ryzhiy", "Sokoliy" };
    static readonly string[] Village = { "Zarya", "Pobeda", "Krasnoye", "Ivanovka", "Sosnovka", "Nikolskoye", "Gorki", "Lipovka", "Zabolotye", "Mokhovoye", "Ust-Kama", "Verkhniye Luki", "Pervomaysk", "Zarechensk" };
    static readonly string[] Person = { "Yegor", "Fedot", "Arkady", "Matvei", "Stepan", "Grigory", "Pavel", "Lev", "Nikita", "Oleg", "Timofei", "Vasily", "Boris", "Anfisa", "Darya", "Zoya", "Marfa", "Klavdia" };

    static string PoiName(PoiKind k, Rng r, int n)
    {
        string adj = r.Pick(Adj);
        return k switch
        {
            PoiKind.HuntingCabin => $"{adj} Cabin",
            PoiKind.AbandonedVillage => r.Pick(Village),
            PoiKind.LoggingCamp => $"Logging Camp {r.Range(3, 40)}",
            PoiKind.ObservationTower => $"{adj} Observation Tower",
            PoiKind.RailwayStation => $"{adj} Station",
            PoiKind.RailwayTunnel => "Kamenny Rail Tunnel",
            PoiKind.AbandonedTrain => $"Stranded Train {r.Range(100, 999)}",
            PoiKind.Mine => $"{adj} Mine No. {r.Range(1, 9)}",
            PoiKind.MilitaryBase => $"Military Base {r.Pick(new[] { "Kedr", "Polyus", "Sever", "Taiga" })}-{r.Range(2, 12)}",
            PoiKind.Bunker => $"Bunker {r.Range(10, 99)}",
            PoiKind.WeatherStation => $"Weather Station {r.Pick(new[] { "Vostok", "Zarya", "Meteor", "Buran" })}-{r.Range(1, 9)}",
            PoiKind.RadioTower => $"{adj} Radio Mast",
            PoiKind.FirewatchTower => $"Firewatch {adj}",
            PoiKind.Factory => $"{r.Pick(new[] { "Tractor Works", "Sawmill Combine", "Fish Cannery", "Brick Factory", "Plywood Plant" })} No. {r.Range(2, 9)}",
            PoiKind.FuelDepot => $"Fuel Depot {r.Range(1, 30)}",
            PoiKind.FishingHut => $"{r.Pick(Person)}'s Fishing Hut",
            PoiKind.TrapperCamp => $"{r.Pick(Person)}'s Trapline Camp",
            PoiKind.Cave => $"{adj} Cave",
            PoiKind.MountainShelter => $"{adj} Shelter",
            PoiKind.BanditHideout => $"{r.Pick(new[] { "Jackal", "Wolf's Den", "Black Flag", "Smugglers'", "Crow" })} Hideout",
            PoiKind.HuntingStand => $"Hunting Stand",
            PoiKind.SupplyCache => $"Hidden Cache",
            PoiKind.WreckedVehicle => r.Pick(new[] { "Overturned Truck", "Burned Car", "Stuck UAZ", "Wrecked Bus", "Abandoned Tractor" }),
            PoiKind.ResearchStation => $"Research Station {r.Pick(new[] { "Permafrost", "Aurora", "Biome" })}-{r.Range(1, 5)}",
            PoiKind.Cemetery => $"{r.Pick(Village)} Cemetery",
            PoiKind.Homestead => $"{r.Pick(Person)}'s Homestead",
            PoiKind.Ruin => r.Pick(new[] { "Ruined Chapel", "Collapsed Kolkhoz Barn", "Old Fire Lookout", "Burned Farm" }),
            _ => $"{adj} Rock",
        };
    }

    record PoiRule(PoiKind Kind, int Count, RegionId[] Regions, float MaxSlope, float Radius, string Where, float MinSpacing = 260);

    static void PlacePois(WorldMap w)
    {
        var R = (RegionId[] a) => a;
        var forest = new[] { RegionId.SouthernTaiga, RegionId.BlackPine, RegionId.WhitewaterValley, RegionId.LakeSeverny };
        var all = (RegionId[])Enum.GetValues(typeof(RegionId));
        var rules = new List<PoiRule>
        {
            new(PoiKind.AbandonedVillage, 2, new[] { RegionId.ForgottenDistrict }, 0.1f, 110, "flat", 900),
            new(PoiKind.AbandonedVillage, 3, new[] { RegionId.SouthernTaiga, RegionId.NorthernTundra, RegionId.WhitewaterValley }, 0.1f, 80, "flat", 900),
            new(PoiKind.Factory, 3, new[] { RegionId.ForgottenDistrict }, 0.1f, 70, "road"),
            new(PoiKind.MilitaryBase, 2, new[] { RegionId.NorthernTundra, RegionId.EasternHighlands }, 0.1f, 75, "flat", 1500),
            new(PoiKind.RailwayStation, 3, all, 0.15f, 35, "rail", 1500),
            new(PoiKind.AbandonedTrain, 3, all, 0.2f, 40, "rail", 900),
            new(PoiKind.RailwayTunnel, 1, all, 0.6f, 25, "railcut"),
            new(PoiKind.Mine, 4, new[] { RegionId.IronRidge }, 0.7f, 35, "hillside", 600),
            new(PoiKind.Mine, 1, new[] { RegionId.EasternHighlands }, 0.7f, 35, "hillside", 600),
            new(PoiKind.WeatherStation, 2, new[] { RegionId.EasternHighlands }, 0.15f, 30, "high", 1500),
            new(PoiKind.WeatherStation, 1, new[] { RegionId.NorthernTundra }, 0.12f, 30, "high"),
            new(PoiKind.ResearchStation, 2, new[] { RegionId.NorthernTundra, RegionId.EasternHighlands }, 0.12f, 45, "flat", 2500),
            new(PoiKind.Bunker, 6, new[] { RegionId.ForgottenDistrict, RegionId.NorthernTundra, RegionId.EasternHighlands, RegionId.IronRidge }, 0.35f, 20, "any", 700),
            new(PoiKind.RadioTower, 3, all, 0.2f, 22, "high", 2000),
            new(PoiKind.FirewatchTower, 4, new[] { RegionId.SouthernTaiga, RegionId.BlackPine }, 0.2f, 15, "high", 1200),
            new(PoiKind.ObservationTower, 5, forest, 0.25f, 10, "any", 700),
            new(PoiKind.FuelDepot, 2, new[] { RegionId.ForgottenDistrict, RegionId.LakeSeverny, RegionId.SouthernTaiga }, 0.12f, 45, "road", 1500),
            new(PoiKind.LoggingCamp, 4, new[] { RegionId.SouthernTaiga, RegionId.BlackPine }, 0.12f, 50, "any", 900),
            new(PoiKind.HuntingCabin, 14, new[] { RegionId.SouthernTaiga, RegionId.BlackPine, RegionId.WhitewaterValley, RegionId.LakeSeverny, RegionId.EasternHighlands, RegionId.IronRidge }, 0.2f, 18, "any", 500),
            new(PoiKind.FishingHut, 9, new[] { RegionId.LakeSeverny, RegionId.WhitewaterValley, RegionId.BlackPine, RegionId.SouthernTaiga, RegionId.NorthernTundra }, 0.3f, 10, "shore", 400),
            new(PoiKind.TrapperCamp, 6, new[] { RegionId.SouthernTaiga, RegionId.BlackPine, RegionId.NorthernTundra, RegionId.EasternHighlands, RegionId.IronRidge }, 0.25f, 15, "any", 600),
            new(PoiKind.Cave, 6, new[] { RegionId.IronRidge, RegionId.EasternHighlands, RegionId.BlackPine }, 0.9f, 15, "hillside", 500),
            new(PoiKind.MountainShelter, 4, new[] { RegionId.IronRidge, RegionId.EasternHighlands }, 0.3f, 12, "high", 900),
            new(PoiKind.BanditHideout, 3, new[] { RegionId.BlackPine }, 0.2f, 40, "any", 900),
            new(PoiKind.BanditHideout, 2, new[] { RegionId.ForgottenDistrict }, 0.15f, 40, "any", 900),
            new(PoiKind.BanditHideout, 2, new[] { RegionId.IronRidge, RegionId.EasternHighlands }, 0.25f, 40, "any", 900),
            new(PoiKind.HuntingStand, 12, all, 0.25f, 6, "edge", 350),
            new(PoiKind.SupplyCache, 8, all, 0.35f, 4, "any", 400),
            new(PoiKind.WreckedVehicle, 10, all, 0.2f, 8, "road", 350),
            new(PoiKind.Cemetery, 4, new[] { RegionId.SouthernTaiga, RegionId.ForgottenDistrict, RegionId.WhitewaterValley, RegionId.NorthernTundra }, 0.12f, 25, "any", 1200),
            new(PoiKind.Homestead, 6, new[] { RegionId.SouthernTaiga, RegionId.WhitewaterValley, RegionId.LakeSeverny, RegionId.BlackPine, RegionId.EasternHighlands }, 0.12f, 35, "any", 900),
            new(PoiKind.Ruin, 4, all, 0.15f, 20, "any", 900),
        };
        var rng = new Rng(w.Seed + 999);
        int id = 0;
        var used = new HashSet<string>();
        foreach (var rule in rules)
        {
            for (int c = 0; c < rule.Count; c++)
            {
                for (int attempt = 0; attempt < 600; attempt++)
                {
                    float x, z, rot = rng.Range(0, MathF.Tau);
                    if ((rule.Where == "road" || rule.Where == "rail" || rule.Where == "railcut"))
                    {
                        var roads = w.Roads.Where(r => (r.Kind == RoadKind.Rail) == (rule.Where != "road")).ToList();
                        if (roads.Count == 0) break;
                        var rd = rng.Pick(roads);
                        int pi = rng.Range(2, Math.Max(3, rd.Pts.Count - 2));
                        var p = rd.Pts[pi]; var q = rd.Pts[Math.Min(pi + 1, rd.Pts.Count - 1)];
                        float dx = q.x - p.x, dz = q.z - p.z, l = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dz * dz));
                        float side = rng.Chance(0.5f) ? 1 : -1;
                        float off = rule.Kind == PoiKind.AbandonedTrain ? 0 : rule.Kind == PoiKind.WreckedVehicle ? rng.Range(5f, 9f) : rule.Radius + 8;
                        x = p.x - dz / l * off * side; z = p.z + dx / l * off * side;
                        rot = MathF.Atan2(dx, dz);
                        if (rule.Where == "railcut")
                        {
                            float above = w.MacroHeight(p.x - dz / l * 30, p.z + dx / l * 30) - p.y;
                            if (above < 18 && attempt < 500) continue;
                        }
                        if (rd.Bridge[pi]) continue;
                    }
                    else { x = rng.Range(900, S - 900); z = rng.Range(900, S - 900); }
                    if (!w.InBounds(x, z, 700)) continue;
                    var reg = w.RegionAt(x, z);
                    if (rule.Where != "rail" && rule.Where != "road" && rule.Where != "railcut" && Array.IndexOf(rule.Regions, reg) < 0) continue;
                    if (Wet(w, x, z, rule.Radius * 0.8f + 4)) continue;
                    float sl = SlopeAt(w, x, z);
                    if (rule.Where == "hillside") { if (sl < 0.22f || sl > 1.2f) continue; }
                    else if (sl > rule.MaxSlope && rule.Where != "railcut") continue;
                    // spacing
                    bool bad = false;
                    foreach (var s in w.Settlements) if ((s.X - x) * (s.X - x) + (s.Z - z) * (s.Z - z) < (s.Radius + 300) * (s.Radius + 300)) { bad = true; break; }
                    if (bad) continue;
                    float sp = rule.MinSpacing;
                    foreach (var o in w.Pois)
                    {
                        float need = o.Kind == rule.Kind ? sp : MathF.Max(120, (o.Radius + rule.Radius) * 1.6f);
                        if ((o.X - x) * (o.X - x) + (o.Z - z) * (o.Z - z) < need * need) { bad = true; break; }
                    }
                    if (bad) continue;
                    if (rule.Where != "road" && rule.Where != "rail" && rule.Where != "railcut" && rule.Kind != PoiKind.WreckedVehicle)
                    {
                        float rd2 = 1e9f;
                        foreach (var r in w.Roads) for (int a = 0; a + 1 < r.Pts.Count; a += 2) { float d = M.SegDist(x, z, r.Pts[a].x, r.Pts[a].z, r.Pts[a + 1].x, r.Pts[a + 1].z, out _); if (d < rd2) rd2 = d; }
                        if (rd2 < rule.Radius + 25) continue;
                    }
                    if (rule.Where == "high")
                    {
                        float h = w.MacroHeight(x, z), avg = 0;
                        for (int a = 0; a < 8; a++) { float t = a / 8f * MathF.Tau; avg += w.MacroHeight(x + MathF.Cos(t) * 260, z + MathF.Sin(t) * 260); }
                        if (h < avg / 8f + 12 && attempt < 450) continue;
                    }
                    if (rule.Where == "shore")
                    {
                        bool near = false;
                        for (int a = 0; a < 12 && !near; a++) { float t = a / 12f * MathF.Tau; if (w.WaterLevel(x + MathF.Cos(t) * 26, z + MathF.Sin(t) * 26) > WorldMap.NoWater + 1) { near = true; rot = t + MathF.PI; } }
                        if (!near) continue;
                    }
                    if (rule.Where == "edge")
                    {
                        // forest edge / clearing: some trees around but low local density
                        float dens = Noise.Fbm(x / 300f, z / 300f, w.Seed + 300, 2);
                        if (dens > 0.15f && attempt < 400) continue;
                    }
                    if (rule.Where == "hillside")
                    {
                        // face downhill
                        float gx = w.MacroHeight(x + 8, z) - w.MacroHeight(x - 8, z), gz = w.MacroHeight(x, z + 8) - w.MacroHeight(x, z - 8);
                        rot = MathF.Atan2(-gx, -gz);
                    }
                    var poi = new Poi
                    {
                        Id = id++, Kind = rule.Kind, X = x, Z = z, Rot = rot, Seed = rng.Next(), Region = w.RegionAt(x, z), Radius = rule.Radius,
                        Bandits = rule.Kind == PoiKind.BanditHideout,
                        Hidden = rule.Kind == PoiKind.SupplyCache || rule.Kind == PoiKind.Cave && rng.Chance(0.4f),
                    };
                    var nr = new Rng(poi.Seed);
                    string nm = PoiName(rule.Kind, nr, id);
                    for (int t = 0; t < 5 && used.Contains(nm); t++) nm = PoiName(rule.Kind, nr, id);
                    if (used.Contains(nm) && rule.Kind != PoiKind.HuntingStand && rule.Kind != PoiKind.SupplyCache) nm += $" {id}";
                    used.Add(nm); poi.Name = nm;
                    poi.Landmark = rule.Kind is PoiKind.RadioTower or PoiKind.FirewatchTower or PoiKind.MilitaryBase or PoiKind.Factory or PoiKind.WeatherStation or PoiKind.RailwayTunnel or PoiKind.ObservationTower;
                    if (rule.Kind is PoiKind.Mine or PoiKind.Cave)
                        poi.Y = Flatten(w, x, z, rule.Radius * 0.5f, 10, true, 0.7f);
                    else if (rule.Kind is not PoiKind.AbandonedTrain and not PoiKind.RailwayTunnel and not PoiKind.HuntingStand and not PoiKind.SupplyCache)
                        poi.Y = Flatten(w, x, z, rule.Radius, rule.Radius * 0.9f + 10, rule.Kind != PoiKind.Cemetery);
                    else poi.Y = w.MacroHeight(x, z);
                    if (rule.Kind == PoiKind.AbandonedTrain)
                    {
                        // sits on the rails
                        float best = 1e9f; foreach (var r in w.Roads) if (r.Kind == RoadKind.Rail) foreach (var p in r.Pts) { float d = (p.x - x) * (p.x - x) + (p.z - z) * (p.z - z); if (d < best) { best = d; poi.Y = p.y; } }
                    }
                    w.Pois.Add(poi);
                    break;
                }
            }
        }
        // lore notes link places together (used by the exploration mysteries)
        foreach (var p in w.Pois) p.Note = "";
    }

    // Short tracks from the road network to remote places that would have needed one.
    static void Tracks(WorldMap w)
    {
        var want = w.Pois.Where(p => p.Kind is PoiKind.LoggingCamp or PoiKind.Mine or PoiKind.MilitaryBase or PoiKind.WeatherStation or PoiKind.Homestead or PoiKind.ResearchStation or PoiKind.AbandonedVillage or PoiKind.Factory or PoiKind.BanditHideout or PoiKind.HuntingCabin)
                     .OrderBy(p => p.Id).ToList();
        PreparePathGrid(w);
        var bonus = new float[RN * RN];
        foreach (var r in w.Roads) if (r.Kind != RoadKind.Rail) foreach (var p in r.Pts) { int i = (int)(p.x / RC), j = (int)(p.z / RC); if (i >= 0 && j >= 0 && i < RN && j < RN) bonus[j * RN + i] = 1; }
        int made = 0;
        foreach (var poi in want)
        {
            if (poi.Kind == PoiKind.HuntingCabin && poi.Id % 2 == 1) continue;
            // nearest road point
            float best = 1e9f; float tx = 0, tz = 0;
            foreach (var r in w.Roads) { if (r.Kind == RoadKind.Rail) continue; foreach (var p in r.Pts) { float d = (p.x - poi.X) * (p.x - poi.X) + (p.z - poi.Z) * (p.z - poi.Z); if (d < best) { best = d; tx = p.x; tz = p.z; } } }
            best = MathF.Sqrt(best);
            if (best > 3200 || best < poi.Radius + 40) continue;
            var path = FindPath(w, poi.X, poi.Z, tx, tz, bonus);
            if (path.Count < 3) continue;
            var road = BuildRoad(w, path, RoadKind.Track, 3.6f, 3);
            // stop the track at the edge of the place
            w.Roads.Add(road);
            ApplyRoad(w, road, 8f);
            foreach (var p in road.Pts) { int i = (int)(p.x / RC), j = (int)(p.z / RC); if (i >= 0 && j >= 0 && i < RN && j < RN) bonus[j * RN + i] = 1; }
            made++;
        }
    }

    static void FinalMasks(WorldMap w)
    {
        Parallel.For(0, N, j =>
        {
            for (int i = 0; i < N; i++)
            {
                int k = j * N + i;
                if (w.Water[k] > WorldMap.NoWater + 1) { w.Clear[k] = 255; if (w.H[k] > w.Water[k] + 0.3f) w.Water[k] = w.Water[k]; }
            }
        });
        // POI clearings
        foreach (var p in w.Pois)
        {
            if (p.Kind is PoiKind.HuntingStand or PoiKind.SupplyCache or PoiKind.Cave) continue;
            float r = p.Radius * 1.05f;
            int i0 = Math.Max(0, (int)((p.X - r) / C)), i1 = Math.Min(N - 1, (int)((p.X + r) / C) + 1);
            int j0 = Math.Max(0, (int)((p.Z - r) / C)), j1 = Math.Min(N - 1, (int)((p.Z + r) / C) + 1);
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
            {
                float d = MathF.Sqrt((i * C - p.X) * (i * C - p.X) + (j * C - p.Z) * (j * C - p.Z));
                if (d < r) w.Clear[j * N + i] = 255;
            }
        }
    }
}

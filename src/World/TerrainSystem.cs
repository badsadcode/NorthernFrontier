using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>
/// Streams the terrain around a focus point: a single low-res mesh of the whole territory for the horizon,
/// rings of 256 m chunks at four detail levels, physics near the focus, and instanced vegetation.
/// Mesh data is built on worker threads; the main thread only uploads a few chunks per frame.
/// </summary>
public partial class TerrainSystem : Node3D
{
    public const float ChunkSize = 256f;
    public const int ChunksPerSide = (int)(WorldMap.Size / ChunkSize);
    static readonly float[] LodStep = { 4f, 8f, 16f, 32f };
    public float[] LodRange = { 330f, 760f, 1500f, 2800f };
    public float TreeRange = 760f; // trees are drawn for chunks at LOD <= 1

    WorldMap W;
    ShaderMaterial _mat;
    public ShaderMaterial Material => _mat;
    readonly Dictionary<long, Chunk> _chunks = new();
    readonly ConcurrentQueue<ChunkData> _ready = new();
    readonly HashSet<long> _building = new();
    MeshInstance3D _far;
    public Vector3 Focus;
    Rid _space;
    public int Pending => _building.Count;

    class Chunk
    {
        public int Cx, Cz, Lod = -1, WantLod = -1;
        public MeshInstance3D Mesh;
        public List<PlantInst> Plants;
        public MultiMeshInstance3D[] Veg;
        public bool VegNear; public Vector3 VegFocus; public int VegLod = -9;
        public Rid Body; public bool HasBody;
        public Vector3[] Faces;
        public StaticBody3D Ground;
    }
    class ChunkData
    {
        public int Cx, Cz, Lod;
        public Vector3[] V, Nn; public Color[] Col; public Vector2[] Wa, Wb; public int[] Idx;
        public Vector3[] Faces;
        public List<PlantInst> Plants;
    }
    static long Key(int x, int z) => ((long)x << 32) | (uint)z;

    public void Init(WorldMap w)
    {
        W = w;
        _space = GetWorld3D().Space;
        _mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/terrain.gdshader") };
        var noise = new FastNoiseLite { Seed = 7, Frequency = 0.03f, FractalOctaves = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.Perlin };
        var tex = new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, Noise = noise, GenerateMipmaps = true };
        _mat.SetShaderParameter("detail_tex", tex);
        TerrainTextures.Bind(_mat);
        BuildFar();
    }

    // ------------------------------------------------------------ colours
    static readonly Color[] RegionGrass =
    {
        new("#3e5228"), new("#4a612c"), new("#465c2a"), new("#565a3c"), new("#77744c"), new("#525a32"), new("#364624"), new("#5c6244"),
    };
    static readonly Color Rock = new("#77736a"), Dirt = new("#7a6448"), Mud = new("#6c6450"), Needles = new("#544a30"), Canopy = new("#26392a"), CanopyLight = new("#34492c");

    public Color GroundColor(float x, float z, float y, float ny, bool canopy) => GroundColor(x, z, y, ny, canopy, out _);

    /// <summary>Ground colour (tint, used as-is far away) plus texture-layer weights for the hand-painted terrain
    /// shader: w = (rock, dirt, shore, forest floor); whatever is left over is meadow.</summary>
    public Color GroundColor(float x, float z, float y, float ny, bool canopy, out Vector4 w)
    {
        var reg = W.RegionAt(x + Noise.Perlin(x / 150f, z / 150f, W.Seed + 50) * 180f, z + Noise.Perlin(x / 150f + 4, z / 150f, W.Seed + 51) * 180f);
        Color g = RegionGrass[(int)reg];
        float n = Noise.Perlin(x / 37f, z / 37f, W.Seed + 52);
        g = g.Lerp(new Color("#7a7a46"), M.Clamp01(n * 0.6f + 0.1f) * 0.35f);
        float dens = Foliage.ForestDensity(W, x, z);
        g = g.Lerp(Needles, M.Clamp01(dens * 1.1f) * 0.7f);
        float grassy = 1;
        float rock = M.Clamp01(M.SmoothStep(0.82f, 0.62f, ny) + W.RockAt(x, z) * 0.35f * M.SmoothStep(0.95f, 0.75f, ny));
        float alt = M.SmoothStep(520f, 700f, y);
        rock = MathF.Max(rock, alt * 0.8f);
        g = g.Lerp(Rock.Lerp(new Color("#8a867c"), n * 0.5f + 0.5f), rock); grassy -= rock;
        float dirt = W.DirtAt(x, z);
        g = g.Lerp(Dirt, dirt); grassy -= dirt;
        // shores: mud/gravel just around water
        float wl = MathF.Max(MathF.Max(W.WaterLevel(x + 10, z), W.WaterLevel(x - 10, z)), MathF.Max(W.WaterLevel(x, z + 10), W.WaterLevel(x, z - 10)));
        if (wl > WorldMap.NoWater + 1 && y < wl + 1.6f) { float t = M.SmoothStep(wl + 1.6f, wl + 0.2f, y); g = g.Lerp(Mud, t); grassy -= t; }
        if (canopy)
        {
            float c = M.Clamp01(dens * 1.15f);
            g = g.Lerp(Canopy.Lerp(CanopyLight, n * 0.5f + 0.5f), c * 0.85f);
        }
        g.A = M.Clamp01(grassy);
        float shore = 0;
        if (wl > WorldMap.NoWater + 1 && y < wl + 1.6f) shore = M.SmoothStep(wl + 1.6f, wl + 0.2f, y);
        w = new Vector4(rock, dirt * (1 - rock), shore * (1 - rock), M.Clamp01(dens * 0.9f - 0.15f) * M.Clamp01(1 - rock - dirt - shore));
        return g;
    }

    // ------------------------------------------------------------ far mesh
    void BuildFar()
    {
        const float step = 64f; int n = (int)(WorldMap.Size / step) + 1;
        // extend past the edge so the horizon doesn't end in a cliff
        int pad = 24; int tn = n + pad * 2;
        var v = new Vector3[tn * tn]; var nn = new Vector3[tn * tn]; var col = new Color[tn * tn]; var wa = new Vector2[tn * tn]; var wb = new Vector2[tn * tn];
        Parallel.For(0, tn, j =>
        {
            for (int i = 0; i < tn; i++)
            {
                float x = (i - pad) * step, z = (j - pad) * step;
                float cx = Math.Clamp(x, 0, WorldMap.Size), cz = Math.Clamp(z, 0, WorldMap.Size);
                float out_ = MathF.Max(MathF.Abs(x - cx), MathF.Abs(z - cz));
                float y = W.MacroHeight(cx, cz) - 2.5f + out_ * 0.25f + Noise.Ridged(x / 1400f, z / 1400f, W.Seed + 77, 4) * MathF.Min(out_, 900f) * 0.6f;
                v[j * tn + i] = new Vector3(x, y, z);
            }
        });
        Parallel.For(0, tn, j =>
        {
            for (int i = 0; i < tn; i++)
            {
                var a = v[j * tn + Math.Max(i - 1, 0)]; var b = v[j * tn + Math.Min(i + 1, tn - 1)];
                var c = v[Math.Max(j - 1, 0) * tn + i]; var d = v[Math.Min(j + 1, tn - 1) * tn + i];
                var nr = (d - c).Cross(b - a).Normalized();
                nn[j * tn + i] = nr;
                var p = v[j * tn + i];
                col[j * tn + i] = GroundColor(Math.Clamp(p.X, 0, WorldMap.Size), Math.Clamp(p.Z, 0, WorldMap.Size), p.Y, nr.Y, true, out var gw);
                wa[j * tn + i] = new Vector2(gw.X, gw.Y); wb[j * tn + i] = new Vector2(gw.Z, gw.W);
            }
        });
        var idx = new int[(tn - 1) * (tn - 1) * 6]; int q = 0;
        for (int j = 0; j < tn - 1; j++) for (int i = 0; i < tn - 1; i++)
        {
            int a = j * tn + i, b = a + 1, c = a + tn, d = c + 1;
            idx[q++] = a; idx[q++] = b; idx[q++] = d; idx[q++] = a; idx[q++] = d; idx[q++] = c;
        }
        _far = new MeshInstance3D { Mesh = MakeMesh(v, nn, col, wa, wb, idx), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "FarTerrain" };
        _far.ExtraCullMargin = 100;
        AddChild(_far);
    }

    // UV = (rock, dirt) and UV2 = (shore, forest floor) texture-layer weights; see GroundColor
    ArrayMesh MakeMesh(Vector3[] v, Vector3[] n, Color[] c, Vector2[] wa, Vector2[] wb, int[] idx)
    {
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = v; arr[(int)Mesh.ArrayType.Normal] = n; arr[(int)Mesh.ArrayType.Color] = c; arr[(int)Mesh.ArrayType.Index] = idx;
        arr[(int)Mesh.ArrayType.TexUV] = wa; arr[(int)Mesh.ArrayType.TexUV2] = wb;
        var m = new ArrayMesh(); m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr); m.SurfaceSetMaterial(0, _mat);
        return m;
    }

    // ------------------------------------------------------------ chunk builds (worker thread)
    ChunkData BuildChunk(int cx, int cz, int lod, bool withPlants, bool withFaces)
    {
        float step = LodStep[lod]; int q = (int)(ChunkSize / step); int n = q + 1;
        float x0 = cx * ChunkSize, z0 = cz * ChunkSize;
        int skirt = 4 * q;
        var v = new Vector3[n * n + skirt * 2]; var nn = new Vector3[v.Length]; var col = new Color[v.Length]; var wa = new Vector2[v.Length]; var wb = new Vector2[v.Length];
        var hs = new float[(n + 2) * (n + 2)];
        for (int j = -1; j <= n; j++) for (int i = -1; i <= n; i++) hs[(j + 1) * (n + 2) + i + 1] = W.VertexHeight(x0 + i * step, z0 + j * step);
        bool canopy = lod >= 2;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float x = x0 + i * step, z = z0 + j * step, y = hs[(j + 1) * (n + 2) + i + 1];
                float hl = hs[(j + 1) * (n + 2) + i], hr = hs[(j + 1) * (n + 2) + i + 2], hd = hs[j * (n + 2) + i + 1], hu = hs[(j + 2) * (n + 2) + i + 1];
                var nr = new Vector3(hl - hr, 2 * step, hd - hu).Normalized();
                v[j * n + i] = new Vector3(x, y, z); nn[j * n + i] = nr;
                col[j * n + i] = GroundColor(x, z, y, nr.Y, canopy, out var gw);
                wa[j * n + i] = new Vector2(gw.X, gw.Y); wb[j * n + i] = new Vector2(gw.Z, gw.W);
            }
        var idx = new List<int>(q * q * 6 + skirt * 6);
        for (int j = 0; j < q; j++) for (int i = 0; i < q; i++)
        {
            int a = j * n + i, b = a + 1, c = a + n, d = c + 1;
            idx.Add(a); idx.Add(b); idx.Add(d); idx.Add(a); idx.Add(d); idx.Add(c);
        }
        // skirts hide cracks between detail levels
        int sv = n * n; float drop = step * 1.5f;
        void Edge(Func<int, int> at, bool flip)
        {
            for (int k = 0; k < q; k++)
            {
                int a = at(k), b = at(k + 1);
                int a2 = sv++, b2 = sv++;
                v[a2] = v[a] - new Vector3(0, drop, 0); v[b2] = v[b] - new Vector3(0, drop, 0);
                nn[a2] = nn[a]; nn[b2] = nn[b]; col[a2] = col[a]; col[b2] = col[b]; wa[a2] = wa[a]; wa[b2] = wa[b]; wb[a2] = wb[a]; wb[b2] = wb[b];
                if (flip) { idx.Add(a); idx.Add(a2); idx.Add(b); idx.Add(b); idx.Add(a2); idx.Add(b2); }
                else { idx.Add(a); idx.Add(b); idx.Add(a2); idx.Add(b); idx.Add(b2); idx.Add(a2); }
            }
        }
        Edge(k => k, true); Edge(k => (n - 1) * n + k, false); Edge(k => k * n, false); Edge(k => k * n + n - 1, true);
        var cd = new ChunkData { Cx = cx, Cz = cz, Lod = lod, V = v, Nn = nn, Col = col, Wa = wa, Wb = wb, Idx = idx.ToArray() };
        if (withFaces)
        {
            // full-detail collision triangles (4 m), same diagonal as the render mesh
            int fq = (int)(ChunkSize / LodStep[0]), fn = fq + 1;
            var fh = new float[fn * fn];
            for (int j = 0; j < fn; j++) for (int i = 0; i < fn; i++) fh[j * fn + i] = W.VertexHeight(x0 + i * LodStep[0], z0 + j * LodStep[0]);
            var faces = new Vector3[fq * fq * 6]; int f = 0;
            for (int j = 0; j < fq; j++) for (int i = 0; i < fq; i++)
            {
                Vector3 P(int ii, int jj) => new(x0 + ii * LodStep[0], fh[jj * fn + ii], z0 + jj * LodStep[0]);
                var a = P(i, j); var b = P(i + 1, j); var c = P(i, j + 1); var e = P(i + 1, j + 1);
                faces[f++] = a; faces[f++] = b; faces[f++] = e; faces[f++] = a; faces[f++] = e; faces[f++] = c;
            }
            cd.Faces = faces;
        }
        if (withPlants) cd.Plants = NfBadWorld.ApplyPlants(Foliage.Generate(W, x0, z0, ChunkSize));   // with Tom's BadWORLD changes
        return cd;
    }

    // ------------------------------------------------------------ streaming
    double _scanT;
    public override void _Process(double delta)
    {
        if (W == null) return;
        // uploads every frame, ring scan 5x per second
        int budget0 = 3;
        while (budget0-- > 0 && _ready.TryDequeue(out var d0)) Apply(d0);
        _scanT -= delta; if (_scanT > 0) return; _scanT = 0.2;
        int pcx = (int)MathF.Floor(Focus.X / ChunkSize), pcz = (int)MathF.Floor(Focus.Z / ChunkSize);
        int ring = (int)MathF.Ceiling(LodRange[3] / ChunkSize);
        var want = new HashSet<long>();
        for (int dz = -ring; dz <= ring; dz++)
            for (int dx = -ring; dx <= ring; dx++)
            {
                int cx = pcx + dx, cz = pcz + dz;
                if (cx < 0 || cz < 0 || cx >= ChunksPerSide || cz >= ChunksPerSide) continue;
                float ccx = (cx + 0.5f) * ChunkSize, ccz = (cz + 0.5f) * ChunkSize;
                float dist = MathF.Max(0, MathF.Sqrt((ccx - Focus.X) * (ccx - Focus.X) + (ccz - Focus.Z) * (ccz - Focus.Z)) - ChunkSize * 0.5f);
                if (dist > LodRange[3]) continue;
                int lod = 3; for (int l = 0; l < 4; l++) if (dist < LodRange[l]) { lod = l; break; }
                long k = Key(cx, cz);
                want.Add(k);
                if (!_chunks.TryGetValue(k, out var ch)) { ch = new Chunk { Cx = cx, Cz = cz }; _chunks[k] = ch; }
                // hysteresis: only go coarser when clearly beyond the range
                if (ch.Lod >= 0 && lod > ch.Lod && dist < LodRange[ch.Lod] + 40) lod = ch.Lod;
                ch.WantLod = lod;
                bool needCol = Math.Abs(dx) <= 1 && Math.Abs(dz) <= 1;
                if ((ch.Lod != lod || (needCol && !ch.HasBody && ch.Faces == null)) && !_building.Contains(k) && _building.Count < 6)
                {
                    _building.Add(k);
                    bool plants = lod <= 1 && ch.Plants == null;
                    int L = lod; int CX = cx, CZ = cz; bool faces = needCol && ch.Faces == null;
                    Task.Run(() => { try { _ready.Enqueue(BuildChunk(CX, CZ, L, plants, faces)); } catch (Exception e) { GD.PushError(e.ToString()); _ready.Enqueue(new ChunkData { Cx = CX, Cz = CZ, Lod = -1 }); } });
                }
                // physics ring
                if (needCol && !ch.HasBody && ch.Faces != null && ch.Plants != null) AddBody(ch);
                if (!needCol && ch.HasBody && (Math.Abs(dx) > 2 || Math.Abs(dz) > 2)) RemoveBody(ch);
            }
        // re-band vegetation near the focus as it moves (cheap: only chunks inside the middle band)
        int reb = 0;
        foreach (var ch in _chunks.Values) if (ch.Lod == 0 && ch.Plants != null && reb < 3)
        {
            float cx = (ch.Cx + 0.5f) * ChunkSize, cz = (ch.Cz + 0.5f) * ChunkSize;
            float nearest = MathF.Max(0, new Vector2(cx - Focus.X, cz - Focus.Z).Length() - ChunkSize * 0.71f);
            bool wantBand = nearest < Band1 + 25;
            if (wantBand != ch.VegNear || wantBand && ch.VegFocus.DistanceTo(Focus) >= 18f) { UpdateVeg(ch); reb++; }
        }
        // drop far chunks
        List<long> drop = null;
        foreach (var (k, ch) in _chunks) if (!want.Contains(k) && !_building.Contains(k)) (drop ??= new()).Add(k);
        if (drop != null) foreach (var k in drop) { Free(_chunks[k]); _chunks.Remove(k); }
    }

    void Apply(ChunkData d)
    {
        long k = Key(d.Cx, d.Cz);
        _building.Remove(k);
        if (d.Lod < 0 || !_chunks.TryGetValue(k, out var ch)) return;
        if (d.Faces != null) ch.Faces = d.Faces;
        if (d.Plants != null) ch.Plants = d.Plants;
        var mesh = MakeMesh(d.V, d.Nn, d.Col, d.Wa, d.Wb, d.Idx);
        if (ch.Mesh == null) { ch.Mesh = new MeshInstance3D { Name = $"T{d.Cx}_{d.Cz}" }; AddChild(ch.Mesh); }
        ch.Mesh.Mesh = mesh;
        ch.Mesh.CastShadow = d.Lod == 0 ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
        ch.Lod = d.Lod;
        UpdateVeg(ch);
    }

    // Distance bands for Noor trees: 0 = close (LOD1), 1 = middle (LOD2), 2 = far (textured billboard)
    public float Band0 = 38f, Band1 = 115f;

    void UpdateVeg(Chunk ch)
    {
        bool show = ch.Lod <= 1 && ch.Plants != null;
        if (!show) { ClearVeg(ch); return; }
        // banded chunks are those whose nearest point is within the middle band (+ margin)
        float cx = (ch.Cx + 0.5f) * ChunkSize, cz = (ch.Cz + 0.5f) * ChunkSize;
        float nearest = MathF.Max(0, new Vector2(cx - Focus.X, cz - Focus.Z).Length() - ChunkSize * 0.71f);
        bool banded = ch.Lod == 0 && nearest < Band1 + 25;
        if (ch.Veg != null && !banded && !ch.VegNear && ch.VegLod == ch.Lod) return; // unchanged far chunk
        if (ch.Veg != null && banded && ch.VegNear && ch.VegFocus.DistanceTo(Focus) < 18f) return;
        ClearVeg(ch);
        ch.VegNear = banded; ch.VegFocus = Focus; ch.VegLod = ch.Lod;
        var groups = new Dictionary<(int kind, int variant, int band), List<Transform3D>>();
        foreach (var p in ch.Plants)
        {
            int f = (int)p.Kind; int variant = 0, band;
            float d = banded ? new Vector2(p.Pos.X - Focus.X, p.Pos.Z - Focus.Z).Length() : 9999;
            bool noor = NoorFlora.Ready && NoorFlora.Sets.TryGetValue(p.Kind, out var vars);
            float scale = p.Scale;
            if (noor)
            {
                var vs = NoorFlora.Sets[p.Kind];
                variant = NoorFlora.VariantOf(p);
                band = d < Band0 ? 0 : d < Band1 ? 1 : 2;
                if (vs[variant].Lod[band] == null) { if (band == 2 && !Foliage.IsTree[f]) continue; band = vs[variant].Lod[1] != null ? 1 : 0; }
                scale *= NoorFlora.ScaleOf(p.Kind);
            }
            else
            {
                band = ch.Lod == 0 ? 0 : 2;
                bool small = !Foliage.IsTree[f] && p.Kind != Flora.Boulder;
                if (band == 2 && small) continue;
            }
            var key = (f, noor ? variant : -1, band);
            if (!groups.TryGetValue(key, out var l)) groups[key] = l = new();
            l.Add(new Transform3D(p.Basis.Scaled(Vector3.One * scale), p.Pos));
        }
        var list = new List<MultiMeshInstance3D>();
        foreach (var ((f, variant, band), xs) in groups)
        {
            Mesh mesh = variant >= 0 ? NoorFlora.Sets[(Flora)f][variant].Lod[band] : band == 0 ? Foliage.Near[f] : Foliage.Far[f];
            if (mesh == null) continue;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh, InstanceCount = xs.Count };
            var buf = new float[xs.Count * 12];
            for (int i = 0; i < xs.Count; i++)
            {
                var t = xs[i]; var b = t.Basis; int o = i * 12;
                buf[o] = b.X.X; buf[o + 1] = b.Y.X; buf[o + 2] = b.Z.X; buf[o + 3] = t.Origin.X;
                buf[o + 4] = b.X.Y; buf[o + 5] = b.Y.Y; buf[o + 6] = b.Z.Y; buf[o + 7] = t.Origin.Y;
                buf[o + 8] = b.X.Z; buf[o + 9] = b.Y.Z; buf[o + 10] = b.Z.Z; buf[o + 11] = t.Origin.Z;
            }
            mm.Buffer = buf;
            bool shadow = band < 2 && (Foliage.IsTree[f] || f == (int)Flora.Boulder) && (band == 0 || ShadowsMidTrees);
            var mi = new MultiMeshInstance3D { Multimesh = mm, CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(mi); list.Add(mi);
        }
        ch.Veg = list.ToArray();
    }
    public bool ShadowsMidTrees = true;
    void ClearVeg(Chunk ch) { if (ch.Veg != null) foreach (var m in ch.Veg) if (m != null && IsInstanceValid(m)) m.QueueFree(); ch.Veg = null; }

    static Shape3D[] _trunkShapes;
    void AddBody(Chunk ch)
    {
        _trunkShapes ??= BuildTrunkShapes();
        var body = new StaticBody3D { Name = $"Ground{ch.Cx}_{ch.Cz}", CollisionLayer = 1, CollisionMask = 0 };
        var shape = new ConcavePolygonShape3D { BackfaceCollision = false };
        shape.SetFaces(ch.Faces);
        body.AddChild(new CollisionShape3D { Shape = shape });
        foreach (var p in ch.Plants)
        {
            var s = _trunkShapes[(int)p.Kind];
            if (s == null) continue;
            var cs = new CollisionShape3D { Shape = s, Position = p.Pos + new Vector3(0, p.Kind == Flora.Boulder ? 0.6f * p.Scale : 2f, 0) };
            if (p.Kind == Flora.Log) cs.Rotation = new Vector3(0, p.Yaw, 0);
            if (p.Tilted) cs.Transform = new Transform3D(p.Basis, p.Pos + p.Basis * new Vector3(0, p.Kind == Flora.Boulder ? 0.6f * p.Scale : 2f, 0));   // leaning with the plant
            body.AddChild(cs);
        }
        AddChild(body);
        ch.Ground = body; ch.HasBody = true;
    }
    Shape3D[] BuildTrunkShapes()
    {
        var a = new Shape3D[(int)Flora.Count];
        for (int f = 0; f < (int)Flora.Count; f++)
        {
            if (Foliage.IsTree[f]) a[f] = new CylinderShape3D { Radius = Foliage.TrunkR[f] + 0.05f, Height = 4f };
        }
        a[(int)Flora.Boulder] = new SphereShape3D { Radius = 1.4f };
        a[(int)Flora.Stump] = new CylinderShape3D { Radius = 0.4f, Height = 1.2f };
        a[(int)Flora.Log] = new BoxShape3D { Size = new Vector3(6.5f, 0.7f, 0.6f) };
        return a;
    }
    void RemoveBody(Chunk ch) { ch.Ground?.QueueFree(); ch.Ground = null; ch.HasBody = false; }
    void Free(Chunk ch)
    {
        ch.Mesh?.QueueFree();
        ClearVeg(ch);
        RemoveBody(ch);
    }

    /// <summary>True once the chunks around the focus have collision (safe to drop the player in).</summary>
    public bool ReadyAt(Vector3 p)
    {
        int cx = (int)MathF.Floor(p.X / ChunkSize), cz = (int)MathF.Floor(p.Z / ChunkSize);
        return _chunks.TryGetValue(Key(cx, cz), out var ch) && ch.HasBody && ch.Lod == 0;
    }

    /// <summary>Plants near a point (for gathering, hiding, tracking). Only chunks that are loaded.</summary>
    public IEnumerable<PlantInst> PlantsNear(Vector3 p, float r)
    {
        int cx0 = (int)MathF.Floor((p.X - r) / ChunkSize), cx1 = (int)MathF.Floor((p.X + r) / ChunkSize);
        int cz0 = (int)MathF.Floor((p.Z - r) / ChunkSize), cz1 = (int)MathF.Floor((p.Z + r) / ChunkSize);
        for (int cz = cz0; cz <= cz1; cz++) for (int cx = cx0; cx <= cx1; cx++)
        {
            if (!_chunks.TryGetValue(Key(cx, cz), out var ch) || ch.Plants == null) continue;
            foreach (var pl in ch.Plants) if (pl.Pos.DistanceSquaredTo(p) < r * r) yield return pl;
        }
    }

    public void SetQuality(int q)
    {
        // 0 low, 1 medium, 2 high
        LodRange = q switch { 0 => new[] { 300f, 600f, 1200f, 2200f }, 2 => new[] { 360f, 950f, 1900f, 3400f }, _ => new[] { 330f, 760f, 1500f, 2800f } };
        foreach (var ch in _chunks.Values) ch.Lod = -2; // force rebuild at the new ranges
        if (_mat != null) TerrainTextures.SetQuality(_mat, q);
    }
}

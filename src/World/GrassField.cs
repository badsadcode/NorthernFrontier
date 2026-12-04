using System;
using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>
/// Grass tufts, ferns and flowers in 32 m cells around the player (radius ~70 m), instanced and swaying.
/// Uses the foliage shader with "deciduous" on, so grass yellows in autumn and disappears under winter snow.
/// </summary>
public partial class GrassField : Node3D
{
    const float Cell = 32f; const int Ring = 2;
    readonly Dictionary<long, MultiMeshInstance3D[]> _cells = new();
    Mesh[] _meshes; ShaderMaterial _mat; bool _tundra;
    double _t;
    public float Density = 1f;

    public override void _Ready()
    {
        _mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/foliage.gdshader") };
        _mat.SetShaderParameter("deciduous", 1f); _mat.SetShaderParameter("sway_scale", 6f);
        _mat.SetShaderParameter("ground_normals", 0.65f); _mat.SetShaderParameter("root_dark", 1f); _mat.SetShaderParameter("blade_height", 0.6f);
        _meshes = new Mesh[] { Tuft(new Color("#4a662c"), 0.7f, 16), Tuft(new Color("#647436"), 0.45f, 12), Fern(), Flowers() };
        foreach (var m in _meshes) ((ArrayMesh)m).SurfaceSetMaterial(0, _mat);
        // tundra ground cover from Tom's taiga/tundra pack (kinds 4..9): cloudberry, cottongrass tussocks, mountain avens
        var tundra = new List<Mesh>();
        foreach (var (f, dec) in new[] { ("cloudberry_A_LOD1", true), ("cloudberry_B_LOD1", true), ("tussock_cottongrass_A_LOD1", false), ("tussock_cottongrass_B_LOD1", false), ("mountain_avens_A_LOD1", true), ("mountain_avens_B_LOD1", true) })
            tundra.Add(NoorFlora.PackPlant(f, dec));
        if (tundra.TrueForAll(m => m != null)) { var all = new List<Mesh>(_meshes); all.AddRange(tundra); _meshes = all.ToArray(); _tundra = true; }
    }

    static ArrayMesh Tuft(Color c, float h, int blades)
    {
        var k = new MeshKit();
        for (int i = 0; i < blades; i++)
        {
            float a = i * 2.4f, r = 0.05f + 0.22f * Hash.F(i, 3, 1);
            var b = new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r);
            var lean = new Vector3(MathF.Cos(a) * 0.12f, 0, MathF.Sin(a) * 0.12f);
            var side = new Vector3(-MathF.Sin(a), 0, MathF.Cos(a)) * 0.035f;
            float hh = h * (0.7f + 0.6f * Hash.F(i, 5, 2));
            var col = c.Lightened(Hash.F(i, 7, 3) * 0.15f); col.A = 1;
            k.Tri(b - side, b + side, b + lean + Vector3.Up * hh, col);
        }
        return k.ToMesh();
    }
    static ArrayMesh Fern()
    {
        var k = new MeshKit(); var c = new Color("#3e5e2a"); c.A = 1;
        for (int i = 0; i < 6; i++)
        {
            float a = i * MathF.Tau / 6 + 0.3f; var d = new Vector3(MathF.Cos(a), 0, MathF.Sin(a));
            var side = new Vector3(-d.Z, 0, d.X) * 0.12f;
            var tip = d * 0.7f + Vector3.Up * 0.35f; var mid = d * 0.35f + Vector3.Up * 0.38f;
            k.Tri(Vector3.Zero, mid + side, tip, c); k.Tri(Vector3.Zero, tip, mid - side, c.Darkened(0.1f));
        }
        return k.ToMesh();
    }
    static ArrayMesh Flowers()
    {
        var k = new MeshKit();
        var t = Tuft(new Color("#557030"), 0.3f, 5); 
        var cols = new[] { new Color("#d8c840"), new Color("#c0c8f0"), new Color("#e8e8e0") };
        for (int i = 0; i < 4; i++)
        {
            float a = i * 1.7f; var p = new Vector3(MathF.Cos(a) * 0.12f, 0.32f + 0.05f * i, MathF.Sin(a) * 0.12f);
            var c = cols[i % 3]; c.A = 1;
            k.Blob(p, new Vector3(0.035f, 0.02f, 0.035f), c, (uint)(60 + i), 0.05f, 0);
            k.Tri(p - new Vector3(0, 0.3f, 0) + new Vector3(0.01f, 0, 0), p - new Vector3(0, 0.3f, 0) - new Vector3(0.01f, 0, 0), p, new Color(0.3f, 0.45f, 0.2f, 1));
        }
        var m = k.ToMesh();
        return m;
    }

    static long Key(int i, int j) => ((long)i << 32) | (uint)j;

    public override void _Process(double delta)
    {
        if (Player.I == null || G.World == null) return;
        _t -= delta; if (_t > 0) return; _t = 0.3;
        var p = Player.I.GlobalPosition;
        int ci = (int)MathF.Floor(p.X / Cell), cj = (int)MathF.Floor(p.Z / Cell);
        var want = new HashSet<long>();
        int built = 0;
        for (int dj = -Ring; dj <= Ring; dj++) for (int di = -Ring; di <= Ring; di++)
        {
            long k = Key(ci + di, cj + dj); want.Add(k);
            if (!_cells.ContainsKey(k) && built++ < 3) _cells[k] = Build(ci + di, cj + dj);
        }
        foreach (var k in new List<long>(_cells.Keys)) if (!want.Contains(k)) { foreach (var m in _cells[k]) m?.QueueFree(); _cells.Remove(k); }
    }

    MultiMeshInstance3D[] Build(int ci, int cj)
    {
        var W = G.World;
        var lists = new List<float>[_meshes.Length];
        for (int i = 0; i < lists.Length; i++) lists[i] = new List<float>();
        float x0 = ci * Cell, z0 = cj * Cell;
        float step = 1.15f / MathF.Sqrt(MathF.Max(0.2f, Density));
        int n = (int)(Cell / step);
        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
        {
            uint h = Hash.U(ci * 1000 + i, cj * 1000 + j, W.Seed + 919);
            float x = x0 + (i + (h & 255) / 255f) * step, z = z0 + (j + ((h >> 8) & 255) / 255f) * step;
            float roll = ((h >> 16) & 1023) / 1023f;
            if (W.ClearAt(x, z) > 0.35f || W.DirtAt(x, z) > 0.35f || W.WaterLevel(x, z) > WorldMap.NoWater + 1) continue;
            var reg = RegionInfo.Get(W.RegionAt(x, z));
            float forest = Foliage.ForestDensity(W, x, z);
            float dens = reg.GrassDensity * (1f - forest * 0.6f) * (1f - W.RockAt(x, z) * 0.7f);
            if (roll > dens) continue;
            float ny = W.GroundNormalY(x, z); if (ny < 0.75f) continue;
            int kind = forest > 0.55f && (h & 0x30000000) == 0x30000000 ? 2 : (h & 0x60000000) == 0x60000000 && reg.Id != RegionId.NorthernTundra ? 3 : (h & 0x80000000) != 0 ? 1 : 0;
            // open tundra and highland heath: clumps of low northern plants among the grass
            if (_tundra && (reg.Id == RegionId.NorthernTundra || reg.Id == RegionId.EasternHighlands) && forest < 0.35f)
            {
                float patch = Noise.Perlin(x / 9f, z / 9f, W.Seed + 931);
                if (patch > 0.05f && (h & 7) < 5)
                {
                    float wl = W.WaterLevel(x + 15, z); bool wet = wl > WorldMap.NoWater + 1 && W.GroundHeight(x, z) < wl + 3f;
                    int species = wet || patch > 0.42f ? 1 : W.RockAt(x, z) > 0.3f || W.MacroHeight(x, z) > 420f ? 2 : 0;   // cottongrass, avens, cloudberry
                    kind = 4 + species * 2 + (int)((h >> 9) & 1);
                }
            }
            float y = W.GroundHeight(x, z) - 0.02f;
            float s = kind == 2 ? 0.55f + roll * 0.4f : kind >= 4 ? 1.15f + roll * 0.6f : 0.8f + roll * 0.7f; float yaw = (h >> 4) % 628 / 100f;
            var b = new Basis(Vector3.Up, yaw).Scaled(Vector3.One * s);
            var l = lists[kind];
            l.Add(b.X.X); l.Add(b.Y.X); l.Add(b.Z.X); l.Add(x);
            l.Add(b.X.Y); l.Add(b.Y.Y); l.Add(b.Z.Y); l.Add(y);
            l.Add(b.X.Z); l.Add(b.Y.Z); l.Add(b.Z.Z); l.Add(z);
        }
        var res = new MultiMeshInstance3D[_meshes.Length];
        for (int k = 0; k < _meshes.Length; k++)
        {
            if (lists[k].Count == 0) continue;
            var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = _meshes[k], InstanceCount = lists[k].Count / 12 };
            mm.Buffer = lists[k].ToArray();
            var mi = new MultiMeshInstance3D { Multimesh = mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 85, VisibilityRangeEndMargin = 10 };
            AddChild(mi); res[k] = mi;
        }
        return res;
    }

    public void SetMood(Color grade, float wet) { if (_mat == null) return; _mat.SetShaderParameter("foliage_grade", grade); _mat.SetShaderParameter("wetness", wet); }

    public void SetSeason(float snow, Color tint, float leafCut, float wind)
    {
        if (_mat == null) return;
        _mat.SetShaderParameter("snow_amount", snow); _mat.SetShaderParameter("leaf_tint", tint);
        _mat.SetShaderParameter("leaf_cut", snow > 0.55f ? 1f : 0f); _mat.SetShaderParameter("wind", wind);
    }
}

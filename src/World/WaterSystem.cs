using System;
using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>Lake surfaces (grids clipped to the shoreline) and river ribbons, drawn by shaders/water.gdshader (the
/// river repo's water via DeadRecon: refraction, absorption, screen-space reflections, flow-mapped ripples, foam).
/// Per vertex: COLOR = (depth / 8 m, current x / 6 + 0.5, current z / 6 + 0.5, foam), UV.x = distance to the bank
/// (m, negative in the water). In winter the same meshes turn to ice and gain collision.</summary>
public partial class WaterSystem : Node3D
{
    WorldMap W;
    ShaderMaterial _lakeMat, _riverMat;
    readonly List<StaticBody3D> _ice = new();
    public float Ice { get; private set; }
    public bool Frozen => Ice > 0.75f;

    public void Init(WorldMap w)
    {
        W = w;
        var shader = GD.Load<Shader>("res://shaders/water.gdshader");
        var rippleL = ProceduralTextures.WaterNormals(512, 11, 4, 7f); var rippleS = ProceduralTextures.WaterNormals(512, 23, 8, 10f); var foam = ProceduralTextures.Foam(512, 37);
        ShaderMaterial Mat()
        {
            var m = new ShaderMaterial { Shader = shader };
            m.SetShaderParameter("ripple_large", rippleL); m.SetShaderParameter("ripple_small", rippleS); m.SetShaderParameter("foam_tex", foam);
            return m;
        }
        // cold clear lakes: red goes first, deep water turns blue-green to black
        _lakeMat = Mat();
        _lakeMat.SetShaderParameter("absorption", new Vector3(0.42f, 0.13f, 0.10f));
        _lakeMat.SetShaderParameter("scatter_color", new Color(0.035f, 0.10f, 0.10f));
        _lakeMat.SetShaderParameter("scatter_density", 0.55f);
        // taiga rivers run tea-brown from the peat (the river repo's "temperate tannic")
        _riverMat = Mat();
        _riverMat.SetShaderParameter("absorption", new Vector3(0.40f, 0.31f, 0.66f));
        _riverMat.SetShaderParameter("scatter_color", new Color(0.10f, 0.10f, 0.055f));
        _riverMat.SetShaderParameter("turbidity", 1.3f);
        foreach (var l in w.Lakes) AddChild(LakeMesh(l));
        foreach (var r in w.Rivers) foreach (var m in RiverMeshes(r)) AddChild(m);
    }

    MeshInstance3D LakeMesh(Lake l)
    {
        float step = l.Main ? 24f : 10f;
        float R = MathF.Max(l.Rx, l.Rz) * 1.35f;
        int n = (int)(R * 2 / step) + 1;
        var v = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var idx = new List<int>();
        var map = new int[n * n];
        for (int j = 0; j < n; j++) for (int i = 0; i < n; i++)
        {
            float x = l.X - R + i * step, z = l.Z - R + j * step;
            map[j * n + i] = -1;
            if (WorldGen.LakeR(l, x, z) > 1.1f) continue;
            float depth = l.Level - W.MacroHeight(x, z);
            map[j * n + i] = v.Count;
            v.Add(new Vector3(x - l.X, 0, z - l.Z));
            c.Add(new Color(M.Clamp01(depth / 8f), 0.5f, 0.5f, 0));
            uv.Add(new Vector2(-MathF.Max(0, depth) * 3f, 0));   // still water: the bank is roughly where it gets shallow
        }
        for (int j = 0; j < n - 1; j++) for (int i = 0; i < n - 1; i++)
        {
            int a = map[j * n + i], b = map[j * n + i + 1], cc = map[(j + 1) * n + i], d = map[(j + 1) * n + i + 1];
            if (a < 0 || b < 0 || cc < 0 || d < 0) continue;
            idx.Add(a); idx.Add(b); idx.Add(d); idx.Add(a); idx.Add(d); idx.Add(cc);
        }
        var mi = new MeshInstance3D { Mesh = Build(v, c, uv, idx, _lakeMat), Position = new Vector3(l.X, l.Level, l.Z), Name = "Lake_" + l.Name, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        return mi;
    }

    IEnumerable<MeshInstance3D> RiverMeshes(River r)
    {
        // split into pieces of ~48 points so frustum culling works
        const int piece = 48;
        for (int s = 0; s + 1 < r.Pts.Count; s += piece)
        {
            int e = Math.Min(r.Pts.Count - 1, s + piece);
            var v = new List<Vector3>(); var c = new List<Color>(); var uv = new List<Vector2>(); var idx = new List<int>();
            float along = s * 16f;
            for (int k = s; k <= e; k++)
            {
                var p = r.Pts[k]; var q = r.Pts[Math.Min(k + 1, r.Pts.Count - 1)]; var o = r.Pts[Math.Max(k - 1, 0)];
                float dx = q.x - o.x, dz = q.z - o.z, l = MathF.Max(0.01f, MathF.Sqrt(dx * dx + dz * dz));
                float nx = -dz / l, nz = dx / l;
                float half = p.width * 0.5f + 3.5f;
                // the current runs downstream, fastest mid-stream and slow by the banks
                float fx = dx / l, fz = dz / l, speed = 0.7f + MathF.Min(p.width, 30f) * 0.015f;
                for (int sIdx = 0; sIdx < 5; sIdx++)
                {
                    float t = sIdx / 4f * 2 - 1;
                    float x = p.x + nx * half * t, z = p.z + nz * half * t;
                    float depth = p.level - W.MacroHeight(x, z);
                    float sp = speed * (1f - t * t * 0.8f);
                    v.Add(new Vector3(x, p.level, z));
                    c.Add(new Color(M.Clamp01(depth / 8f), M.Clamp01(fx * sp / 6f + 0.5f), M.Clamp01(fz * sp / 6f + 0.5f), 0));
                    uv.Add(new Vector2(MathF.Abs(t) * half - p.width * 0.5f, along));
                }
                if (k < e) along += MathF.Sqrt((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z));
            }
            int rows = e - s + 1;
            for (int k = 0; k < rows - 1; k++) for (int sIdx = 0; sIdx < 4; sIdx++)
            {
                int a = k * 5 + sIdx, b = a + 1, cc = a + 5, d = cc + 1;
                idx.Add(a); idx.Add(cc); idx.Add(d); idx.Add(a); idx.Add(d); idx.Add(b);
            }
            yield return new MeshInstance3D { Mesh = Build(v, c, uv, idx, _riverMat), Name = $"River_{r.Name}_{s}", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        }
    }

    static ArrayMesh Build(List<Vector3> v, List<Color> c, List<Vector2> uv, List<int> idx, Material mat)
    {
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        var n = new Vector3[v.Count]; Array.Fill(n, Vector3.Up);
        arr[(int)Mesh.ArrayType.Vertex] = v.ToArray(); arr[(int)Mesh.ArrayType.Normal] = n; arr[(int)Mesh.ArrayType.Color] = c.ToArray();
        if (uv != null) arr[(int)Mesh.ArrayType.TexUV] = uv.ToArray();
        arr[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var m = new ArrayMesh(); if (v.Count > 0 && idx.Count > 0) { m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr); m.SurfaceSetMaterial(0, mat); }
        return m;
    }

    public void SetSky(Color sky) { }   // the water reflects the real sky now (engine reflections + SSR)

    /// <summary>Screen-space reflection steps by preset: the reflections are most of the water's cost.</summary>
    public void SetQuality(int q)
    {
        int steps = q >= 2 ? 40 : q == 1 ? 16 : 0;
        _lakeMat.SetShaderParameter("ssr_steps", steps); _riverMat.SetShaderParameter("ssr_steps", steps);
    }

    /// <summary>Rain pricks the surface, wind ruffles it, snow settles on the ice.</summary>
    public void SetWeather(float rain, Vector2 wind, float snow)
    {
        foreach (var m in new[] { _lakeMat, _riverMat })
        {
            m.SetShaderParameter("rain", rain); m.SetShaderParameter("wind", wind); m.SetShaderParameter("snow_amount", snow);
        }
    }

    /// <summary>0 = open water, 1 = solid ice. Rivers freeze a little later than lakes.</summary>
    public void SetIce(float ice)
    {
        if (MathF.Abs(ice - Ice) < 0.01f) return;
        bool was = Frozen;
        Ice = ice;
        _lakeMat.SetShaderParameter("ice", ice);
        _riverMat.SetShaderParameter("ice", M.Clamp01(ice * 1.2f - 0.2f));
        if (Frozen != was) RebuildIce();
    }

    void RebuildIce()
    {
        foreach (var b in _ice) b.QueueFree();
        _ice.Clear();
        if (!Frozen) return;
        foreach (var l in W.Lakes)
        {
            var b = new StaticBody3D { Position = new Vector3(l.X, l.Level - 0.5f, l.Z), Rotation = new Vector3(0, -l.Ang, 0) };
            b.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(l.Rx * 2.3f, 1f, l.Rz * 2.3f) } });
            AddChild(b); _ice.Add(b);
        }
        foreach (var r in W.Rivers)
        {
            var b = new StaticBody3D(); AddChild(b); _ice.Add(b);
            for (int k = 0; k + 4 < r.Pts.Count; k += 4)
            {
                var p = r.Pts[k]; var q = r.Pts[k + 4];
                var mid = new Vector3((p.x + q.x) / 2, (p.level + q.level) / 2 - 0.4f, (p.z + q.z) / 2);
                float len = MathF.Sqrt((q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z)) + 2;
                b.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(p.width + 6, 0.8f, len) }, Position = mid, Rotation = new Vector3(0, MathF.Atan2(q.x - p.x, q.z - p.z), 0) });
            }
        }
    }
}

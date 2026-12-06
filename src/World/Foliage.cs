using System;
using System.Collections.Generic;
using Godot;

namespace NF;

public enum Flora { Spruce, Pine, Birch, Larch, DeadTree, Bush, Willow, Rock, Boulder, Log, Stump, Reeds, BerryBush, Count }

public struct PlantInst
{
    public Flora Kind; public Vector3 Pos; public float Yaw, Scale;
    /// <summary>Placement cell (6.2 m grid): the plant's stable id for BadWORLD.</summary>
    public int Gi, Gj;
    /// <summary>Where it was generated (whole metres): picks the model variant, so a moved plant keeps its look.</summary>
    public int VarX, VarZ;
    /// <summary>A full rotation from BadWORLD (Tom leaned it or laid it down); otherwise it stands upright at Yaw.</summary>
    public bool Tilted; public Basis Rot;
    public Basis Basis => Tilted ? Rot : new Basis(Vector3.Up, Yaw);
}

/// <summary>Procedural low-poly plants and rocks, and where they grow. Placement is a pure function of
/// position + world seed, so a chunk always regrows the same forest.</summary>
public static class Foliage
{
    public static ArrayMesh[] Near = new ArrayMesh[(int)Flora.Count];
    public static ArrayMesh[] Far = new ArrayMesh[(int)Flora.Count];
    public static ShaderMaterial[] Mats = new ShaderMaterial[(int)Flora.Count];
    public static readonly bool[] IsTree = { true, true, true, true, true, false, false, false, false, false, false, false, false };
    public static readonly float[] TrunkR = { 0.32f, 0.3f, 0.2f, 0.26f, 0.25f, 0, 0, 0, 1.6f, 0, 0.35f, 0, 0 };

    static Color C(string h, float a = 0) { var c = new Color(h); c.A = a; return c; }

    public static void Build()
    {
        NoorFlora.Load();
        var shader = GD.Load<Shader>("res://shaders/foliage.gdshader");
        for (int i = 0; i < (int)Flora.Count; i++)
        {
            var m = new ShaderMaterial { Shader = shader };
            var f = (Flora)i;
            m.SetShaderParameter("deciduous", f is Flora.Birch or Flora.Larch or Flora.Willow or Flora.BerryBush ? 1f : 0f);
            m.SetShaderParameter("sway_scale", f is Flora.Rock or Flora.Boulder or Flora.Log or Flora.Stump ? 0f : f is Flora.Reeds ? 4f : f is Flora.Bush or Flora.Willow or Flora.BerryBush ? 2f : 1f);
            Mats[i] = m;
        }
        Near[(int)Flora.Spruce] = Spruce(false).ToMesh(null, Mats[0]); Far[(int)Flora.Spruce] = Spruce(true).ToMesh(null, Mats[0]);
        Near[(int)Flora.Pine] = Pine(false).ToMesh(null, Mats[1]); Far[(int)Flora.Pine] = Pine(true).ToMesh(null, Mats[1]);
        Near[(int)Flora.Birch] = Birch(false).ToMesh(null, Mats[2]); Far[(int)Flora.Birch] = Birch(true).ToMesh(null, Mats[2]);
        Near[(int)Flora.Larch] = Larch(false).ToMesh(null, Mats[3]); Far[(int)Flora.Larch] = Larch(true).ToMesh(null, Mats[3]);
        Near[(int)Flora.DeadTree] = Dead(false).ToMesh(null, Mats[4]); Far[(int)Flora.DeadTree] = Dead(true).ToMesh(null, Mats[4]);
        Near[(int)Flora.Bush] = Bush(C("#3f5a2a", 1), 0).ToMesh(null, Mats[5]); Far[(int)Flora.Bush] = Near[(int)Flora.Bush];
        Near[(int)Flora.Willow] = Bush(C("#6a7a3a", 1), 1).ToMesh(null, Mats[6]); Far[(int)Flora.Willow] = Near[(int)Flora.Willow];
        Near[(int)Flora.Rock] = Rock(1, 0.7f).ToMesh(null, Mats[7]); Far[(int)Flora.Rock] = Near[(int)Flora.Rock];
        Near[(int)Flora.Boulder] = Rock(2, 1.8f).ToMesh(null, Mats[8]); Far[(int)Flora.Boulder] = Near[(int)Flora.Boulder];
        Near[(int)Flora.Log] = Log().ToMesh(null, Mats[9]); Far[(int)Flora.Log] = Near[(int)Flora.Log];
        Near[(int)Flora.Stump] = Stump().ToMesh(null, Mats[10]); Far[(int)Flora.Stump] = Near[(int)Flora.Stump];
        Near[(int)Flora.Reeds] = Reeds().ToMesh(null, Mats[11]); Far[(int)Flora.Reeds] = Near[(int)Flora.Reeds];
        Near[(int)Flora.BerryBush] = Berry().ToMesh(null, Mats[12]); Far[(int)Flora.BerryBush] = Near[(int)Flora.BerryBush];
        foreach (var m in Near) m.CustomAabb = m.GetAabb().Grow(1f);
    }

    public static void SetSeason(float snow, Color leafTint, float leafCut, float wind)
    {
        NoorFlora.SetSeason(snow, leafTint, leafCut, wind, GameWorld.I?.Sky?.WindDir ?? new Vector2(1, 0.3f));
        foreach (var m in Mats)
        {
            m.SetShaderParameter("snow_amount", snow);
            m.SetShaderParameter("leaf_tint", leafTint);
            m.SetShaderParameter("leaf_cut", leafCut);
            m.SetShaderParameter("wind", wind);
        }
    }

    static MeshKit Spruce(bool far)
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 3f, 0.32f, 0.22f, far ? 4 : 6, C("#4a3426"));
        int layers = far ? 2 : 6;
        for (int i = 0; i < layers; i++)
        {
            float t = i / (float)layers;
            float y = 1.6f + t * 11f;
            float r = M.Lerp(3.0f, 0.9f, t);
            float h = far ? 9f : 4.2f - t * 1.2f;
            var col = C(i % 2 == 0 ? "#22402a" : "#2a4a30", 1);
            k.Cylinder(new Vector3(0, y, 0), h, r, 0, far ? 5 : 7, col, true, i * 0.7f);
        }
        if (!far) k.Cylinder(new Vector3(0, 13.2f, 0), 2.6f, 0.6f, 0, 5, C("#2a4a30", 1));
        return k;
    }
    static MeshKit Pine(bool far)
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 12.5f, 0.32f, 0.16f, far ? 4 : 6, C("#74492e"));
        var g = C("#365a30", 1);
        if (far) { k.Blob(new Vector3(0, 13f, 0), new Vector3(2.6f, 1.8f, 2.6f), g, 5, 0.2f, 0); return k; }
        k.Blob(new Vector3(0, 13.6f, 0), new Vector3(2.4f, 1.5f, 2.4f), g, 1);
        k.Blob(new Vector3(1.6f, 12.2f, 0.4f), new Vector3(1.7f, 1.1f, 1.6f), g.Darkened(0.05f), 2);
        k.Blob(new Vector3(-1.4f, 11.6f, -0.8f), new Vector3(1.6f, 1.1f, 1.6f), g.Darkened(0.1f), 3);
        k.Blob(new Vector3(0.2f, 10.6f, 1.5f), new Vector3(1.4f, 0.9f, 1.3f), g, 4);
        k.Pipe(new Vector3(0, 10.5f, 0), new Vector3(1.4f, 12, 0.4f), 0.1f, 0.06f, 4, C("#6a4a30"));
        k.Pipe(new Vector3(0, 10f, 0), new Vector3(-1.2f, 11.5f, -0.7f), 0.1f, 0.06f, 4, C("#6a4a30"));
        return k;
    }
    static MeshKit Birch(bool far)
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 9f, 0.2f, 0.1f, far ? 4 : 6, C("#e2ddd2"), false);
        if (!far) for (int i = 0; i < 4; i++) k.Cylinder(new Vector3(0, 1.2f + i * 1.9f + (i % 2) * 0.4f, 0), 0.18f, 0.205f - i * 0.022f, 0.2f - i * 0.022f, 6, C("#2e2a26"), false, i);
        var g = C("#6f9a3a", 1);
        if (far) { k.Blob(new Vector3(0, 9.5f, 0), new Vector3(2.4f, 3.2f, 2.4f), g, 7, 0.2f, 0); return k; }
        k.Blob(new Vector3(0, 10f, 0), new Vector3(2.0f, 2.6f, 2.0f), g, 11);
        k.Blob(new Vector3(1.1f, 8.2f, 0.5f), new Vector3(1.4f, 1.7f, 1.4f), g.Darkened(0.06f), 12);
        k.Blob(new Vector3(-1.0f, 7.6f, -0.6f), new Vector3(1.3f, 1.6f, 1.3f), g.Lightened(0.04f), 13);
        k.Blob(new Vector3(0.3f, 6.8f, 1.1f), new Vector3(1.1f, 1.3f, 1.1f), g.Darkened(0.1f), 14);
        return k;
    }
    static MeshKit Larch(bool far)
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 11f, 0.26f, 0.08f, far ? 4 : 6, C("#5a3c2a"));
        var g = C("#7a9a48", 1);
        int layers = far ? 1 : 4;
        for (int i = 0; i < layers; i++)
        {
            float t = i / (float)layers;
            k.Cylinder(new Vector3(0, 3f + t * 7.5f, 0), far ? 9f : 3.4f, M.Lerp(2.2f, 0.8f, t), 0.1f, far ? 5 : 7, g.Darkened(0.05f * i), false, i * 0.9f);
        }
        return k;
    }
    static MeshKit Dead(bool far)
    {
        var k = new MeshKit();
        var c = C("#6e6458");
        k.Cylinder(Vector3.Zero, 8f, 0.25f, 0.06f, far ? 4 : 5, c);
        if (!far)
        {
            k.Pipe(new Vector3(0, 4, 0), new Vector3(1.6f, 6, 0.3f), 0.08f, 0.02f, 4, c);
            k.Pipe(new Vector3(0, 5.5f, 0), new Vector3(-1.2f, 7.2f, -0.6f), 0.07f, 0.02f, 4, c);
            k.Pipe(new Vector3(0, 3f, 0), new Vector3(0.3f, 4.2f, 1.4f), 0.07f, 0.02f, 4, c);
        }
        return k;
    }
    static MeshKit Bush(Color g, uint s)
    {
        var k = new MeshKit();
        k.Blob(new Vector3(0, 0.6f, 0), new Vector3(1.0f, 0.75f, 1.0f), g, 21 + s);
        k.Blob(new Vector3(0.7f, 0.45f, 0.3f), new Vector3(0.65f, 0.5f, 0.65f), g.Darkened(0.08f), 22 + s);
        k.Blob(new Vector3(-0.5f, 0.4f, -0.5f), new Vector3(0.6f, 0.5f, 0.6f), g.Lightened(0.05f), 23 + s);
        return k;
    }
    static MeshKit Berry()
    {
        var k = Bush(C("#3a5a2c", 1), 4);
        var red = C("#a8222a", 1);
        for (int i = 0; i < 9; i++)
        {
            float a = i * 2.4f, r = 0.75f + 0.2f * (i % 3);
            k.Blob(new Vector3(MathF.Cos(a) * r, 0.5f + 0.25f * (i % 2), MathF.Sin(a) * r), new Vector3(0.09f, 0.09f, 0.09f), red, (uint)(40 + i), 0.05f, 0);
        }
        return k;
    }
    static MeshKit Rock(uint s, float size)
    {
        var k = new MeshKit();
        k.Blob(new Vector3(0, size * 0.25f, 0), new Vector3(size, size * 0.7f, size * 0.85f), C("#7c7a74"), 31 + s, 0.28f);
        return k;
    }
    static MeshKit Log()
    {
        var k = new MeshKit();
        k.Pipe(new Vector3(-3.5f, 0.3f, 0), new Vector3(3.5f, 0.32f, 0), 0.32f, 0.26f, 6, C("#5c4634"));
        k.Pipe(new Vector3(0.6f, 0.4f, 0), new Vector3(1.3f, 0.9f, 0.6f), 0.07f, 0.03f, 4, C("#5c4634"));
        return k;
    }
    static MeshKit Stump()
    {
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 0.55f, 0.42f, 0.36f, 7, C("#5e4836"));
        k.Cylinder(new Vector3(0, 0.55f, 0), 0.01f, 0.36f, 0.36f, 7, C("#b89a6a"));
        return k;
    }
    static MeshKit Reeds()
    {
        var k = new MeshKit();
        for (int i = 0; i < 14; i++)
        {
            float a = i * 2.39f, r = 0.15f + 0.5f * Hash.F(i, 9, 3);
            var b = new Vector3(MathF.Cos(a) * r, 0, MathF.Sin(a) * r);
            float h = 1.1f + Hash.F(i, 2, 7) * 0.9f;
            var tip = b + new Vector3(0.15f * MathF.Cos(a), h, 0.15f * MathF.Sin(a));
            var side = new Vector3(-MathF.Sin(a), 0, MathF.Cos(a)) * 0.04f;
            var col = C(i % 3 == 0 ? "#8a8a4a" : "#6a7a3a", 1);
            k.Tri(b - side, b + side, tip, col);
            k.Tri(b + side, b - side, tip, col);
        }
        return k;
    }

    // ------------------------------------------------------------ placement
    static readonly Flora[] TreeKinds = { Flora.Spruce, Flora.Pine, Flora.Birch, Flora.Larch, Flora.DeadTree };

    public static float ForestDensity(WorldMap w, float x, float z)
    {
        float jx = x + Noise.Perlin(x / 230f, z / 230f, w.Seed + 401) * 260f, jz = z + Noise.Perlin(x / 230f + 9, z / 230f, w.Seed + 402) * 260f;
        var reg = RegionInfo.Get(w.RegionAt(jx, jz));
        float n = Noise.Fbm(x / 420f, z / 420f, w.Seed + 300, 3) * 0.5f + 0.5f;
        float patch = M.SmoothStep(0.28f, 0.62f, n);
        float d = reg.TreeDensity * (0.25f + 1.1f * patch);
        float h = w.MacroHeight(x, z);
        d *= 1f - M.SmoothStep(430f, 620f, h);
        return d * (1f - w.ClearAt(x, z));
    }

    /// <summary>All plants in a square [x0,x0+size)×[z0,z0+size). Deterministic.</summary>
    public static List<PlantInst> Generate(WorldMap w, float x0, float z0, float size)
    {
        var list = new List<PlantInst>(1500);
        const float cell = 6.2f;
        int n = (int)(size / cell);
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int gi = (int)MathF.Floor(x0 / cell) + i, gj = (int)MathF.Floor(z0 / cell) + j;
                uint h = Hash.U(gi, gj, w.Seed + 7);
                float x = (gi + (h & 255) / 255f * 0.9f) * cell, z = (gj + ((h >> 8) & 255) / 255f * 0.9f) * cell;
                float roll = ((h >> 16) & 1023) / 1023f;
                if (w.ClearAt(x, z) > 0.4f) continue;
                if (w.WaterLevel(x, z) > WorldMap.NoWater + 1)
                {
                    // reeds in shallow water near shores
                    if (roll < 0.25f && w.WaterDepth(x, z) < 0.5f) list.Add(new PlantInst { Kind = Flora.Reeds, Pos = new Vector3(x, w.GroundHeight(x, z), z), Yaw = roll * 40, Scale = 0.8f + roll, Gi = gi, Gj = gj, VarX = (int)x, VarZ = (int)z });
                    continue;
                }
                float ny = w.GroundNormalY(x, z);
                float dens = ForestDensity(w, x, z);
                float hgt = 0;
                bool have = false; Flora kind = Flora.Spruce;
                if (ny > 0.62f && roll < dens * 0.55f)
                {
                    float jx = x + Noise.Perlin(x / 180f, z / 180f, w.Seed + 403) * 300f, jz = z + Noise.Perlin(x / 180f, z / 180f + 3, w.Seed + 404) * 300f;
                    var reg = RegionInfo.Get(w.RegionAt(jx, jz));
                    float alt = w.MacroHeight(x, z);
                    float larchBoost = M.SmoothStep(300, 500, alt) * 4;
                    var rr = new Rng(h ^ 0xABCD);
                    kind = rr.Weighted(new (Flora, float)[] { (Flora.Spruce, reg.Spruce), (Flora.Pine, reg.Pine), (Flora.Birch, reg.Birch * (1 - larchBoost / 5)), (Flora.Larch, reg.Larch + larchBoost), (Flora.DeadTree, reg.Dead) });
                    have = true;
                    hgt = 0.65f + rr.F() * 0.7f;
                    if (dens < 0.25f) hgt *= 0.85f;
                }
                else
                {
                    float r2 = ((h >> 26) & 63) / 63f;
                    var reg = RegionInfo.Get(w.RegionAt(x, z));
                    float rock = w.RockAt(x, z);
                    if (r2 < 0.06f * reg.BushDensity + dens * 0.05f && ny > 0.7f) { kind = (h & 0x40000000) != 0 ? Flora.Willow : (h & 0x20000000) != 0 ? Flora.BerryBush : Flora.Bush; have = true; hgt = 0.6f + roll * 0.7f; }
                    else if (r2 > 0.985f - rock * 0.05f - (1 - ny) * 0.08f) { kind = r2 > 0.997f || (rock > 0.6f && r2 > 0.99f) ? Flora.Boulder : Flora.Rock; have = true; hgt = 0.6f + roll; }
                    else if (dens > 0.4f && r2 > 0.955f && r2 < 0.965f) { kind = Flora.Log; have = true; hgt = 0.8f + roll * 0.4f; }
                    else if (dens > 0.3f && r2 > 0.94f && r2 < 0.95f) { kind = Flora.Stump; have = true; hgt = 0.8f + roll * 0.5f; }
                }
                if (!have) continue;
                float y = w.GroundHeight(x, z) - (kind is Flora.Rock or Flora.Boulder ? 0.3f : 0.05f);
                list.Add(new PlantInst { Kind = kind, Pos = new Vector3(x, y, z), Yaw = (h >> 3) % 628 / 100f, Scale = hgt, Gi = gi, Gj = gj, VarX = (int)x, VarZ = (int)z });
            }
        return list;
    }
}

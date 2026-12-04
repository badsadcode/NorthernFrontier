using System;
using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>Renders roads, tracks and the railway as ground-hugging strips, plus wooden bridges with collision.</summary>
public partial class RoadSystem : Node3D
{
    /// <summary>The dirt road / track material (shaders/road.gdshader); GameWorld sets its season like the terrain's.</summary>
    public static ShaderMaterial RoadMat;

    public void Build(WorldMap w)
    {
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.95f };
        RoadMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/road.gdshader") };
        TerrainTextures.Bind(RoadMat);
        foreach (var r in w.Roads)
        {
            for (int s = 0; s + 1 < r.Pts.Count; s += 64)
            {
                int e = Math.Min(r.Pts.Count - 1, s + 64);
                var k = new MeshKit();
                if (r.Kind == RoadKind.Rail) Rail(k, r, s, e, w); else Strip(k, r, s, e, w);
                var mi = new MeshInstance3D { Mesh = k.ToMesh(null, r.Kind == RoadKind.Rail ? mat : RoadMat), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                mi.VisibilityRangeEnd = 1400;
                AddChild(mi);
            }
            Bridges(r);
        }
    }

    static Vector3 P(Road r, int i) => new(r.Pts[i].x, r.Pts[i].y, r.Pts[i].z);
    static Vector3 Side(Road r, int i)
    {
        var a = P(r, Math.Max(0, i - 1)); var b = P(r, Math.Min(r.Pts.Count - 1, i + 1));
        var d = b - a; d.Y = 0; d = d.Normalized();
        return new Vector3(-d.Z, 0, d.X);
    }

    void Strip(MeshKit k, Road r, int s, int e, WorldMap w)
    {
        float half = r.Width * 0.5f;
        var road = r.Kind == RoadKind.Road ? new Color("#6e5d48") : new Color("#6a5a40");
        road.A = r.Kind == RoadKind.Track ? 1 : 0;   // tracks grow grass down the middle (road.gdshader)
        float along = 0;
        for (int i = 0; i < s; i++) along += P(r, i).DistanceTo(P(r, i + 1));
        for (int i = s; i < e; i++)
        {
            if (r.Bridge[i] && r.Bridge[i + 1]) { along += P(r, i).DistanceTo(P(r, i + 1)); continue; }
            var a = P(r, i); var b = P(r, i + 1); var sa = Side(r, i); var sb = Side(r, i + 1);
            // settlements paint their own ground; overlapping strips there looked like broken pieces
            var town = w.NearestSettlement(a.X, a.Z, out float td); if (td < town.Radius * 0.85f) { along += a.DistanceTo(P(r, i + 1)); continue; }
            // follow the actual ground so the strip never floats or sinks
            Vector3 G2(Vector3 p) => new(p.X, w.GroundHeight(p.X, p.Z) + 0.06f, p.Z);
            // a little wider than the road so the ragged edges have room to fray; UV = (across -1..1, along in metres)
            float wide = half * 1.25f, ta = along, tb = along + a.DistanceTo(b);
            int lanes = 4;
            for (int l = 0; l < lanes; l++)
            {
                float u0 = -wide + l * (2 * wide / lanes), u1 = u0 + 2 * wide / lanes;
                k.Quad(G2(a + sa * u1), G2(b + sb * u1), G2(b + sb * u0), G2(a + sa * u0), road);
                // Quad adds (A, C, B) and (A, D, C) with A = a·u1, B = b·u1, C = b·u0, D = a·u0
                float x0 = u0 / wide, x1 = u1 / wide; int o = k.UV.Count - 6;
                k.UV[o] = new Vector2(x1, ta); k.UV[o + 1] = new Vector2(x0, tb); k.UV[o + 2] = new Vector2(x1, tb);
                k.UV[o + 3] = new Vector2(x1, ta); k.UV[o + 4] = new Vector2(x0, ta); k.UV[o + 5] = new Vector2(x0, tb);
            }
            along = tb;
        }
    }

    void Rail(MeshKit k, Road r, int s, int e, WorldMap w)
    {
        var ballast = new Color("#6a665e"); var steel = new Color("#5a4a40"); var tie = new Color("#4a3a2c");
        for (int i = s; i < e; i++)
        {
            var a = P(r, i); var b = P(r, i + 1); var sa = Side(r, i); var sb = Side(r, i + 1);
            bool br = r.Bridge[i] && r.Bridge[i + 1];
            float ga = br ? a.Y : MathF.Max(a.Y, w.GroundHeight(a.X, a.Z)) + 0.1f, gb = br ? b.Y : MathF.Max(b.Y, w.GroundHeight(b.X, b.Z)) + 0.1f;
            var A = new Vector3(a.X, ga, a.Z); var B = new Vector3(b.X, gb, b.Z);
            if (!br) k.Quad(A + sa * 2.0f, B + sb * 2.0f, B - sb * 2.0f, A - sa * 2.0f, ballast);
            // sleepers every ~1 m
            var d = B - A; float len = d.Length();
            for (float t = 0; t < len; t += 1.1f)
            {
                var c = A + d * (t / len) + Vector3.Up * 0.08f;
                k.BoxBasis(c, new Vector3(2.4f, 0.12f, 0.25f), new Basis(Vector3.Up, MathF.Atan2(d.X, d.Z)), tie);
            }
            foreach (float off in new[] { -0.76f, 0.76f })
            {
                var p0 = A + sa * off + Vector3.Up * 0.22f; var p1 = B + sb * off + Vector3.Up * 0.22f;
                k.Quad(p0 + sa * 0.04f, p1 + sb * 0.04f, p1 - sb * 0.04f, p0 - sa * 0.04f, steel.Lightened(0.2f));
                k.Quad(p0 - sa * 0.04f - Vector3.Up * 0.12f, p1 - sb * 0.04f - Vector3.Up * 0.12f, p1 - sb * 0.04f, p0 - sa * 0.04f, steel);
                k.Quad(p0 + sa * 0.04f, p1 + sb * 0.04f, p1 + sb * 0.04f - Vector3.Up * 0.12f, p0 + sa * 0.04f - Vector3.Up * 0.12f, steel);
            }
        }
    }

    void Bridges(Road r)
    {
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.9f };
        int i = 0;
        while (i < r.Pts.Count)
        {
            if (!r.Bridge[i]) { i++; continue; }
            int a = i; while (i < r.Pts.Count && r.Bridge[i]) i++;
            int b = Math.Min(i, r.Pts.Count - 1);
            a = Math.Max(0, a - 1);
            var k = new MeshKit(); var body = new StaticBody3D { Name = "Bridge" };
            float half = r.Kind == RoadKind.Rail ? 2.6f : r.Width * 0.5f + 0.4f;
            var plank = new Color("#7a6248"); var post = new Color("#4e3e30");
            for (int j = a; j < b; j++)
            {
                var p = P(r, j); var q = P(r, j + 1);
                var d = q - p; float len = d.Length(); if (len < 0.01f) continue;
                var mid = (p + q) / 2; float yaw = MathF.Atan2(d.X, d.Z); float pitch = -MathF.Asin(Math.Clamp(d.Y / len, -1, 1));
                var bas = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, pitch);
                k.BoxBasis(mid, new Vector3(half * 2, 0.3f, len + 0.05f), bas, plank);
                k.BoxBasis(mid + bas * new Vector3(half, 0.55f, 0), new Vector3(0.12f, 0.12f, len), bas, post);
                k.BoxBasis(mid + bas * new Vector3(-half, 0.55f, 0), new Vector3(0.12f, 0.12f, len), bas, post);
                var g = G.World.GroundHeight(p.X, p.Z);
                float h = p.Y - g;
                if (j % 2 == 0)
                    foreach (float sx in new[] { -half + 0.2f, half - 0.2f })
                    {
                        var pp = p + new Basis(Vector3.Up, yaw) * new Vector3(sx, 0, 0);
                        k.Cylinder(new Vector3(pp.X, g - 1, pp.Z), h + 1.9f, 0.15f, 0.13f, 6, post);
                    }
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(half * 2, 0.3f, len + 0.1f) }, Transform = new Transform3D(bas, mid) });
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.15f, 1.2f, len) }, Transform = new Transform3D(bas, mid + bas * new Vector3(half + 0.1f, 0.6f, 0)) });
                body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.15f, 1.2f, len) }, Transform = new Transform3D(bas, mid + bas * new Vector3(-half - 0.1f, 0.6f, 0)) });
            }
            AddChild(new MeshInstance3D { Mesh = k.ToMesh(null, mat) });
            AddChild(body);
        }
    }
}

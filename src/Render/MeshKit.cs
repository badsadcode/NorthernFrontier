using System;
using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>
/// Thread-safe procedural mesh builder (plain arrays, no Godot objects until <see cref="ToMesh"/>).
/// Flat-shaded, vertex-coloured, low-poly: the house style shared by trees, rocks, buildings and props.
/// Alpha of the vertex colour is a free channel (foliage uses it for "leafiness").
/// </summary>
public class MeshKit
{
    public readonly List<Vector3> V = new();
    public readonly List<Vector3> Nrm = new();
    public readonly List<Color> Col = new();
    public readonly List<Vector2> UV = new();
    public Transform3D Xf = Transform3D.Identity;
    public bool Smooth; // when true, triangles keep supplied normals (terrain-like)

    public int Count => V.Count;

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color col)
    {
        a = Xf * a; b = Xf * b; c = Xf * c;
        var n = (b - a).Cross(c - a);
        float l = n.Length(); n = l > 1e-9f ? n / l : Vector3.Up;
        // Godot front faces are clockwise when seen from the front
        V.Add(a); V.Add(c); V.Add(b);
        Nrm.Add(n); Nrm.Add(n); Nrm.Add(n);
        Col.Add(col); Col.Add(col); Col.Add(col);
        UV.Add(new Vector2(a.X + a.Z, a.Y)); UV.Add(new Vector2(c.X + c.Z, c.Y)); UV.Add(new Vector2(b.X + b.Z, b.Y));
    }
    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color col) { Tri(a, b, c, col); Tri(a, c, d, col); }

    /// <summary>Axis-aligned box (in the current transform), optional per-face colour tweaks.</summary>
    public void Box(Vector3 center, Vector3 size, Color col, bool top = true, bool bottom = false)
    {
        var h = size * 0.5f; var c = center;
        Vector3 p(float x, float y, float z) => c + new Vector3(x * h.X, y * h.Y, z * h.Z);
        Color side = col.Darkened(0.06f);
        Quad(p(-1, -1, 1), p(1, -1, 1), p(1, 1, 1), p(-1, 1, 1), col);         // +Z
        Quad(p(1, -1, -1), p(-1, -1, -1), p(-1, 1, -1), p(1, 1, -1), col);     // -Z
        Quad(p(1, -1, 1), p(1, -1, -1), p(1, 1, -1), p(1, 1, 1), side);        // +X
        Quad(p(-1, -1, -1), p(-1, -1, 1), p(-1, 1, 1), p(-1, 1, -1), side);    // -X
        if (top) Quad(p(-1, 1, 1), p(1, 1, 1), p(1, 1, -1), p(-1, 1, -1), col.Lightened(0.04f));
        if (bottom) Quad(p(-1, -1, -1), p(1, -1, -1), p(1, -1, 1), p(-1, -1, 1), col.Darkened(0.2f));
    }

    /// <summary>Box rotated around Y by <paramref name="yaw"/> radians.</summary>
    public void BoxRot(Vector3 center, Vector3 size, float yaw, Color col, bool top = true)
    {
        var old = Xf;
        Xf = old * new Transform3D(new Basis(Vector3.Up, yaw), center);
        Box(Vector3.Zero, size, col, top);
        Xf = old;
    }

    /// <summary>Box with arbitrary basis.</summary>
    public void BoxBasis(Vector3 center, Vector3 size, Basis b, Color col)
    {
        var old = Xf; Xf = old * new Transform3D(b, center); Box(Vector3.Zero, size, col, true, true); Xf = old;
    }

    /// <summary>Tapered cylinder / cone along +Y from base.</summary>
    public void Cylinder(Vector3 b, float h, float r0, float r1, int seg, Color col, bool caps = true, float rot = 0)
    {
        for (int i = 0; i < seg; i++)
        {
            float a0 = rot + i * MathF.Tau / seg, a1 = rot + (i + 1) * MathF.Tau / seg;
            var d0 = new Vector3(MathF.Cos(a0), 0, MathF.Sin(a0)); var d1 = new Vector3(MathF.Cos(a1), 0, MathF.Sin(a1));
            var p0 = b + d0 * r0; var p1 = b + d1 * r0; var q0 = b + Vector3.Up * h + d0 * r1; var q1 = b + Vector3.Up * h + d1 * r1;
            var c = col.Darkened(0.05f * (i % 2));
            if (r1 > 0.0001f) Quad(p0, q0, q1, p1, c); else Tri(p0, q0, p1, c);
            if (caps && r1 > 0.0001f) Tri(b + Vector3.Up * h, q1, q0, col.Lightened(0.05f));
            if (caps) Tri(b, p0, p1, col.Darkened(0.2f));
        }
    }
    /// <summary>Cylinder between two arbitrary points.</summary>
    public void Pipe(Vector3 a, Vector3 b, float r0, float r1, int seg, Color col)
    {
        var d = b - a; float len = d.Length(); if (len < 1e-4f) return;
        var up = d / len;
        var side = MathF.Abs(up.Y) < 0.95f ? up.Cross(Vector3.Up).Normalized() : up.Cross(Vector3.Right).Normalized();
        var fwd = side.Cross(up);
        var old = Xf; Xf = old * new Transform3D(new Basis(side, up, fwd), a);
        Cylinder(Vector3.Zero, len, r0, r1, seg, col, false);
        Xf = old;
    }

    /// <summary>Low-poly blob (octahedron subdivided once), jittered by a seed.</summary>
    public void Blob(Vector3 c, Vector3 r, Color col, uint seed, float jitter = 0.18f, int sub = 1)
    {
        var verts = new List<Vector3> { Vector3.Up, Vector3.Down, Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back };
        var tris = new List<(int, int, int)> { (0, 4, 3), (0, 3, 5), (0, 5, 2), (0, 2, 4), (1, 3, 4), (1, 5, 3), (1, 2, 5), (1, 4, 2) };
        for (int s = 0; s < sub; s++)
        {
            var cache = new Dictionary<long, int>();
            int Mid(int i, int j)
            {
                long k = i < j ? ((long)i << 32) | (uint)j : ((long)j << 32) | (uint)i;
                if (cache.TryGetValue(k, out int m)) return m;
                verts.Add((verts[i] + verts[j]).Normalized()); cache[k] = verts.Count - 1; return verts.Count - 1;
            }
            var nt = new List<(int, int, int)>();
            foreach (var (a, b, cc) in tris) { int ab = Mid(a, b), bc = Mid(b, cc), ca = Mid(cc, a); nt.Add((a, ab, ca)); nt.Add((b, bc, ab)); nt.Add((cc, ca, bc)); nt.Add((ab, bc, ca)); }
            tris = nt;
        }
        var pts = new Vector3[verts.Count];
        for (int i = 0; i < verts.Count; i++)
        {
            float j = 1f + (Hash.F(i, (int)seed, 17) - 0.5f) * 2f * jitter;
            pts[i] = c + verts[i] * r * j;
        }
        int t = 0;
        foreach (var (a, b, cc) in tris)
        {
            var cl = col.Darkened(Hash.F(t++, (int)seed, 5) * 0.12f);
            Tri(pts[a], pts[cc], pts[b], cl);
        }
    }

    /// <summary>A gabled roof over a rectangle (local axes), ridge along X.</summary>
    public void GableRoof(Vector3 center, float sx, float sz, float rise, float over, Color col, Color gable)
    {
        float hx = sx / 2 + over, hz = sz / 2 + over;
        var a = center + new Vector3(-hx, 0, -hz); var b = center + new Vector3(hx, 0, -hz);
        var c = center + new Vector3(hx, 0, hz); var d = center + new Vector3(-hx, 0, hz);
        var r0 = center + new Vector3(-hx, rise, 0); var r1 = center + new Vector3(hx, rise, 0);
        Quad(d, c, r1, r0, col);           // south slope (+Z)
        Quad(b, a, r0, r1, col.Darkened(0.08f)); // north slope
        // underside so roofs aren't see-through from inside
        Quad(r0, r1, c, d, col.Darkened(0.4f)); Quad(r1, r0, a, b, col.Darkened(0.4f));
        // gable triangles
        var ga = center + new Vector3(-sx / 2, 0, -sz / 2); var gd = center + new Vector3(-sx / 2, 0, sz / 2);
        var gb = center + new Vector3(sx / 2, 0, -sz / 2); var gc = center + new Vector3(sx / 2, 0, sz / 2);
        float rr = rise * (sz / 2) / hz;
        Tri(gd, center + new Vector3(-sx / 2, rr, 0), ga, gable);
        Tri(gb, center + new Vector3(sx / 2, rr, 0), gc, gable);
        Tri(ga, center + new Vector3(-sx / 2, rr, 0), gd, gable.Darkened(0.3f));
        Tri(gc, center + new Vector3(sx / 2, rr, 0), gb, gable.Darkened(0.3f));
    }

    public void Append(MeshKit o, Transform3D t)
    {
        var old = Xf; Xf = t;
        for (int i = 0; i < o.V.Count; i += 3) { var c = o.Col[i]; var a = o.V[i]; var cc = o.V[i + 1]; var b = o.V[i + 2]; Tri(a, b, cc, c); }
        Xf = old;
    }

    public ArrayMesh ToMesh(ArrayMesh into = null, Material mat = null)
    {
        var m = into ?? new ArrayMesh();
        if (V.Count == 0) return m;
        var arr = new Godot.Collections.Array();
        arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = V.ToArray();
        arr[(int)Mesh.ArrayType.Normal] = Nrm.ToArray();
        arr[(int)Mesh.ArrayType.Color] = Col.ToArray();
        arr[(int)Mesh.ArrayType.TexUV] = UV.ToArray();
        m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        if (mat != null) m.SurfaceSetMaterial(m.GetSurfaceCount() - 1, mat);
        return m;
    }

    /// <summary>Triangle soup for a ConcavePolygonShape3D (same winding as the mesh).</summary>
    public Vector3[] Faces() => V.ToArray();

    public static Color Hex(string h) => new Color(h);
    public static Color Vary(Color c, uint seed, float amt = 0.08f)
    {
        float k = (Hash.F((int)seed, 3, 11) - 0.5f) * 2 * amt;
        return new Color(Math.Clamp(c.R + k, 0, 1), Math.Clamp(c.G + k * 0.9f, 0, 1), Math.Clamp(c.B + k * 0.7f, 0, 1), c.A);
    }
}

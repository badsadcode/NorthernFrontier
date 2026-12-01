using System;
using System.Collections.Generic;
using Godot;

namespace NF;

public enum WallStyle { Log, Cedar, Plank, Painted, Brick, Whitewash, Panel, Concrete, Stone, Iron }
public enum RoofStyle { Gable, Flat, Shed, None }

/// <summary>Recipe for one rectangular building. Local frame: origin at floor centre, door wall at +Z.</summary>
public class BSpec
{
    public float W = 6, D = 5, H = 2.7f;
    public WallStyle Wall = WallStyle.Log;
    public RoofStyle Roof = RoofStyle.Gable;
    public Color? WallCol, RoofCol, TrimCol;
    public bool Lit, Derelict, Ruined, Chimney, Porch, Partition, BackDoor;
    public int Storeys = 1;
    public float DoorX, DoorW = 1.0f, Plinth = 0.3f, Pitch = 0.6f, WinDensity = 1f;
    public bool NoDoor, BigDoor;      // NoDoor: open doorway; BigDoor: 3 m garage/barn opening (no door leaf)
    public bool Shutters;
}

/// <summary>Result: where the building ended up (site-local transform at floor centre).</summary>
public class BRef
{
    public Transform3D T; public BSpec S; public float Top;
    public Vector3 Front => new(S.DoorX, 0, S.D / 2 + 1.4f);
    public float In => S.Wall is WallStyle.Log or WallStyle.Cedar or WallStyle.Stone ? 0.32f : 0.22f; // wall thickness
    public float HalfW => S.W / 2 - In; public float HalfD => S.D / 2 - In;
}

public static class Bld
{
    static Color WallColor(BSpec b, Rng r) => b.WallCol ?? b.Wall switch
    {
        WallStyle.Log => Pal.Vary(Pal.Log, r), WallStyle.Cedar => Pal.Vary(Pal.LogCedar, r), WallStyle.Plank => Pal.Vary(Pal.Plank, r),
        WallStyle.Painted => r.Pick(new[] { Pal.PaintGreen, Pal.PaintBlue, Pal.PaintYellow, Pal.PaintRed.Lightened(0.1f) }),
        WallStyle.Brick => Pal.Vary(Pal.Brick, r), WallStyle.Whitewash => Pal.Vary(Pal.Whitewash, r, 0.03f), WallStyle.Panel => Pal.Vary(Pal.Panel, r, 0.03f),
        WallStyle.Concrete => Pal.Vary(Pal.Concrete, r, 0.04f), WallStyle.Stone => Pal.Vary(Pal.Stone, r), _ => Pal.Vary(Pal.Rust, r),
    };

    public static BRef Build(Site s, float x, float z, float yaw, BSpec b)
    {
        var r = s.R;
        float t = b.Wall is WallStyle.Log or WallStyle.Cedar or WallStyle.Stone ? 0.32f : 0.22f;
        var flat = new Transform3D(new Basis(Vector3.Up, yaw), new Vector3(x, 0, z));
        float gmin = 1e9f, gmax = -1e9f;
        for (int i = 0; i < 9; i++)
        {
            float u = (i % 3 - 1) * (b.W / 2 + 0.4f), v = (i / 3 - 1) * (b.D / 2 + 0.4f);
            var p = flat * new Vector3(u, 0, v);
            float g = s.Ground(p.X, p.Z); gmin = MathF.Min(gmin, g); gmax = MathF.Max(gmax, g);
        }
        // door threshold too
        var dp = flat * new Vector3(b.DoorX, 0, b.D / 2 + 1.5f);
        float gd = s.Ground(dp.X, dp.Z); gmin = MathF.Min(gmin, gd);
        float floorY = gmax + b.Plinth;
        var T = new Transform3D(new Basis(Vector3.Up, yaw), new Vector3(x, floorY, z));
        var br = new BRef { T = T, S = b };
        var wc = WallColor(b, r);
        var trim = b.TrimCol ?? (b.Wall is WallStyle.Log or WallStyle.Cedar ? Pal.Vary(Pal.Trim, r).Lerp(Pal.PaintBlue, r.Chance(0.5f) ? 0.5f : 0f) : Pal.Trim);
        if (b.Derelict) { wc = wc.Darkened(0.12f); trim = trim.Darkened(0.25f); }
        var roofc = b.RoofCol ?? r.Pick(new[] { Pal.RoofIron, Pal.RoofRust, Pal.RoofGreen, Pal.RoofTar, Pal.RoofBlue, Pal.PlankDark });
        if (b.Derelict) roofc = roofc.Lerp(Pal.Rust, 0.4f).Darkened(0.1f);

        // foundation down to the lowest ground
        float depth = floorY - gmin + 0.5f;
        var plinth = b.Wall is WallStyle.Panel or WallStyle.Concrete or WallStyle.Brick ? Pal.ConcreteDark : b.Wall == WallStyle.Stone ? Pal.Stone.Darkened(0.15f) : Pal.Stone;
        s.Solid(T, new Vector3(0, -depth / 2, 0), new Vector3(b.W + 0.12f, depth, b.D + 0.12f), plinth);
        s.Vis(T, new Vector3(0, 0.01f, 0), new Vector3(b.W - 2 * t + 0.02f, 0.03f, b.D - 2 * t + 0.02f),
            b.Wall is WallStyle.Panel or WallStyle.Concrete ? Pal.Concrete.Darkened(0.1f) : Pal.Vary(Pal.Wood, r).Darkened(b.Derelict ? 0.25f : 0.05f));

        // front steps / porch
        float rise = floorY - gd;
        if (b.Porch)
        {
            float pd = 1.8f;
            s.Solid(T, new Vector3(0, -0.06f, b.D / 2 + pd / 2), new Vector3(b.W, 0.14f, pd), Pal.Vary(Pal.Wood, r).Darkened(0.1f));
            float pdepth = rise + 0.4f;
            for (int k = -1; k <= 1; k += 2) s.Solid(T, new Vector3(k * (b.W / 2 - 0.15f), -pdepth / 2, b.D / 2 + pd - 0.15f), new Vector3(0.18f, pdepth, 0.18f), Pal.LogDark);
            for (int k = -1; k <= 1; k += 2) s.Vis(T, new Vector3(k * (b.W / 2 - 0.15f), 1.15f, b.D / 2 + pd - 0.15f), new Vector3(0.14f, 2.3f, 0.14f), Pal.LogDark);
            var roofT = T * new Transform3D(new Basis(Vector3.Right, 0.22f), new Vector3(0, 2.35f, b.D / 2 + pd / 2));
            s.Vis(roofT, Vector3.Zero, new Vector3(b.W + 0.3f, 0.07f, pd + 0.3f), roofc);
            // railing
            s.Vis(T, new Vector3(-b.W / 2 + 0.6f, 0.85f, b.D / 2 + pd - 0.1f), new Vector3(1.0f, 0.08f, 0.08f), trim);
            s.Vis(T, new Vector3(b.W / 2 - 0.6f, 0.85f, b.D / 2 + pd - 0.1f), new Vector3(1.0f, 0.08f, 0.08f), trim);
            Steps(s, T, new Vector3(b.DoorX, 0, b.D / 2 + pd), rise, b.DoorW + 0.8f);
        }
        else if (rise > 0.12f && !b.BigDoor) Steps(s, T, new Vector3(b.DoorX, 0, b.D / 2), rise, b.DoorW + 0.6f);
        else if (b.BigDoor && rise > 0.1f)
        {
            // ramp for vehicles
            float len = MathF.Max(1.5f, rise * 4);
            var rt = T * new Transform3D(new Basis(Vector3.Right, MathF.Atan2(rise, len)), new Vector3(b.DoorX, -rise / 2 - 0.05f, b.D / 2 + len / 2));
            s.Solid(rt, Vector3.Zero, new Vector3(3.2f, 0.12f, len + 0.1f), Pal.ConcreteDark);
        }

        // walls
        int storeys = Math.Max(1, b.Storeys);
        float H = b.H;
        for (int st = 0; st < storeys; st++)
        {
            float y0 = st * H;
            bool ground = st == 0;
            var front = new List<(float c, float w, float y0, float y1, bool win)>();
            if (ground)
            {
                if (b.BigDoor) front.Add((b.DoorX, 3.0f, 0, MathF.Min(2.8f, H - 0.3f), false));
                else front.Add((b.DoorX, b.DoorW, 0, 2.05f, false));
            }
            AddWindows(front, b.W - 2 * t, b, ground ? b.DoorX : 99, ground ? (b.BigDoor ? 3.0f : b.DoorW) : 0, H, r);
            var back = new List<(float c, float w, float y0, float y1, bool win)>();
            if (ground && b.BackDoor) back.Add((0, 0.95f, 0, 2.0f, false));
            AddWindows(back, b.W - 2 * t, b, ground && b.BackDoor ? 0 : 99, 0.95f, H, r);
            var left = new List<(float c, float w, float y0, float y1, bool win)>();
            var right = new List<(float c, float w, float y0, float y1, bool win)>();
            AddWindows(left, b.D - 2 * t, b, 99, 0, H, r);
            AddWindows(right, b.D - 2 * t, b, 99, 0, H, r);
            float hh = H;
            float ruin(float c) => b.Ruined ? H * (0.35f + 0.65f * Hash.F((int)(c * 10), st, (uint)(x * 7 + z))) : H;
            Wall(s, T, b, wc, trim, true, b.D / 2 - t / 2, -b.W / 2, b.W / 2, y0, hh, t, front, ruin, r, 1);
            Wall(s, T, b, wc, trim, true, -b.D / 2 + t / 2, -b.W / 2, b.W / 2, y0, hh, t, back, ruin, r, -1);
            Wall(s, T, b, wc, trim, false, b.W / 2 - t / 2, -b.D / 2 + t, b.D / 2 - t, y0, hh, t, right, ruin, r, 1);
            Wall(s, T, b, wc, trim, false, -b.W / 2 + t / 2, -b.D / 2 + t, b.D / 2 - t, y0, hh, t, left, ruin, r, -1);
            if (st > 0) s.Solid(T, new Vector3(0, y0 - 0.1f, 0), new Vector3(b.W - 0.05f, 0.2f, b.D - 0.05f), Pal.ConcreteDark);
        }
        if (ground_door(b))
        {
            var hinge = new Vector3(b.DoorX - b.DoorW / 2 + 0.02f, 0, b.D / 2 - t / 2);
            bool missing = b.Derelict && r.Chance(0.35f);
            if (!missing)
            {
                var col = b.Wall is WallStyle.Panel or WallStyle.Concrete ? Pal.Vary(Pal.PaintBlue, r).Darkened(0.2f) : Pal.Vary(Pal.Wood, r).Darkened(0.15f);
                if (b.Derelict) col = col.Darkened(0.2f);
                float open = b.Derelict && r.Chance(0.5f) ? r.Range(0.6f, 1.6f) : 0f;
                Door(s, T, hinge, b.DoorW - 0.04f, 2.02f, col, open);
            }
        }
        if (b.BackDoor) Door(s, T, new Vector3(0.95f / 2 - 0.02f, 0, -b.D / 2 + t / 2), 0.91f, 1.98f, Pal.Vary(Pal.Wood, r).Darkened(0.2f), 0, true);

        float top = storeys * H;
        br.Top = top;
        if (b.Partition && b.D > 5.5f)
        {
            var gap = new List<(float c, float w, float y0, float y1, bool win)> { (b.W * 0.15f, 1.0f, 0, 2.05f, false) };
            Wall(s, T, b, wc.Lightened(0.08f), trim, true, -b.D / 2 + b.D * 0.42f, -b.W / 2 + t, b.W / 2 - t, 0, H, 0.14f, gap, c => H, r, 0);
        }

        // roof
        if (!b.Ruined) Roof(s, T, b, top, roofc, wc, r, ref br);
        if (b.Ruined) // rubble
            for (int i = 0; i < 6; i++) s.Vis(T, new Vector3(r.Range(-b.W / 3, b.W / 3), 0.15f, r.Range(-b.D / 3, b.D / 3)), new Vector3(r.Range(0.4f, 1.2f), 0.3f, r.Range(0.3f, 0.9f)), wc.Darkened(0.2f));

        if (b.Lit) s.Light(T, new Vector3(0, MathF.Min(H, 2.7f) - 0.45f, 0), MathF.Max(5f, MathF.Max(b.W, b.D) * 0.9f), 1.1f);
        return br;
    }

    static bool ground_door(BSpec b) => !b.NoDoor && !b.BigDoor && !b.Ruined;

    static void AddWindows(List<(float c, float w, float y0, float y1, bool win)> o, float len, BSpec b, float avoid, float avoidW, float H, Rng r)
    {
        if (b.WinDensity <= 0) return;
        float ww = b.Wall is WallStyle.Panel or WallStyle.Concrete or WallStyle.Brick ? 1.3f : 0.9f;
        int n = Math.Max(0, (int)MathF.Round((len - 1.2f) / (2.8f / b.WinDensity)));
        if (len < 3.2f) n = b.WinDensity > 0.9f ? 1 : 0;
        float y0 = MathF.Min(0.95f, H * 0.34f), y1 = MathF.Min(H - 0.45f, y0 + 1.05f);
        for (int i = 0; i < n; i++)
        {
            float c = -len / 2 + len * (i + 0.5f) / n;
            if (MathF.Abs(c - avoid) < (avoidW + ww) / 2 + 0.35f) continue;
            o.Add((c, ww, y0, y1, true));
        }
    }

    /// <summary>One wall with openings. alongX: wall runs along local X at z=pos (else along Z at x=pos).</summary>
    static void Wall(Site s, Transform3D T, BSpec b, Color wc, Color trim, bool alongX, float pos, float a0, float a1, float y0, float H, float t,
        List<(float c, float w, float y0, float y1, bool win)> open, Func<float, float> height, Rng r, int outward)
    {
        open.Sort((p, q) => p.c.CompareTo(q.c));
        Vector3 C(float along, float y, float h, float len) => alongX ? new Vector3(along, y0 + y + h / 2, pos) : new Vector3(pos, y0 + y + h / 2, along);
        Vector3 Sz(float len, float h, float th) => alongX ? new Vector3(len, h, th) : new Vector3(th, h, len);
        void Piece(float u0, float u1, float yy0, float yy1, bool solid = true)
        {
            float len = u1 - u0; if (len < 0.01f || yy1 - yy0 < 0.01f) return;
            float mid = (u0 + u1) / 2;
            if (b.Wall is WallStyle.Log or WallStyle.Cedar && len > 0.05f)
            {
                // stacked logs with a shade alternation, slightly proud of the wall plane
                float course = 0.27f; int n = Math.Max(1, (int)MathF.Round((yy1 - yy0) / course)); float ch = (yy1 - yy0) / n;
                for (int i = 0; i < n; i++)
                {
                    float yb = yy0 + i * ch;
                    var c = ((int)MathF.Round((y0 + yb) / course) % 2 == 0) ? wc : wc.Darkened(0.09f);
                    s.Vis(T, C(mid, yb, ch, len), Sz(len, ch - 0.015f, t + 0.04f * ((i % 2) * 2 - 1) * 0 + t * 0.0f), c);
                }
            }
            else
            {
                var c = wc;
                if (b.Wall == WallStyle.Plank || b.Wall == WallStyle.Painted) c = wc; // planks: vertical battens added below
                s.Vis(T, C(mid, yy0, yy1 - yy0, len), Sz(len, yy1 - yy0, t), c);
                if (b.Wall is WallStyle.Plank or WallStyle.Painted && yy1 - yy0 > 1.2f && outward != 0)
                    for (float u = u0 + 0.6f; u < u1 - 0.2f; u += 1.2f)
                    {
                        var bc = alongX ? new Vector3(u, y0 + (yy0 + yy1) / 2, pos + outward * (t / 2 + 0.01f)) : new Vector3(pos + outward * (t / 2 + 0.01f), y0 + (yy0 + yy1) / 2, u);
                        s.Vis(T, bc, alongX ? new Vector3(0.06f, yy1 - yy0, 0.03f) : new Vector3(0.03f, yy1 - yy0, 0.06f), wc.Darkened(0.12f));
                    }
                if (b.Wall == WallStyle.Panel && yy1 - yy0 > 1.5f && outward != 0)
                {
                    // panel seams
                    var bc = alongX ? new Vector3(mid, y0 + yy1 - 0.02f, pos + outward * (t / 2 + 0.01f)) : new Vector3(pos + outward * (t / 2 + 0.01f), y0 + yy1 - 0.02f, mid);
                    s.Vis(T, bc, alongX ? new Vector3(len, 0.04f, 0.02f) : new Vector3(0.02f, 0.04f, len), wc.Darkened(0.2f));
                }
            }
            if (solid) s.ColBox(T, C(mid, yy0, yy1 - yy0, len), Sz(len, yy1 - yy0, t));
        }
        float cur = a0;
        foreach (var o in open)
        {
            float l0 = o.c - o.w / 2, l1 = o.c + o.w / 2;
            float hh = height(cur);
            Piece(cur, l0, 0, hh);
            float hc = height(o.c);
            if (o.y0 > 0) Piece(l0, l1, 0, MathF.Min(o.y0, hc));
            if (hc > o.y1) Piece(l0, l1, o.y1, hc);
            if (o.win && hc > o.y1)
            {
                // frame, glass (or boards when derelict)
                var cc = alongX ? new Vector3(o.c, y0 + (o.y0 + o.y1) / 2, pos) : new Vector3(pos, y0 + (o.y0 + o.y1) / 2, o.c);
                float ww = o.w, wh = o.y1 - o.y0;
                bool broken = b.Derelict && r.Chance(0.55f);
                if (!broken)
                {
                    var g = b.Lit ? s.Glass : s.GlassDark;
                    var gc = b.Lit ? Pal.GlassLit : Pal.Glass;
                    var oo = g.Xf; g.Xf = T; g.Box(cc, alongX ? new Vector3(ww, wh, 0.04f) : new Vector3(0.04f, wh, ww), gc); g.Xf = oo;
                    // mullions
                    s.Vis(T, cc, alongX ? new Vector3(0.05f, wh, t + 0.02f) : new Vector3(t + 0.02f, wh, 0.05f), trim);
                    s.Vis(T, cc + new Vector3(0, wh * 0.12f, 0), alongX ? new Vector3(ww, 0.05f, t + 0.02f) : new Vector3(t + 0.02f, 0.05f, ww), trim);
                }
                else if (r.Chance(0.5f))
                {
                    for (int k = 0; k < 3; k++)
                        s.VisB(T, cc + (alongX ? new Vector3(0, (k - 1) * wh * 0.3f, outward * t * 0.6f) : new Vector3(outward * t * 0.6f, (k - 1) * wh * 0.3f, 0)),
                            alongX ? new Vector3(ww + 0.2f, 0.12f, 0.03f) : new Vector3(0.03f, 0.12f, ww + 0.2f), new Basis(alongX ? Vector3.Forward : Vector3.Right, r.Range(-0.15f, 0.15f)), Pal.PlankDark);
                }
                // trim frame on the outside
                if (outward != 0)
                {
                    float off = outward * (t / 2 + 0.02f);
                    var top = cc + new Vector3(0, wh / 2 + 0.06f, 0) + (alongX ? new Vector3(0, 0, off) : new Vector3(off, 0, 0));
                    var bot = cc - new Vector3(0, wh / 2 + 0.06f, 0) + (alongX ? new Vector3(0, 0, off) : new Vector3(off, 0, 0));
                    s.Vis(T, top, alongX ? new Vector3(ww + 0.3f, 0.12f, 0.05f) : new Vector3(0.05f, 0.12f, ww + 0.3f), trim);
                    s.Vis(T, bot, alongX ? new Vector3(ww + 0.25f, 0.08f, 0.1f) : new Vector3(0.1f, 0.08f, ww + 0.25f), trim);
                    if (b.Shutters && !b.Derelict)
                        for (int k = -1; k <= 1; k += 2)
                        {
                            var sp = cc + (alongX ? new Vector3(k * (ww / 2 + 0.28f), 0, off) : new Vector3(off, 0, k * (ww / 2 + 0.28f)));
                            s.Vis(T, sp, alongX ? new Vector3(0.48f, wh, 0.04f) : new Vector3(0.04f, wh, 0.48f), trim.Lerp(Pal.PaintBlue, 0.5f));
                        }
                }
            }
            else if (!o.win && hc > o.y1 && outward != 0)
            {
                var cc = alongX ? new Vector3(o.c, y0 + o.y1 + 0.06f, pos + outward * (t / 2 + 0.02f)) : new Vector3(pos + outward * (t / 2 + 0.02f), y0 + o.y1 + 0.06f, o.c);
                s.Vis(T, cc, alongX ? new Vector3(o.w + 0.3f, 0.12f, 0.05f) : new Vector3(0.05f, 0.12f, o.w + 0.3f), trim);
            }
            cur = l1;
        }
        Piece(cur, a1, 0, height(cur));
        // log corner ends
        if (b.Wall is WallStyle.Log or WallStyle.Cedar && alongX && !b.Ruined)
            for (int k = -1; k <= 1; k += 2)
                s.Vis(T, new Vector3(k * (b.W / 2 + 0.08f), y0 + H / 2, pos), new Vector3(0.2f, H, t + 0.12f), wc.Darkened(0.05f));
    }

    static void Roof(Site s, Transform3D T, BSpec b, float top, Color roofc, Color wc, Rng r, ref BRef br)
    {
        float over = 0.45f;
        if (b.Roof == RoofStyle.Flat)
        {
            s.Solid(T, new Vector3(0, top + 0.12f, 0), new Vector3(b.W + 0.2f, 0.25f, b.D + 0.2f), Pal.ConcreteDark);
            s.Vis(T, new Vector3(0, top + 0.4f, b.D / 2 + 0.05f), new Vector3(b.W + 0.2f, 0.35f, 0.12f), Pal.ConcreteDark);
            s.Vis(T, new Vector3(0, top + 0.4f, -b.D / 2 - 0.05f), new Vector3(b.W + 0.2f, 0.35f, 0.12f), Pal.ConcreteDark);
            br.Top = top + 0.5f;
            if (b.Chimney) Chimney(s, T, new Vector3(b.W * 0.3f, top, -b.D * 0.2f), 1.2f);
            return;
        }
        if (b.Roof == RoofStyle.Shed)
        {
            float rise = b.D * 0.25f;
            float ang = MathF.Atan2(rise, b.D);
            float len = MathF.Sqrt(b.D * b.D + rise * rise) + over * 2;
            var rt = T * new Transform3D(new Basis(Vector3.Right, -ang), new Vector3(0, top + rise / 2 + 0.05f, 0));
            s.Vis(rt, Vector3.Zero, new Vector3(b.W + over * 2, 0.08f, len), roofc);
            // side gables (triangles)
            var k = s.Main; var o = k.Xf; k.Xf = T;
            for (int side = -1; side <= 1; side += 2)
            {
                float xx = side * b.W / 2;
                var a = new Vector3(xx, top, b.D / 2); var c = new Vector3(xx, top, -b.D / 2); var d = new Vector3(xx, top + rise, -b.D / 2);
                k.Tri(a, d, c, wc); k.Tri(a, c, d, wc);
            }
            k.Xf = o;
            br.Top = top + rise;
            if (b.Chimney) Chimney(s, T, new Vector3(b.W * 0.25f, top, -b.D * 0.15f), rise + 0.9f);
            return;
        }
        // gable: ridge along the longer side
        bool ridgeX = b.W >= b.D;
        float span = ridgeX ? b.D : b.W, len2 = ridgeX ? b.W : b.D;
        float half = span / 2 + over;
        float riseG = half * b.Pitch;
        float slope = MathF.Sqrt(half * half + riseG * riseG);
        float ang2 = MathF.Atan2(riseG, half);
        int strips = Math.Max(3, (int)(len2 / 1.1f));
        float sl = (len2 + over * 2) / strips;
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < strips; i++)
            {
                if (b.Derelict && r.Chance(0.12f)) continue;
                float along = -len2 / 2 - over + sl * (i + 0.5f);
                float cy = top + riseG / 2 - 0.02f;
                float cs = side * half / 2;
                Transform3D st;
                if (ridgeX) st = T * new Transform3D(new Basis(Vector3.Right, side * ang2), new Vector3(along, cy, cs));
                else st = T * new Transform3D(new Basis(Vector3.Forward, side * ang2), new Vector3(cs, cy, along));
                var c = i % 2 == 0 ? roofc : roofc.Darkened(0.06f);
                s.Vis(st, Vector3.Zero, ridgeX ? new Vector3(sl + 0.01f, 0.08f, slope) : new Vector3(slope, 0.08f, sl + 0.01f), c);
            }
        }
        // ridge cap
        s.Vis(T, new Vector3(0, top + riseG + 0.02f, 0), ridgeX ? new Vector3(len2 + over * 2, 0.12f, 0.25f) : new Vector3(0.25f, 0.12f, len2 + over * 2), roofc.Darkened(0.15f));
        // gable ends (double-sided triangles)
        {
            var k = s.Main; var o = k.Xf; k.Xf = T;
            float rr = riseG * (span / 2) / half;
            for (int side = -1; side <= 1; side += 2)
            {
                if (ridgeX)
                {
                    float xx = side * (b.W / 2);
                    var a = new Vector3(xx, top, -b.D / 2); var c = new Vector3(xx, top, b.D / 2); var p = new Vector3(xx, top + rr, 0);
                    k.Tri(a, c, p, wc); k.Tri(a, p, c, wc);
                }
                else
                {
                    float zz = side * (b.D / 2);
                    var a = new Vector3(-b.W / 2, top, zz); var c = new Vector3(b.W / 2, top, zz); var p = new Vector3(0, top + rr, zz);
                    k.Tri(a, c, p, wc); k.Tri(a, p, c, wc);
                }
            }
            k.Xf = o;
        }
        // eaves beam so the walls look finished
        br.Top = top + riseG;
        if (b.Chimney) Chimney(s, T, new Vector3(ridgeX ? b.W * 0.22f : 0.3f, top, ridgeX ? -0.35f : -b.D * 0.2f), riseG + 0.6f);
    }

    public static void Chimney(Site s, Transform3D T, Vector3 at, float above)
    {
        float h = above + 0.4f;
        s.Vis(T, at + new Vector3(0, h / 2, 0), new Vector3(0.5f, h, 0.5f), Pal.Brick.Darkened(0.1f));
        s.Vis(T, at + new Vector3(0, h + 0.05f, 0), new Vector3(0.62f, 0.1f, 0.62f), Pal.ConcreteDark);
        s.Marker("Chimney", T, at + new Vector3(0, h + 0.15f, 0), "chimney");
    }

    /// <summary>Steps leading down from a doorway threshold (local point on the wall line) to the ground.</summary>
    public static void Steps(Site s, Transform3D T, Vector3 at, float rise, float width)
    {
        if (rise < 0.1f) return;
        int n = Math.Max(1, (int)MathF.Ceiling(rise / 0.19f));
        float sh = rise / n;
        for (int i = 0; i < n; i++)
        {
            float topY = -sh * (i + 1) + sh; // top of step i
            float h = rise - sh * i + 0.3f;
            s.Solid(T, new Vector3(at.X, topY - h / 2 - 0.0f - sh * 0 , at.Z + 0.15f + 0.3f * i + 0.15f), new Vector3(width, h, 0.3f), Pal.Vary(Pal.Wood, s.R).Darkened(0.15f));
        }
    }

    static readonly Dictionary<string, ArrayMesh> _doorMeshes = new();
    /// <summary>A hinged door: the Interactable is the hinge pivot; rotate it around Y to open.</summary>
    public static Interactable Door(Site s, Transform3D T, Vector3 hinge, float w, float h, Color col, float open = 0, bool flip = false)
    {
        string key = $"{w:F2}_{h:F2}_{col.ToHtml()}";
        if (!_doorMeshes.TryGetValue(key, out var mesh))
        {
            var k = new MeshKit();
            k.Box(new Vector3(w / 2, h / 2, 0), new Vector3(w, h, 0.06f), col, true, true);
            k.Box(new Vector3(w / 2, h * 0.72f, 0), new Vector3(w * 0.8f, 0.06f, 0.08f), col.Darkened(0.12f));
            k.Box(new Vector3(w / 2, h * 0.28f, 0), new Vector3(w * 0.8f, 0.06f, 0.08f), col.Darkened(0.12f));
            k.Box(new Vector3(w - 0.12f, 1.0f, 0.06f), new Vector3(0.04f, 0.14f, 0.05f), Pal.Black);
            k.Box(new Vector3(w - 0.12f, 1.0f, -0.06f), new Vector3(0.04f, 0.14f, 0.05f), Pal.Black);
            mesh = k.ToMesh(null, SMat.Main);
            _doorMeshes[key] = mesh;
        }
        var it = new Interactable { Kind = "door", Prompt = "Open door", Name = "Door", CollisionLayer = Interactable.Layer | 1, Position = hinge };
        if (flip) it.Rotation = new Vector3(0, MathF.PI, 0);
        it.Data["open"] = open > 0.01f;
        it.AddChild(new MeshInstance3D { Mesh = mesh });
        it.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(w, h, 0.08f) }, Position = new Vector3(w / 2, h / 2, 0) });
        if (open > 0) it.Rotation += new Vector3(0, open, 0);
        s.Add(it, T);
        return it;
    }
}

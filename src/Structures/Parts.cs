using System;
using Godot;

namespace NF;

/// <summary>Reusable outdoor pieces: towers with walkable stairs, fences, wells, barrels, rocks, property slots.</summary>
public static class Parts
{
    public static Transform3D At(Vector3 p, float yaw = 0) => new(new Basis(Vector3.Up, yaw), p);
    /// <summary>Site-local transform standing on the ground at (x,z).</summary>
    public static Transform3D OnGround(Site s, float x, float z, float yaw = 0, float sink = 0) => At(new Vector3(x, s.Ground(x, z) - sink, z), yaw);

    public static void Barrel(Site s, Transform3D t, bool rusty = true)
    {
        var c = rusty ? Pal.Vary(Pal.Rust, s.R) : s.R.Pick(new[] { Pal.PaintBlue, Pal.PaintRed, Pal.PaintGreen });
        s.Cyl(t, Vector3.Zero, 0.9f, 0.3f, 0.3f, 8, c, true, true);
        s.Cyl(t, new Vector3(0, 0.3f, 0), 0.04f, 0.31f, 0.31f, 8, c.Darkened(0.2f), false, true);
    }

    public static void Well(Site s, Transform3D t, bool water = true)
    {
        for (int i = 0; i < 4; i++)
        {
            float a = i * MathF.PI / 2;
            s.Solid(t * At(Vector3.Zero, a), new Vector3(0, 0.4f, 0.55f), new Vector3(1.2f, 0.8f, 0.12f), Pal.LogDark);
        }
        for (int k = -1; k <= 1; k += 2) s.Vis(t, new Vector3(k * 0.6f, 1.2f, 0), new Vector3(0.1f, 1.6f, 0.1f), Pal.LogDark);
        s.Pipe(t, new Vector3(-0.65f, 1.6f, 0), new Vector3(0.65f, 1.6f, 0), 0.06f, Pal.Wood);
        var k2 = s.Main; var o = k2.Xf; k2.Xf = t; k2.GableRoof(new Vector3(0, 2.0f, 0), 1.3f, 1.0f, 0.45f, 0.15f, Pal.PlankDark, Pal.Plank); k2.Xf = o;
        s.Vis(t, new Vector3(0, 0.75f, 0), new Vector3(0.2f, 0.25f, 0.2f), Pal.Metal);
        if (water) s.Interact("water", "Draw water", t, new Vector3(0, 0.6f, 0), new Vector3(1.3f, 1.2f, 1.3f));
    }

    public static void Outhouse(Site s, Transform3D t)
    {
        var c = Pal.Vary(Pal.Plank, s.R);
        s.Solid(t, new Vector3(0, 1.0f, -0.6f), new Vector3(1.2f, 2f, 0.08f), c);
        s.Solid(t, new Vector3(-0.6f, 1.0f, 0), new Vector3(0.08f, 2f, 1.2f), c);
        s.Solid(t, new Vector3(0.6f, 1.0f, 0), new Vector3(0.08f, 2f, 1.2f), c);
        s.Solid(t, new Vector3(0, 1.0f, 0.6f), new Vector3(1.2f, 2f, 0.08f), c.Darkened(0.08f));
        s.Vis(t, new Vector3(0, 1.7f, 0.65f), new Vector3(0.12f, 0.2f, 0.02f), Pal.Black); // the heart cut-out (well, a square)
        s.VisB(t, new Vector3(0, 2.15f, 0), new Vector3(1.5f, 0.06f, 1.5f), new Basis(Vector3.Right, 0.2f), Pal.RoofTar);
    }

    public static void FenceLine(Site s, Vector3 a, Vector3 b, Color c, bool broken = false, bool solid = true, float h = 1.2f)
    {
        float len = new Vector2(b.X - a.X, b.Z - a.Z).Length();
        int n = Math.Max(1, (int)(len / 2.5f));
        float yaw = MathF.Atan2(b.X - a.X, b.Z - a.Z);
        for (int i = 0; i <= n; i++)
        {
            float t = i / (float)n;
            float x = a.X + (b.X - a.X) * t, z = a.Z + (b.Z - a.Z) * t;
            if (broken && s.R.Chance(0.25f)) continue;
            s.Vis(OnGround(s, x, z), new Vector3(0, h / 2, 0), new Vector3(0.12f, h, 0.12f), c.Darkened(0.1f));
        }
        for (int i = 0; i < n; i++)
        {
            if (broken && s.R.Chance(0.3f)) continue;
            float t0 = i / (float)n, t1 = (i + 1f) / n;
            var p0 = new Vector3(a.X + (b.X - a.X) * t0, 0, a.Z + (b.Z - a.Z) * t0);
            var p1 = new Vector3(a.X + (b.X - a.X) * t1, 0, a.Z + (b.Z - a.Z) * t1);
            p0.Y = s.Ground(p0.X, p0.Z); p1.Y = s.Ground(p1.X, p1.Z);
            var mid = (p0 + p1) / 2;
            float seg = (p1 - p0).Length();
            float pitch = MathF.Atan2(p1.Y - p0.Y, new Vector2(p1.X - p0.X, p1.Z - p0.Z).Length());
            var tt = At(mid, yaw) * new Transform3D(new Basis(Vector3.Right, -pitch), Vector3.Zero);
            s.Vis(tt, new Vector3(0, h * 0.4f, 0), new Vector3(0.05f, 0.08f, seg), c);
            s.Vis(tt, new Vector3(0, h * 0.8f, 0), new Vector3(0.05f, 0.08f, seg), c);
            if (solid) s.ColBox(tt, new Vector3(0, h / 2, 0), new Vector3(0.1f, h, seg));
        }
    }
    public static void FenceRect(Site s, float cx, float cz, float w, float d, Color c, bool broken = false, float gapSide = 1)
    {
        var a = new Vector3(cx - w / 2, 0, cz - d / 2); var b = new Vector3(cx + w / 2, 0, cz - d / 2);
        var cc = new Vector3(cx + w / 2, 0, cz + d / 2); var dd = new Vector3(cx - w / 2, 0, cz + d / 2);
        FenceLine(s, a, b, c, broken); FenceLine(s, b, cc, c, broken); FenceLine(s, dd, a, c, broken);
        // front with a gate gap
        var g0 = new Vector3(cx - 1.6f, 0, cz + d / 2); var g1 = new Vector3(cx + 1.6f, 0, cz + d / 2);
        FenceLine(s, cc, g1, c, broken); FenceLine(s, g0, dd, c, broken);
    }

    public static void Rocks(Site s, Transform3D t, int n, float spread, float size, uint seed, bool solid = true)
    {
        var r = new Rng(seed);
        for (int i = 0; i < n; i++)
        {
            var p = new Vector3(r.Range(-spread, spread), 0, r.Range(-spread, spread));
            float sz = size * r.Range(0.5f, 1.2f);
            s.Blob(t, p + new Vector3(0, sz * 0.3f, 0), new Vector3(sz, sz * 0.7f, sz * 0.9f), Pal.Vary(Pal.Stone, r), (uint)(seed + i), solid);
        }
    }

    public static void Woodpile(Site s, Transform3D t) => Props.Draw(s, "firewood_pile", t);

    /// <summary>Flight of solid steps rising along local +Z from (0,0,0) by `rise` metres.</summary>
    public static void Stair(Site s, Transform3D t, float rise, float width, Color c, float stepRise = 0.2f, float run = 0.27f)
    {
        int n = Math.Max(1, (int)MathF.Ceiling(rise / stepRise));
        float sr = rise / n;
        for (int k = 0; k < n; k++)
        {
            float top = (k + 1) * sr;
            s.Solid(t, new Vector3(0, top - 0.08f, (k + 0.5f) * run), new Vector3(width, 0.16f, run + 0.02f), c);
        }
        // stringers
        float len = n * run;
        float ang = MathF.Atan2(rise, len);
        for (int k = -1; k <= 1; k += 2)
            s.VisB(t, new Vector3(k * (width / 2 + 0.04f), rise / 2 - 0.1f, len / 2), new Vector3(0.06f, 0.2f, MathF.Sqrt(len * len + rise * rise)), new Basis(Vector3.Right, -ang), c.Darkened(0.2f));
    }

    /// <summary>
    /// Square tower of height H with switchback stairs inside the leg frame and a railed platform on top.
    /// cab: glazed lookout cabin on the platform (firewatch). Returns platform transform (top centre).
    /// </summary>
    public static Transform3D Tower(Site s, Transform3D t, float H, float size, bool cab, Color wood, bool metal = false)
    {
        float hs = size / 2;
        // legs (splayed slightly) and braces
        for (int i = 0; i < 4; i++)
        {
            float sx = i % 2 == 0 ? -1 : 1, sz = i / 2 == 0 ? -1 : 1;
            var bot = new Vector3(sx * (hs + H * 0.06f), 0, sz * (hs + H * 0.06f));
            var top = new Vector3(sx * hs, H + 1.1f, sz * hs);
            s.Pipe(t, bot - new Vector3(0, 0.8f, 0), top, 0.12f, wood, 6, metal);
            s.ColBox(t, (bot + top) / 2, new Vector3(0.25f, H + 1.1f, 0.25f));
        }
        int levels = Math.Max(1, (int)(H / 3.2f));
        for (int l = 1; l <= levels; l++)
        {
            float y = H * l / (levels + 0.5f);
            float e = hs + H * 0.06f * (1 - y / H);
            for (int k = 0; k < 4; k++)
            {
                var a = new Vector3(k == 0 || k == 3 ? -e : e, y, k < 2 ? -e : e);
                var b = new Vector3(k == 0 || k == 1 ? e : -e, y + 1.2f, k == 0 || k == 3 ? (k == 0 ? -e : e) : (k == 1 ? e : -e));
                b = new Vector3(k switch { 0 => e, 1 => e, 2 => -e, _ => -e }, y + 1.4f, k switch { 0 => -e, 1 => e, 2 => e, _ => -e });
                s.Pipe(t, a, b, 0.05f, wood.Darkened(0.1f), 4, metal);
            }
        }
        // switchback stairs: flights along X in two lanes (z = -lane / +lane), landings at the ends
        float inner = size - 0.2f;
        float lane = inner / 4;
        float L = MathF.Max(1.0f, inner - 1.9f);
        int nf = Math.Max(1, (int)MathF.Ceiling(H / (L / 0.27f * 0.2f)));
        float fr = H / nf;
        var c = wood.Lightened(0.05f);
        for (int f = 0; f < nf; f++)
        {
            int dir = f % 2 == 0 ? 1 : -1;
            float z = f % 2 == 0 ? -lane : lane;
            float x0 = -dir * L / 2;
            var ft = t * new Transform3D(new Basis(Vector3.Up, dir * MathF.PI / 2), new Vector3(x0, f * fr, z));
            int n = Math.Max(1, (int)MathF.Ceiling(fr / 0.21f));
            float run = L / n;
            Stair(s, ft, fr, lane * 2 - 0.1f, c, fr / n, run);
            // landing at the far end (spans both lanes), except at the top where the platform takes over
            if (f < nf - 1) s.Solid(t, new Vector3(dir * (L / 2 + 0.45f), (f + 1) * fr - 0.08f, 0), new Vector3(0.9f, 0.16f, inner), c);
        }
        // top platform with an opening over the last flight
        int ld = (nf - 1) % 2 == 0 ? 1 : -1; float lz = (nf - 1) % 2 == 0 ? -lane : lane;
        var plat = t * At(new Vector3(0, H, 0));
        float ps = size + 0.6f;
        s.Solid(plat, new Vector3(0, -0.08f, -lz), new Vector3(ps, 0.16f, ps / 2 - 0.0f + (ps / 2 - lane * 2) * 0 ), wood);
        s.Solid(plat, new Vector3(ld * (L / 2 + (ps / 2 - L / 2) / 2), -0.08f, lz), new Vector3(ps / 2 - L / 2, 0.16f, ps / 2), wood);
        s.Solid(plat, new Vector3(-ld * (L / 2 + (ps / 2 - L / 2) / 2), -0.08f, lz), new Vector3(ps / 2 - L / 2, 0.16f, ps / 2), wood);
        // railings
        float rh = 1.05f;
        for (int k = 0; k < 4; k++)
        {
            float a = k * MathF.PI / 2;
            var rt = plat * At(Vector3.Zero, a);
            s.Solid(rt, new Vector3(0, rh, ps / 2), new Vector3(ps, 0.07f, 0.07f), wood);
            s.Vis(rt, new Vector3(0, rh / 2, ps / 2), new Vector3(ps, 0.05f, 0.05f), wood);
            s.ColBox(rt, new Vector3(0, rh / 2, ps / 2), new Vector3(ps, rh, 0.08f));
        }
        if (cab)
        {
            // glazed cabin: low wall, glass band, pyramid roof
            float cs = ps - 0.1f;
            for (int k = 0; k < 4; k++)
            {
                var rt = plat * At(Vector3.Zero, k * MathF.PI / 2);
                s.Vis(rt, new Vector3(0, 0.5f, cs / 2), new Vector3(cs, 1.0f, 0.1f), wood.Darkened(0.05f));
                var g = s.GlassDark; var o = g.Xf; g.Xf = rt; g.Box(new Vector3(0, 1.6f, cs / 2), new Vector3(cs - 0.2f, 1.1f, 0.04f), Pal.Glass); g.Xf = o;
                s.Vis(rt, new Vector3(cs / 2, 1.6f, cs / 2), new Vector3(0.1f, 1.2f, 0.1f), wood);
            }
            var k2 = s.Main; var o2 = k2.Xf; k2.Xf = plat;
            var top = new Vector3(0, 3.4f, 0); float rr = cs / 2 + 0.4f;
            var p0 = new Vector3(-rr, 2.2f, -rr); var p1 = new Vector3(rr, 2.2f, -rr); var p2 = new Vector3(rr, 2.2f, rr); var p3 = new Vector3(-rr, 2.2f, rr);
            k2.Tri(p3, p2, top, Pal.RoofRust); k2.Tri(p2, p1, top, Pal.RoofRust.Darkened(0.05f)); k2.Tri(p1, p0, top, Pal.RoofRust.Darkened(0.1f)); k2.Tri(p0, p3, top, Pal.RoofRust.Darkened(0.05f));
            k2.Tri(p2, p3, top, Pal.RoofRust.Darkened(0.4f)); k2.Tri(p1, p2, top, Pal.RoofRust.Darkened(0.4f)); k2.Tri(p0, p1, top, Pal.RoofRust.Darkened(0.4f)); k2.Tri(p3, p0, top, Pal.RoofRust.Darkened(0.4f));
            k2.Xf = o2;
            s.Vis(plat, new Vector3(0, 2.15f, 0), new Vector3(cs, 0.1f, cs), wood.Darkened(0.2f));
        }
        return plat;
    }

    /// <summary>Raised hunting stand: legs, steep stair, railed seat platform (optional roof).</summary>
    public static void HuntingStand(Site s, Transform3D t, float h, bool roof)
    {
        var w = Pal.Vary(Pal.Wood, s.R).Darkened(0.15f);
        float ps = 1.6f;
        for (int i = 0; i < 4; i++)
        {
            float sx = i % 2 == 0 ? -1 : 1, sz = i / 2 == 0 ? -1 : 1;
            s.Pipe(t, new Vector3(sx * (ps / 2 + 0.25f), -0.5f, sz * (ps / 2 + 0.25f)), new Vector3(sx * ps / 2, h + 1.1f, sz * ps / 2), 0.08f, w);
            s.ColBox(t, new Vector3(sx * ps / 2, h / 2, sz * ps / 2), new Vector3(0.18f, h, 0.18f));
        }
        s.Solid(t, new Vector3(0, h - 0.08f, -0.2f), new Vector3(ps + 0.1f, 0.16f, ps - 0.4f), w);
        s.Solid(t, new Vector3(-0.45f, h - 0.08f, ps / 2 - 0.2f), new Vector3(0.7f, 0.16f, 0.4f), w);
        s.Solid(t, new Vector3(0.45f, h - 0.08f, ps / 2 - 0.2f), new Vector3(0.7f, 0.16f, 0.4f), w);
        // rails on three sides (front +Z is where you shoot from, back -Z has the stair? no: stair comes up at the back)
        for (int k = 0; k < 3; k++)
        {
            var rt = t * At(new Vector3(0, h, 0), k * MathF.PI / 2 + MathF.PI / 2 * 0);
            if (k == 0) rt = t * At(new Vector3(0, h, 0), 0);
            else if (k == 1) rt = t * At(new Vector3(0, h, 0), MathF.PI / 2);
            else rt = t * At(new Vector3(0, h, 0), -MathF.PI / 2);
            s.Vis(rt, new Vector3(0, 0.75f, ps / 2), new Vector3(ps, 0.08f, 0.08f), w);
            s.Vis(rt, new Vector3(0, 0.4f, ps / 2), new Vector3(ps, 0.5f, 0.04f), w.Darkened(0.1f));
            s.ColBox(rt, new Vector3(0, 0.45f, ps / 2), new Vector3(ps, 0.9f, 0.1f));
        }
        s.Vis(t, new Vector3(0, h + 0.45f, -ps / 2 + 0.25f), new Vector3(0.9f, 0.06f, 0.35f), w); // seat
        // steep stair from the back
        var st = t * new Transform3D(new Basis(Vector3.Up, MathF.PI), new Vector3(0, 0, -ps / 2 - h * 0.62f));
        st = t * new Transform3D(Basis.Identity, new Vector3(0, 0, -ps / 2 - h * 0.62f - 0.1f));
        Stair(s, st, h, 0.7f, w, 0.26f, h * 0.62f / MathF.Ceiling(h / 0.26f));
        if (roof)
        {
            s.VisB(t, new Vector3(0, h + 2.1f, 0), new Vector3(ps + 0.6f, 0.06f, ps + 0.6f), new Basis(Vector3.Right, -0.18f), Pal.RoofTar);
        }
    }

    /// <summary>Marks a building as a purchasable / claimable property and lays out home-upgrade slots.</summary>
    public static void Property(Site s, BRef b, string id, string prompt)
    {
        var T = b.T; float hw = b.HalfW, hd = b.HalfD;
        var it = s.Interact("property", prompt, T, new Vector3(b.S.DoorX + b.S.DoorW / 2 + 0.6f, 1.2f, b.S.D / 2 + 0.3f), new Vector3(0.8f, 1.0f, 0.4f));
        it.Data["id"] = id;
        // a little sign by the door
        s.Vis(T, new Vector3(b.S.DoorX + b.S.DoorW / 2 + 0.6f, 1.4f, b.S.D / 2 + 0.05f), new Vector3(0.5f, 0.35f, 0.03f), Pal.Trim);
        Marker3D Slot(string n, Vector3 p, float yaw) { var m = s.Marker("home_slot_" + n, T * At(p, yaw), Vector3.Zero); return m; }
        Slot("stove", new Vector3(-hw + 0.45f, 0, -hd + 0.45f), 0);
        Slot("fireplace", new Vector3(hw - 0.4f, 0, -0.2f), -MathF.PI / 2);
        Slot("bed", new Vector3(hw - 0.55f, 0, -hd + 1.05f), 0);
        Slot("shelves", new Vector3(0, 0, -hd + 0.28f), 0);
        Slot("weapon_rack", new Vector3(-hw + 0.2f, 0.6f, 0.2f), MathF.PI / 2);
        Slot("workbench", new Vector3(-hw + 0.45f, 0, MathF.Min(1.4f, hd - 0.8f)), MathF.PI / 2);
        Slot("trophy_wall", new Vector3(0, 0.2f, -hd + 0.06f), 0);
        Slot("lights", new Vector3(0, b.S.H - 0.3f, 0), 0);
        Slot("radio", new Vector3(hw - 0.6f, 0, MathF.Min(1.3f, hd - 0.6f)), -MathF.PI / 2);
        Slot("storage", new Vector3(hw - 0.5f, 0, hd - 0.5f), MathF.PI);
        // outside
        float ox = b.S.W / 2 + 2.0f;
        Slot("generator", new Vector3(ox, 0, -1.0f), -MathF.PI / 2);
        Slot("water", new Vector3(-ox - 0.5f, 0, -1.5f), MathF.PI / 2);
        Slot("smokehouse", new Vector3(-ox - 1.5f, 0, -b.S.D / 2 - 3.0f), 0);
        Slot("kennel", new Vector3(ox, 0, b.S.D / 2 + 1.5f), -MathF.PI / 2);
        Slot("garage", new Vector3(ox + 4.5f, 0, -b.S.D / 2 - 1.5f), 0);
        // outdoor slots must sit on the ground
        foreach (var n in new[] { "generator", "water", "smokehouse", "kennel", "garage" })
        {
            var m = s.GetNode<Marker3D>("home_slot_" + n);   // (also while the house is built on its own for BadWORLD)
            var p = m.Position; p.Y = s.Ground(p.X, p.Z); m.Position = p;
        }
    }

    /// <summary>Wooden pier from a shore point out along local +Z (t) for `len` metres at deck height `deck` (site-local y).</summary>
    public static void Pier(Site s, Transform3D t, float len, float deckY, float width = 1.8f)
    {
        var w = Pal.Vary(Pal.Wood, s.R).Darkened(0.2f);
        var o = t.Origin;
        var basis = t.Basis;
        var tt = new Transform3D(basis, new Vector3(o.X, deckY, o.Z));
        s.Solid(tt, new Vector3(0, -0.08f, len / 2), new Vector3(width, 0.16f, len), w);
        for (float z = 0.5f; z < len; z += 2.2f)
            for (int k = -1; k <= 1; k += 2)
            {
                var wp = tt * new Vector3(k * (width / 2 - 0.1f), 0, z);
                float g = s.Ground(wp.X, wp.Z);
                float h = deckY - g + 1.2f;
                s.Vis(tt, new Vector3(k * (width / 2 - 0.1f), -h / 2, z), new Vector3(0.16f, h, 0.16f), w.Darkened(0.2f));
            }
        for (float z = 0; z < len; z += 0.5f) s.Vis(tt, new Vector3(0, 0.005f, z), new Vector3(width, 0.01f, 0.03f), w.Darkened(0.25f));
    }

    /// <summary>Shipping container (optionally enterable from the -Z end... front +Z open).</summary>
    public static void ShipContainer(Site s, Transform3D t, Color c, bool open)
    {
        float L = 6f, W = 2.4f, H = 2.5f;
        s.Solid(t, new Vector3(0, H - 0.05f, 0), new Vector3(W, 0.1f, L), c);
        s.Solid(t, new Vector3(0, 0.05f, 0), new Vector3(W, 0.1f, L), c.Darkened(0.2f));
        s.Solid(t, new Vector3(-W / 2, H / 2, 0), new Vector3(0.08f, H, L), c);
        s.Solid(t, new Vector3(W / 2, H / 2, 0), new Vector3(0.08f, H, L), c);
        s.Solid(t, new Vector3(0, H / 2, -L / 2), new Vector3(W, H, 0.08f), c.Darkened(0.05f));
        for (float z = -L / 2 + 0.3f; z < L / 2; z += 0.6f) for (int k = -1; k <= 1; k += 2) s.Vis(t, new Vector3(k * (W / 2 + 0.03f), H / 2, z), new Vector3(0.04f, H - 0.2f, 0.18f), c.Darkened(0.12f));
        if (!open) s.Solid(t, new Vector3(0, H / 2, L / 2), new Vector3(W, H, 0.08f), c.Darkened(0.1f));
        else
        {
            s.VisB(t, new Vector3(-W / 2 - 0.5f, H / 2, L / 2 + 0.5f), new Vector3(1.15f, H, 0.06f), new Basis(Vector3.Up, -1.2f), c.Darkened(0.1f));
            s.VisB(t, new Vector3(W / 2 + 0.5f, H / 2, L / 2 + 0.5f), new Vector3(1.15f, H, 0.06f), new Basis(Vector3.Up, 1.2f), c.Darkened(0.1f));
        }
    }

    public static void Sandbags(Site s, Transform3D t, float len, int rows = 3)
    {
        var c = Pal.Sand;
        for (int r = 0; r < rows; r++)
            for (float x = -len / 2 + 0.3f + (r % 2) * 0.25f; x < len / 2 - 0.2f; x += 0.55f)
                s.Blob(t, new Vector3(x, 0.15f + r * 0.24f, 0), new Vector3(0.3f, 0.14f, 0.22f), Pal.Vary(c, s.R, 0.05f), (uint)(x * 10 + r), false);
        s.ColBox(t, new Vector3(0, rows * 0.12f, 0), new Vector3(len, rows * 0.25f, 0.5f));
    }

    public static void Tarp(Site s, Transform3D t, float w, float d, float h, Color c)
    {
        for (int i = 0; i < 4; i++) s.Pipe(t, new Vector3((i % 2 * 2 - 1) * w / 2, 0, (i / 2 * 2 - 1) * d / 2), new Vector3((i % 2 * 2 - 1) * w / 2, h - (i / 2) * 0.5f, (i / 2 * 2 - 1) * d / 2), 0.04f, Pal.LogDark);
        float ang = MathF.Atan2(0.5f, d);
        s.VisB(t, new Vector3(0, h - 0.25f, 0), new Vector3(w + 0.3f, 0.03f, d + 0.3f), new Basis(Vector3.Right, ang), c);
        s.VisB(t, new Vector3(0, h - 0.27f, 0), new Vector3(w + 0.3f, 0.03f, d + 0.3f), new Basis(Vector3.Right, ang), c.Darkened(0.3f));
    }

    public static void Clutter(Site s, float cx, float cz, float r, int n, bool industrial)
    {
        for (int i = 0; i < n; i++)
        {
            float a = s.R.Range(0, MathF.Tau), d = s.R.Range(0, r);
            float x = cx + MathF.Cos(a) * d, z = cz + MathF.Sin(a) * d;
            if (!s.Free(x, z, 0.8f)) continue;
            var t = OnGround(s, x, z, s.R.Range(0, MathF.Tau));
            int k = s.R.Int(industrial ? 5 : 4);
            if (industrial) { if (k == 0) Barrel(s, t); else if (k == 1) Barrel(s, t, false); else if (k == 2) Furn.Crate(s, t, null); else if (k == 3) s.Vis(t, new Vector3(0, 0.1f, 0), new Vector3(1.5f, 0.2f, 0.9f), Pal.Rust); else Rocks(s, t, 2, 0.6f, 0.4f, (uint)i); }
            else { if (k == 0) Woodpile(s, t); else if (k == 1) Barrel(s, t); else if (k == 2) Furn.Crate(s, t, null); else s.Vis(t, new Vector3(0, 0.25f, 0), new Vector3(0.5f, 0.5f, 0.5f), Pal.Vary(Pal.Wood, s.R)); }
        }
    }
}

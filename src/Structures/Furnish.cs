using System;
using Godot;

namespace NF;

/// <summary>Furniture and interior fit-outs. Positions are in building-local coordinates (BRef.T).</summary>
public static class Furn
{
    static Transform3D At(BRef b, Vector3 p, float yaw = 0) => b.T * new Transform3D(new Basis(Vector3.Up, yaw), p);

    public static void Table(Site s, Transform3D t, float w = 1.4f, float d = 0.8f, Color? c = null)
    {
        var col = c ?? Pal.Vary(Pal.Wood, s.R);
        s.Solid(t, new Vector3(0, 0.74f, 0), new Vector3(w, 0.06f, d), col);
        for (int i = 0; i < 4; i++) s.Solid(t, new Vector3((i % 2 * 2 - 1) * (w / 2 - 0.07f), 0.36f, (i / 2 * 2 - 1) * (d / 2 - 0.07f)), new Vector3(0.07f, 0.72f, 0.07f), col.Darkened(0.15f));
    }
    public static void Chair(Site s, Transform3D t)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.1f);
        s.Vis(t, new Vector3(0, 0.45f, 0), new Vector3(0.45f, 0.05f, 0.45f), col);
        s.Vis(t, new Vector3(0, 0.8f, -0.2f), new Vector3(0.45f, 0.65f, 0.05f), col);
        for (int i = 0; i < 4; i++) s.Vis(t, new Vector3((i % 2 * 2 - 1) * 0.19f, 0.22f, (i / 2 * 2 - 1) * 0.19f), new Vector3(0.05f, 0.45f, 0.05f), col.Darkened(0.2f));
        s.ColBox(t, new Vector3(0, 0.4f, 0), new Vector3(0.45f, 0.8f, 0.45f));
    }
    public static void Bench(Site s, Transform3D t, float len = 1.8f)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.15f);
        s.Solid(t, new Vector3(0, 0.44f, 0), new Vector3(len, 0.07f, 0.4f), col);
        s.Vis(t, new Vector3(-len / 2 + 0.15f, 0.21f, 0), new Vector3(0.08f, 0.42f, 0.35f), col.Darkened(0.2f));
        s.Vis(t, new Vector3(len / 2 - 0.15f, 0.21f, 0), new Vector3(0.08f, 0.42f, 0.35f), col.Darkened(0.2f));
    }
    /// <summary>Bed against a wall; head at -Z. Returns the Interactable.</summary>
    public static Interactable Bed(Site s, Transform3D t, int rent = 0, int settlement = -1, bool derelict = false)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.2f);
        s.Solid(t, new Vector3(0, 0.22f, 0), new Vector3(0.95f, 0.36f, 2.0f), col);
        s.Vis(t, new Vector3(0, 0.45f, 0.05f), new Vector3(0.88f, 0.14f, 1.9f), derelict ? Pal.Canvas.Darkened(0.3f) : Pal.Whitewash.Darkened(0.05f));
        s.Vis(t, new Vector3(0, 0.55f, -0.75f), new Vector3(0.6f, 0.12f, 0.35f), Pal.Trim);
        s.Vis(t, new Vector3(0, 0.54f, 0.35f), new Vector3(0.92f, 0.06f, 1.2f), derelict ? Pal.Canvas.Darkened(0.4f) : s.R.Pick(new[] { Pal.Cloth, Pal.PaintBlue, Pal.PaintGreen, Pal.Canvas }));
        s.Vis(t, new Vector3(0, 0.6f, -1.0f), new Vector3(0.95f, 0.8f, 0.06f), col);
        var it = s.Interact("bed", rent > 0 ? $"Rent a bed ({rent} ₽)" : "Sleep", t, new Vector3(0, 0.5f, 0), new Vector3(1f, 0.6f, 2f));
        if (rent > 0) { it.Data["rent"] = rent; it.Data["settlement"] = settlement; }
        return it;
    }
    public static Interactable Cupboard(Site s, Transform3D t, string loot, string title = "Cupboard", bool container = true)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.1f);
        s.Solid(t, new Vector3(0, 0.95f, 0), new Vector3(1.0f, 1.9f, 0.5f), col);
        s.Vis(t, new Vector3(-0.24f, 0.95f, 0.26f), new Vector3(0.46f, 1.8f, 0.03f), col.Lightened(0.05f));
        s.Vis(t, new Vector3(0.24f, 0.95f, 0.26f), new Vector3(0.46f, 1.8f, 0.03f), col.Lightened(0.05f));
        return container ? s.Container(t, new Vector3(0, 0.95f, 0.15f), new Vector3(1.0f, 1.9f, 0.6f), loot, title) : null;
    }
    public static Interactable Crate(Site s, Transform3D t, string loot, string title = "Crate", Color? c = null, float size = 0.8f)
    {
        var col = c ?? Pal.Vary(Pal.Wood, s.R).Darkened(0.1f);
        s.Solid(t, new Vector3(0, size * 0.32f, 0), new Vector3(size, size * 0.64f, size * 0.62f), col);
        s.Vis(t, new Vector3(0, size * 0.32f, 0), new Vector3(size + 0.02f, 0.06f, size * 0.62f + 0.02f), col.Darkened(0.2f));
        return loot == null ? null : s.Container(t, new Vector3(0, size * 0.32f, 0), new Vector3(size, size * 0.7f, size * 0.7f), loot, title);
    }
    public static Interactable AmmoBox(Site s, Transform3D t, string loot = "military")
    {
        s.Solid(t, new Vector3(0, 0.18f, 0), new Vector3(0.75f, 0.36f, 0.4f), Pal.PaintGreen.Darkened(0.3f));
        s.Vis(t, new Vector3(0, 0.37f, 0), new Vector3(0.6f, 0.03f, 0.08f), Pal.Black);
        return s.Container(t, new Vector3(0, 0.2f, 0), new Vector3(0.8f, 0.45f, 0.5f), loot, "Ammo crate");
    }
    public static Interactable Locker(Site s, Transform3D t, string loot, string title = "Locker")
    {
        s.Solid(t, new Vector3(0, 0.95f, 0), new Vector3(0.6f, 1.9f, 0.5f), Pal.Metal.Lerp(Pal.PaintGreen, 0.3f), true);
        s.Vis(t, new Vector3(0, 1.5f, 0.26f), new Vector3(0.4f, 0.04f, 0.02f), Pal.Black);
        return s.Container(t, new Vector3(0, 0.95f, 0.1f), new Vector3(0.6f, 1.9f, 0.6f), loot, title);
    }
    public static void Shelf(Site s, Transform3D t, float w = 1.6f, bool goods = true)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.1f);
        for (int i = 0; i < 4; i++) s.Vis(t, new Vector3(0, 0.15f + i * 0.55f, 0), new Vector3(w, 0.04f, 0.45f), col);
        s.Vis(t, new Vector3(-w / 2, 0.95f, 0), new Vector3(0.05f, 1.9f, 0.45f), col.Darkened(0.2f));
        s.Vis(t, new Vector3(w / 2, 0.95f, 0), new Vector3(0.05f, 1.9f, 0.45f), col.Darkened(0.2f));
        s.ColBox(t, new Vector3(0, 0.95f, 0), new Vector3(w, 1.9f, 0.45f));
        if (!goods) return;
        for (int i = 0; i < 3; i++)
            for (float x = -w / 2 + 0.2f; x < w / 2 - 0.1f; x += s.R.Range(0.18f, 0.35f))
            {
                float h = s.R.Range(0.12f, 0.35f);
                var c = s.R.Pick(new[] { Pal.PaintRed, Pal.PaintYellow, Pal.PaintBlue, Pal.Canvas, Pal.Trim, Pal.PaintGreen, Pal.Rust });
                s.Vis(t, new Vector3(x, 0.17f + i * 0.55f + h / 2, s.R.Range(-0.08f, 0.08f)), new Vector3(0.14f, h, 0.14f), c);
            }
    }
    public static Interactable Counter(Site s, Transform3D t, float w, int settlement, string svc, string label)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.12f);
        s.Solid(t, new Vector3(0, 0.5f, 0), new Vector3(w, 1.0f, 0.6f), col);
        s.Vis(t, new Vector3(0, 1.03f, 0), new Vector3(w + 0.08f, 0.06f, 0.7f), col.Lightened(0.08f));
        // scales / till / goods
        s.Vis(t, new Vector3(w * 0.3f, 1.13f, 0), new Vector3(0.35f, 0.15f, 0.3f), Pal.Metal);
        var it = s.Interact("shop", $"Trade ({label})", t, new Vector3(0, 1.0f, 0.2f), new Vector3(w, 1.2f, 0.9f));
        it.Data["settlement"] = settlement; it.Data["service"] = svc;
        s.Spawn("trader", t, new Vector3(0, 0, -0.85f), svc);
        return it;
    }
    /// <summary>Russian brick oven / iron stove with a fire interactable and chimney pipe.</summary>
    public static Interactable Stove(Site s, BRef b, Vector3 p, float yaw, string id, bool russian, bool derelict = false)
    {
        var t = At(b, p, yaw);
        Interactable it;
        if (russian)
        {
            s.Solid(t, new Vector3(0, 0.8f, 0), new Vector3(1.5f, 1.6f, 1.3f), derelict ? Pal.Whitewash.Darkened(0.35f) : Pal.Whitewash);
            s.Vis(t, new Vector3(0, 1.75f, -0.2f), new Vector3(0.9f, 0.3f, 0.8f), Pal.Whitewash.Darkened(0.08f));
            s.Vis(t, new Vector3(0, 0.75f, 0.66f), new Vector3(0.5f, 0.4f, 0.03f), Pal.Black);
            it = s.Interact("fire", derelict ? "Light the stove" : "Use stove", t, new Vector3(0, 0.8f, 0.6f), new Vector3(1.5f, 1.2f, 0.4f));
            it.AddChild(new Marker3D { Name = "fire", Position = new Vector3(0, -0.05f, 0) });
        }
        else
        {
            s.Solid(t, new Vector3(0, 0.4f, 0), new Vector3(0.6f, 0.75f, 0.5f), Pal.Black.Lightened(0.08f), true);
            s.Vis(t, new Vector3(0, 0.3f, 0.26f), new Vector3(0.3f, 0.25f, 0.02f), Pal.Rust.Darkened(0.3f));
            it = s.Interact("fire", derelict ? "Light the stove" : "Use stove", t, new Vector3(0, 0.45f, 0.15f), new Vector3(0.7f, 0.9f, 0.6f));
            var m = new Marker3D { Name = "fire", Position = new Vector3(0, -0.15f, 0) };
            it.AddChild(m);
        }
        if (it.GetNodeOrNull("fire") == null) it.AddChild(new Marker3D { Name = "fire", Position = Vector3.Zero });
        it.Data["id"] = id;
        // pipe to the roof
        if (!russian) s.Cyl(t, new Vector3(0, 0.78f, -0.1f), MathF.Max(0.5f, b.Top - 0.78f + 0.6f), 0.08f, 0.08f, 6, Pal.Black, false, true);
        var top = b.T.AffineInverse() * (t * new Vector3(0, 0, -0.1f));
        if (!russian)
        {
            var mk = s.Marker("Chimney", b.T, new Vector3(top.X, b.Top + 0.7f, top.Z), "chimney");
        }
        else Bld.Chimney(s, b.T, new Vector3(top.X, b.S.H, top.Z - 0.2f), b.Top - b.S.H + 0.7f);
        return it;
    }
    public static Interactable Workbench(Site s, Transform3D t)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.05f);
        s.Solid(t, new Vector3(0, 0.85f, 0), new Vector3(1.8f, 0.1f, 0.75f), col);
        for (int i = 0; i < 4; i++) s.Vis(t, new Vector3((i % 2 * 2 - 1) * 0.8f, 0.4f, (i / 2 * 2 - 1) * 0.3f), new Vector3(0.09f, 0.8f, 0.09f), col.Darkened(0.2f));
        s.Vis(t, new Vector3(0, 0.25f, 0), new Vector3(1.6f, 0.04f, 0.6f), col.Darkened(0.15f));
        s.Vis(t, new Vector3(0.6f, 0.97f, 0), new Vector3(0.25f, 0.14f, 0.2f), Pal.Metal);   // vice
        s.Vis(t, new Vector3(-0.3f, 0.93f, 0.1f), new Vector3(0.4f, 0.05f, 0.1f), Pal.Rust);  // saw
        s.Vis(t, new Vector3(0, 1.3f, -0.35f), new Vector3(1.6f, 0.8f, 0.04f), Pal.PlankDark); // tool board
        var it = s.Interact("workbench", "Use workbench", t, new Vector3(0, 0.9f, 0.1f), new Vector3(1.8f, 0.8f, 0.8f));
        return it;
    }
    public static void Rug(Site s, Transform3D t, float w, float d) => s.Vis(t, new Vector3(0, 0.035f, 0), new Vector3(w, 0.02f, d), s.R.Pick(new[] { Pal.Cloth, Pal.PaintRed.Darkened(0.2f), Pal.PaintBlue.Darkened(0.3f) }));
    public static void NoteSpot(Site s, Transform3D t, Vector3 p) => s.Marker("NoteSpot", t, p, "note_spot");
    public static void Antlers(Site s, Transform3D t, Vector3 p, float size = 1f)
    {
        var c = new Color("#d8c8a4");
        s.Vis(t, p, new Vector3(0.3f, 0.35f, 0.08f) * size, Pal.WoodLight);
        for (int k = -1; k <= 1; k += 2)
        {
            s.Pipe(t, p + new Vector3(0, 0.05f, 0.05f) * size, p + new Vector3(k * 0.45f, 0.35f, 0.15f) * size, 0.03f * size, c);
            s.Pipe(t, p + new Vector3(k * 0.25f, 0.2f, 0.1f) * size, p + new Vector3(k * 0.3f, 0.55f, 0.1f) * size, 0.02f * size, c);
            s.Pipe(t, p + new Vector3(k * 0.4f, 0.3f, 0.12f) * size, p + new Vector3(k * 0.6f, 0.55f, 0.1f) * size, 0.02f * size, c);
        }
    }

    // ------------------------------------------------------------------ interiors
    /// <summary>Fit out a building for a role. Door is at +Z (local x = S.DoorX).</summary>
    public static void Interior(Site s, BRef b, string role, int settlement = -1, string svc = null)
    {
        var S = b.S; var r = s.R;
        float hw = b.HalfW, hd = b.HalfD;
        bool der = S.Derelict;
        string fireId = $"{s.Prefix}_fire{s.NodeCount}";   // (counts captured nodes too: same ids with or without BadWORLD changes)
        switch (role)
        {
            case "home":
            case "cabin":
            case "derelict":
            {
                bool cabin = role == "cabin";
                // stove in a back corner, bed on a side wall, table + chairs, cupboard
                bool russian = !cabin && r.Chance(0.6f);
                float sx = r.Chance(0.5f) ? -1 : 1;
                Stove(s, b, new Vector3(sx * (hw - (russian ? 0.8f : 0.45f)), 0, -hd + (russian ? 0.7f : 0.4f)), 0, fireId, russian, der);
                Bed(s, At(b, new Vector3(-sx * (hw - 0.5f), 0, -hd + 1.05f)), 0, -1, der);
                var tt = At(b, new Vector3(-sx * (hw - 0.9f), 0, MathF.Min(hd - 1.2f, 0.9f)));
                Table(s, tt, 1.2f, 0.75f);
                Chair(s, tt * new Transform3D(new Basis(Vector3.Up, MathF.PI), new Vector3(0, 0, -0.65f)));
                Chair(s, tt * new Transform3D(Basis.Identity, new Vector3(0, 0, 0.65f)));
                NoteSpot(s, tt, new Vector3(0.2f, 0.8f, 0));
                if (r.Chance(0.5f)) NoteSpot(s, tt, new Vector3(-0.3f, 0.8f, 0.1f));
                Cupboard(s, At(b, new Vector3(sx * (hw - 0.55f), 0, MathF.Min(hd - 0.6f, 1.0f)), -sx * MathF.PI / 2), cabin ? "hunting" : "kitchen", cabin ? "Gun cabinet" : "Kitchen cupboard");
                if (b.S.W > 5 && !der) Rug(s, At(b, new Vector3(0, 0, 0)), 1.6f, 1.2f);
                if (cabin) { Antlers(s, At(b, new Vector3(0, 1.9f, -hd + 0.05f)), Vector3.Zero, 0.8f); Crate(s, At(b, new Vector3(sx * (hw - 0.5f), 0, 0.1f), 0.3f), "cabin", "Supply box"); }
                break;
            }
            case "property":
            {
                // sparse: the owner furnishes it through home upgrades
                Bed(s, At(b, new Vector3(-hw + 0.55f, 0, -hd + 1.05f)), 0, -1, der);
                var tt = At(b, new Vector3(0.3f, 0, 0.3f));
                Table(s, tt, 1.1f, 0.7f);
                Chair(s, tt * new Transform3D(Basis.Identity, new Vector3(0, 0, 0.6f)));
                NoteSpot(s, tt, new Vector3(0.2f, 0.8f, 0));
                break;
            }
            case "shop":
            {
                string label = svc switch { "general" => "General store", "hunting" => "Hunting supplies", "gunsmith" => "Gunsmith", "butcher" => "Butcher", "doctor" => "Doctor", "mechanic" => "Mechanic", "fishing" => "Fishing & bait", "realty" => "Land office", _ => svc };
                Counter(s, At(b, new Vector3(0, 0, -hd + 1.6f)), MathF.Min(2.6f, hw * 2 - 1.4f), settlement, svc, label);
                Shelf(s, At(b, new Vector3(-hw * 0.45f, 0, -hd + 0.3f)), MathF.Min(1.8f, hw * 0.85f), svc != "realty" && svc != "doctor");
                Shelf(s, At(b, new Vector3(hw * 0.45f, 0, -hd + 0.3f)), MathF.Min(1.8f, hw * 0.85f), svc != "realty");
                if (svc == "hunting" || svc == "gunsmith")
                {
                    Antlers(s, At(b, new Vector3(0, 2.05f, -hd + 0.05f)), Vector3.Zero, 1f);
                    for (int i = 0; i < 4; i++) s.VisB(b.T, new Vector3(-hw + 0.08f, 1.5f, -0.6f + i * 0.35f), new Vector3(0.05f, 1.1f, 0.08f), new Basis(Vector3.Right, 0.1f), Pal.Wood.Darkened(0.3f));
                }
                if (svc == "butcher")
                    for (int i = 0; i < 3; i++) s.Vis(b.T, new Vector3(-0.8f + i * 0.8f, 2.0f, -hd + 0.9f), new Vector3(0.25f, 0.5f, 0.2f), Pal.Cloth.Darkened(0.2f));
                if (svc == "mechanic") Workbench(s, At(b, new Vector3(hw - 0.5f, 0, 0.4f), -MathF.PI / 2));
                if (svc == "doctor") Bed(s, At(b, new Vector3(-hw + 0.55f, 0, hd - 1.2f), MathF.PI), 0, settlement);
                if (svc == "fishing") for (int i = 0; i < 3; i++) s.VisB(b.T, new Vector3(hw - 0.1f, 1.4f, -0.6f + i * 0.4f), new Vector3(0.03f, 2.0f, 0.03f), new Basis(Vector3.Right, 0.15f), Pal.Black);
                Bench(s, At(b, new Vector3(hw - 0.3f, 0, hd - 1.0f), MathF.PI / 2), 1.2f);
                break;
            }
            case "tavern":
            {
                Counter(s, At(b, new Vector3(hw * 0.35f, 0, -hd + 1.5f)), MathF.Min(2.4f, hw), settlement, "tavern", "Tavern");
                Shelf(s, At(b, new Vector3(hw * 0.35f, 0, -hd + 0.3f)), MathF.Min(2.0f, hw));
                for (int i = 0; i < 2; i++)
                {
                    var tt = At(b, new Vector3(-hw + 1.2f, 0, -0.6f + i * 2.0f));
                    Table(s, tt, 1.2f, 0.8f);
                    Bench(s, tt * new Transform3D(Basis.Identity, new Vector3(0, 0, -0.65f)), 1.2f);
                    Bench(s, tt * new Transform3D(Basis.Identity, new Vector3(0, 0, 0.65f)), 1.2f);
                    s.Spawn("villager", tt, new Vector3(0.3f, 0, 0.75f));
                }
                Stove(s, b, new Vector3(-hw + 0.5f, 0, -hd + 0.45f), 0, fireId, false);
                Antlers(s, At(b, new Vector3(-hw * 0.4f, 2.0f, -hd + 0.05f)), Vector3.Zero, 0.9f);
                break;
            }
            case "lodging":
            {
                int nb = Math.Max(1, (int)((hw * 2 - 0.4f) / 1.2f));
                for (int i = 0; i < nb; i++) Bed(s, At(b, new Vector3(-hw + 0.6f + i * 1.2f, 0, -hd + 1.05f)), 150 + 25 * r.Int(5), settlement);
                Table(s, At(b, new Vector3(-hw + 0.8f, 0, hd - 1.0f)), 0.9f, 0.7f);
                Stove(s, b, new Vector3(hw - 0.45f, 0, hd - 0.7f), 0, fireId, false);
                break;
            }
            case "barracks":
            {
                int n = Math.Max(2, (int)((hw * 2) / 1.3f));
                for (int i = 0; i < n; i++)
                {
                    float x = -hw + 0.65f + i * 1.3f;
                    if (x > hw - 0.6f) break;
                    if (MathF.Abs(x - S.DoorX) < 0.9f) continue;
                    Bed(s, At(b, new Vector3(x, 0, -hd + 1.05f)), 0, -1, der);
                }
                Locker(s, At(b, new Vector3(hw - 0.4f, 0, hd - 0.6f), -MathF.PI / 2), der ? "military" : "industrial", "Locker");
                Table(s, At(b, new Vector3(-hw + 1.0f, 0, hd - 1.2f)), 1.2f, 0.8f);
                NoteSpot(s, At(b, new Vector3(-hw + 1.0f, 0, hd - 1.2f)), new Vector3(0, 0.8f, 0));
                Stove(s, b, new Vector3(hw - 0.45f, 0, -0.2f), 0, fireId, false, der);
                break;
            }
            case "office":
            {
                var tt = At(b, new Vector3(0, 0, -hd + 1.1f));
                Table(s, tt, 1.5f, 0.8f, Pal.Wood.Darkened(0.25f));
                Chair(s, tt * new Transform3D(Basis.Identity, new Vector3(0, 0, -0.6f)));
                NoteSpot(s, tt, new Vector3(0.3f, 0.8f, 0));
                Locker(s, At(b, new Vector3(-hw + 0.4f, 0, 0), MathF.PI / 2), "office", "Filing cabinet");
                Shelf(s, At(b, new Vector3(hw - 0.3f, 0, 0), -MathF.PI / 2), 1.4f);
                if (r.Chance(0.5f)) s.Vis(tt, new Vector3(-0.4f, 0.9f, 0), new Vector3(0.35f, 0.25f, 0.28f), Pal.Metal.Darkened(0.2f)); // radio/typewriter
                break;
            }
            case "warehouse":
            {
                for (int i = 0; i < 6; i++)
                {
                    var p = new Vector3(r.Range(-hw + 0.8f, hw - 0.8f), 0, r.Range(-hd + 0.8f, hd - 2.0f));
                    var tt = At(b, p, r.Range(-0.3f, 0.3f));
                    if (i < 2) Crate(s, tt, r.Pick(new[] { "industrial", "rail", "cabin" }), "Crate");
                    else Crate(s, tt, null);
                }
                Shelf(s, At(b, new Vector3(-hw + 0.3f, 0, 0), MathF.PI / 2), MathF.Min(3f, hd * 1.6f), r.Chance(0.5f));
                break;
            }
            case "garage":
            {
                Workbench(s, At(b, new Vector3(-hw + 0.45f, 0, -0.3f), MathF.PI / 2));
                Crate(s, At(b, new Vector3(hw - 0.5f, 0, -hd + 0.5f)), "industrial", "Tool chest", Pal.PaintRed.Darkened(0.2f), 0.7f);
                s.Vis(b.T, new Vector3(0, 0.02f, 0), new Vector3(2f, 0.01f, 3f), Pal.Black.Lightened(0.1f));
                break;
            }
            case "station":
            {
                for (int i = 0; i < 2; i++) Bench(s, At(b, new Vector3(-hw + 0.3f, 0, -1f + i * 2f), MathF.PI / 2), 1.6f);
                Counter2(s, At(b, new Vector3(hw * 0.4f, 0, -hd + 1.2f)), 2f);
                Locker(s, At(b, new Vector3(hw - 0.4f, 0, -hd + 0.4f)), "rail", "Ticket office safe");
                NoteSpot(s, At(b, new Vector3(hw * 0.4f, 0, -hd + 1.2f)), new Vector3(0.2f, 1.05f, 0));
                break;
            }
            case "empty":
            default:
                if (r.Chance(0.6f)) Crate(s, At(b, new Vector3(r.Range(-hw + 0.6f, hw - 0.6f), 0, -hd + 0.6f), r.Range(-0.3f, 0.3f)), der ? "cabin" : null, "Crate");
                break;
        }
    }
    public static void Counter2(Site s, Transform3D t, float w)
    {
        var col = Pal.Vary(Pal.Wood, s.R).Darkened(0.12f);
        s.Solid(t, new Vector3(0, 0.5f, 0), new Vector3(w, 1.0f, 0.6f), col);
        s.Vis(t, new Vector3(0, 1.03f, 0), new Vector3(w + 0.08f, 0.06f, 0.7f), col.Lightened(0.08f));
    }
}

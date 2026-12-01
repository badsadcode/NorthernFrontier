using System;
using Godot;

namespace NF;

/// <summary>
/// Standalone props (camp gear, home upgrades, furniture, vehicles). <see cref="Make"/> returns a Node3D at the
/// local origin (base on y = 0, front toward +Z) with merged mesh + collision. The same drawing functions
/// are used inside POIs/settlements via <see cref="Draw"/> (merged into the site's meshes).
/// </summary>
public static class Props
{
    public static readonly string[] Ids =
    {
        "campfire", "tent", "stove_camp", "lantern", "crate", "bedroll", "drying_rack", "workbench", "shelves", "weapon_rack", "generator", "radio_set",
        "trophy_board", "kennel", "smokehouse", "water_tank", "garage", "table", "chair", "fireplace", "wood_stove", "firewood_pile", "fence", "lamp_post",
        "uaz", "truck_wreck", "car_wreck", "tractor", "bus_wreck", "snowmobile", "boat", "sled",
    };

    public static Node3D Make(string id, uint seed = 0)
    {
        var s = new Site(null, Vector3.Zero, 0, seed == 0 ? Hash.Str(id) : seed, "prop_" + id, "Prop_" + id, 5);
        Draw(s, id, Transform3D.Identity, true);
        return s.Finish();
    }

    /// <summary>Draw a prop into a site at transform t. separateWheels: vehicles get spinnable wheel nodes.</summary>
    public static void Draw(Site s, string id, Transform3D t, bool standalone = false)
    {
        var r = s.R;
        switch (id)
        {
            case "campfire":
                for (int i = 0; i < 9; i++) { float a = i * MathF.Tau / 9; s.Blob(t, new Vector3(MathF.Cos(a) * 0.55f, 0.08f, MathF.Sin(a) * 0.55f), new Vector3(0.16f, 0.12f, 0.14f), Pal.Stone, (uint)(i + 3)); }
                for (int i = 0; i < 4; i++) { float a = i * MathF.Tau / 4 + 0.4f; s.Pipe(t, new Vector3(MathF.Cos(a) * 0.4f, 0.05f, MathF.Sin(a) * 0.4f), new Vector3(0, 0.35f, 0), 0.05f, Pal.LogDark); }
                s.Vis(t, new Vector3(0, 0.02f, 0), new Vector3(0.7f, 0.03f, 0.7f), Pal.Black);
                s.ColBox(t, new Vector3(0, 0.15f, 0), new Vector3(1.2f, 0.3f, 1.2f));
                s.Marker("fire", t, new Vector3(0, 0.2f, 0));
                break;
            case "tent":
            {
                var c = Pal.Vary(Pal.Canvas, r);
                float w = 2.2f, d = 2.6f, h = 1.5f;
                var k = s.Main; var o = k.Xf; k.Xf = t;
                var a = new Vector3(-w / 2, 0, -d / 2); var b = new Vector3(w / 2, 0, -d / 2); var cc = new Vector3(w / 2, 0, d / 2); var dd = new Vector3(-w / 2, 0, d / 2);
                var r0 = new Vector3(0, h, -d / 2); var r1 = new Vector3(0, h, d / 2);
                k.Quad(dd, a, r0, r1, c); k.Quad(b, cc, r1, r0, c.Darkened(0.08f));
                k.Quad(r1, r0, a, dd, c.Darkened(0.4f)); k.Quad(r0, r1, cc, b, c.Darkened(0.4f));
                k.Tri(a, b, r0, c.Darkened(0.1f)); k.Tri(b, a, r0, c.Darkened(0.3f));
                // front flaps half open
                k.Tri(dd, r1, new Vector3(-0.35f, 0, d / 2 + 0.25f), c.Darkened(0.05f)); k.Tri(r1, dd, new Vector3(-0.35f, 0, d / 2 + 0.25f), c.Darkened(0.3f));
                k.Xf = o;
                s.Pipe(t, new Vector3(0, 0, d / 2 + 0.05f), new Vector3(0, h + 0.15f, d / 2 + 0.05f), 0.025f, Pal.LogDark);
                s.Pipe(t, new Vector3(0, 0, -d / 2 - 0.05f), new Vector3(0, h + 0.15f, -d / 2 - 0.05f), 0.025f, Pal.LogDark);
                s.ColBox(t, new Vector3(-w / 4, h / 3, 0), new Vector3(w / 2, h * 0.66f, d));
                s.ColBox(t, new Vector3(w / 4, h / 3, 0), new Vector3(w / 2, h * 0.66f, d));
                break;
            }
            case "stove_camp":
                s.Solid(t, new Vector3(0, 0.12f, 0), new Vector3(0.35f, 0.24f, 0.3f), Pal.PaintGreen.Darkened(0.3f), true);
                s.Cyl(t, new Vector3(0, 0.24f, 0), 0.03f, 0.14f, 0.14f, 8, Pal.Black, false, true);
                s.Marker("fire", t, new Vector3(0, 0.28f, 0));
                break;
            case "lantern":
                s.Cyl(t, new Vector3(0, 0, 0), 0.06f, 0.09f, 0.09f, 8, Pal.Rust, false, true);
                s.Cyl(t, new Vector3(0, 0.06f, 0), 0.16f, 0.07f, 0.07f, 8, Pal.GlassLit);
                s.Cyl(t, new Vector3(0, 0.22f, 0), 0.06f, 0.09f, 0.02f, 8, Pal.Rust, false, true);
                if (standalone) s.Add(new OmniLight3D { Name = "Light", Position = new Vector3(0, 0.15f, 0), OmniRange = 7, LightEnergy = 1.3f, LightColor = new Color(1f, 0.75f, 0.45f) }, t);
                break;
            case "crate": Furn.Crate(s, t, null); break;
            case "bedroll":
                s.Vis(t, new Vector3(0, 0.06f, 0), new Vector3(0.8f, 0.12f, 1.9f), Pal.PaintGreen.Darkened(0.25f));
                s.Cyl(t * new Transform3D(new Basis(Vector3.Forward, MathF.PI / 2), new Vector3(0.4f, 0.12f, -0.75f)), Vector3.Zero, 0.8f, 0.13f, 0.13f, 6, Pal.PaintGreen.Darkened(0.35f));
                break;
            case "drying_rack":
            {
                for (int k = -1; k <= 1; k += 2) { s.Pipe(t, new Vector3(k * 1.2f, 0, -0.4f), new Vector3(k * 1.2f, 1.9f, 0), 0.05f, Pal.LogDark); s.Pipe(t, new Vector3(k * 1.2f, 0, 0.4f), new Vector3(k * 1.2f, 1.9f, 0), 0.05f, Pal.LogDark); }
                s.Pipe(t, new Vector3(-1.3f, 1.85f, 0), new Vector3(1.3f, 1.85f, 0), 0.04f, Pal.LogDark);
                for (int i = 0; i < 6; i++) s.Vis(t, new Vector3(-0.9f + i * 0.36f, 1.5f, 0), new Vector3(0.12f, r.Range(0.4f, 0.6f), 0.05f), i % 3 == 0 ? Pal.Canvas : Pal.Cloth.Darkened(0.25f));
                s.ColBox(t, new Vector3(0, 0.95f, 0), new Vector3(2.5f, 1.9f, 0.3f));
                break;
            }
            case "workbench": Furn.Workbench(s, t); break;
            case "shelves": Furn.Shelf(s, t, 1.6f, false); break;
            case "weapon_rack":
                s.Solid(t, new Vector3(0, 0.1f, 0), new Vector3(1.4f, 0.2f, 0.35f), Pal.Wood.Darkened(0.2f));
                s.Vis(t, new Vector3(0, 1.2f, -0.12f), new Vector3(1.4f, 0.12f, 0.1f), Pal.Wood.Darkened(0.2f));
                for (int i = 0; i < 5; i++) s.Vis(t, new Vector3(-0.56f + i * 0.28f, 1.2f, -0.05f), new Vector3(0.05f, 0.1f, 0.08f), Pal.Black);
                break;
            case "generator":
                s.Solid(t, new Vector3(0, 0.35f, 0), new Vector3(1.0f, 0.6f, 0.6f), Pal.PaintYellow.Darkened(0.2f), true);
                s.Vis(t, new Vector3(0, 0.7f, 0), new Vector3(0.5f, 0.15f, 0.4f), Pal.Black, true);
                for (int k = -1; k <= 1; k += 2) s.Vis(t, new Vector3(k * 0.45f, 0.35f, 0), new Vector3(0.05f, 0.7f, 0.65f), Pal.Black, true);
                break;
            case "radio_set":
                Furn.Table(s, t, 1.1f, 0.6f);
                s.Vis(t, new Vector3(-0.2f, 0.95f, -0.05f), new Vector3(0.55f, 0.35f, 0.35f), Pal.PaintGreen.Darkened(0.35f), true);
                s.Vis(t, new Vector3(-0.2f, 0.95f, 0.13f), new Vector3(0.45f, 0.2f, 0.01f), Pal.Black);
                s.Vis(t, new Vector3(0.3f, 0.82f, 0f), new Vector3(0.15f, 0.08f, 0.2f), Pal.Black);
                s.Pipe(t, new Vector3(-0.35f, 1.1f, -0.1f), new Vector3(-0.45f, 1.8f, -0.15f), 0.01f, Pal.Metal);
                break;
            case "trophy_board":
                s.Solid(t, new Vector3(0, 1.4f, 0), new Vector3(2.4f, 1.4f, 0.08f), Pal.Wood.Darkened(0.15f));
                for (int i = 0; i < 3; i++) s.Vis(t, new Vector3(-0.8f + i * 0.8f, 1.4f, 0.06f), new Vector3(0.3f, 0.35f, 0.04f), Pal.WoodLight);
                break;
            case "kennel":
            {
                var wt = t * new Transform3D(Basis.Identity, Vector3.Zero);
                s.Solid(wt, new Vector3(0, 0.45f, -0.5f), new Vector3(1.1f, 0.9f, 0.08f), Pal.Plank);
                s.Solid(wt, new Vector3(-0.55f, 0.45f, 0), new Vector3(0.08f, 0.9f, 1.0f), Pal.Plank);
                s.Solid(wt, new Vector3(0.55f, 0.45f, 0), new Vector3(0.08f, 0.9f, 1.0f), Pal.Plank);
                s.Vis(wt, new Vector3(-0.35f, 0.45f, 0.5f), new Vector3(0.4f, 0.9f, 0.08f), Pal.Plank);
                s.Vis(wt, new Vector3(0.35f, 0.45f, 0.5f), new Vector3(0.4f, 0.9f, 0.08f), Pal.Plank);
                s.Vis(wt * new Transform3D(new Basis(Vector3.Forward, 0.5f), new Vector3(-0.3f, 1.05f, 0)), Vector3.Zero, new Vector3(0.75f, 0.06f, 1.2f), Pal.RoofTar);
                s.Vis(wt * new Transform3D(new Basis(Vector3.Forward, -0.5f), new Vector3(0.3f, 1.05f, 0)), Vector3.Zero, new Vector3(0.75f, 0.06f, 1.2f), Pal.RoofTar);
                s.Vis(wt, new Vector3(0.8f, 0.05f, 0.6f), new Vector3(0.25f, 0.1f, 0.25f), Pal.Metal);
                break;
            }
            case "smokehouse":
            {
                var sp = new BSpec { W = 1.8f, D = 1.6f, H = 2.0f, Wall = WallStyle.Plank, WinDensity = 0, Chimney = true, Plinth = 0.1f, DoorW = 0.8f };
                var br = Bld.Build(s, t.Origin.X, t.Origin.Z, t.Basis.GetEuler().Y, sp);
                for (int i = 0; i < 3; i++) s.Vis(br.T, new Vector3(-0.4f + i * 0.4f, 1.4f, -0.2f), new Vector3(0.15f, 0.45f, 0.06f), Pal.Cloth.Darkened(0.35f));
                break;
            }
            case "water_tank":
                for (int i = 0; i < 4; i++) s.Pipe(t, new Vector3((i % 2 * 2 - 1) * 0.7f, 0, (i / 2 * 2 - 1) * 0.7f), new Vector3((i % 2 * 2 - 1) * 0.6f, 2.2f, (i / 2 * 2 - 1) * 0.6f), 0.06f, Pal.LogDark);
                s.Cyl(t, new Vector3(0, 2.2f, 0), 1.4f, 0.9f, 0.9f, 10, Pal.Metal.Lerp(Pal.Rust, 0.3f), false, true);
                s.ColBox(t, new Vector3(0, 1.8f, 0), new Vector3(1.8f, 3.6f, 1.8f));
                break;
            case "garage":
            {
                float w = 4.4f, d = 6f, h = 2.6f;
                for (int i = 0; i < 6; i++)
                {
                    float z = -d / 2 + i * d / 5f;
                    for (int k = -1; k <= 1; k += 2) s.Solid(t, new Vector3(k * w / 2, h / 2, z), new Vector3(0.16f, h, 0.16f), Pal.LogDark);
                }
                s.Solid(t, new Vector3(0, h / 2, -d / 2), new Vector3(w, h, 0.12f), Pal.Plank);
                s.Solid(t, new Vector3(-w / 2, h / 2, 0), new Vector3(0.1f, h, d), Pal.Plank);
                var rt = t * new Transform3D(new Basis(Vector3.Forward, 0.12f), new Vector3(0, h + 0.25f, 0));
                s.Vis(rt, Vector3.Zero, new Vector3(w + 0.8f, 0.08f, d + 0.6f), Pal.RoofIron);
                s.Vis(t, new Vector3(0, 0.02f, 0), new Vector3(w, 0.04f, d), Pal.ConcreteDark);
                break;
            }
            case "table": Furn.Table(s, t); break;
            case "chair": Furn.Chair(s, t); break;
            case "fireplace":
                s.Solid(t, new Vector3(0, 0.6f, 0), new Vector3(1.6f, 1.2f, 0.7f), Pal.Stone);
                s.Vis(t, new Vector3(0, 0.45f, 0.3f), new Vector3(0.8f, 0.6f, 0.15f), Pal.Black);
                s.Vis(t, new Vector3(0, 1.25f, 0.05f), new Vector3(1.8f, 0.1f, 0.8f), Pal.Wood.Darkened(0.2f));
                s.Vis(t, new Vector3(0, 2.2f, -0.1f), new Vector3(0.7f, 1.9f, 0.5f), Pal.Stone.Darkened(0.05f));
                s.Marker("fire", t, new Vector3(0, 0.3f, 0.2f));
                break;
            case "wood_stove":
                s.Solid(t, new Vector3(0, 0.4f, 0), new Vector3(0.6f, 0.75f, 0.5f), Pal.Black.Lightened(0.08f), true);
                s.Vis(t, new Vector3(0, 0.3f, 0.26f), new Vector3(0.3f, 0.25f, 0.02f), Pal.Rust.Darkened(0.3f));
                s.Cyl(t, new Vector3(0, 0.78f, -0.1f), 1.8f, 0.08f, 0.08f, 6, Pal.Black, false, true);
                s.Marker("fire", t, new Vector3(0, 0.3f, 0.1f));
                break;
            case "firewood_pile":
                for (int row = 0; row < 4; row++)
                    for (int i = 0; i < 7 - row; i++)
                    {
                        var p = new Vector3(-0.9f + i * 0.28f + row * 0.14f, 0.13f + row * 0.24f, 0);
                        s.Pipe(t, p - new Vector3(0, 0, 0.45f), p + new Vector3(0, 0, 0.45f), 0.12f, Pal.Vary(Pal.Wood, r, 0.08f), 6);
                    }
                s.ColBox(t, new Vector3(0, 0.5f, 0), new Vector3(2f, 1f, 0.9f));
                break;
            case "fence":
                for (int i = 0; i < 3; i++) s.Vis(t, new Vector3(-1.5f + i * 1.5f, 0.6f, 0), new Vector3(0.1f, 1.2f, 0.1f), Pal.LogDark);
                s.Vis(t, new Vector3(0, 0.45f, 0), new Vector3(3.0f, 0.08f, 0.05f), Pal.Plank);
                s.Vis(t, new Vector3(0, 0.95f, 0), new Vector3(3.0f, 0.08f, 0.05f), Pal.Plank);
                s.ColBox(t, new Vector3(0, 0.6f, 0), new Vector3(3.0f, 1.2f, 0.12f));
                break;
            case "lamp_post":
                s.Solid(t, new Vector3(0, 2.4f, 0), new Vector3(0.14f, 4.8f, 0.14f), Pal.LogDark);
                s.Vis(t, new Vector3(0, 4.7f, 0.35f), new Vector3(0.08f, 0.08f, 0.8f), Pal.Metal);
                s.Vis(t, new Vector3(0, 4.55f, 0.7f), new Vector3(0.3f, 0.12f, 0.3f), Pal.GlassLit);
                s.Light(t, new Vector3(0, 4.3f, 0.7f), 12f, 1.4f);
                break;
            case "uaz": Vehicle(s, t, "uaz", standalone); break;
            case "truck_wreck": Vehicle(s, t, "truck", standalone, true); break;
            case "car_wreck": Vehicle(s, t, "car", standalone, true); break;
            case "tractor": Vehicle(s, t, "tractor", standalone, true); break;
            case "bus_wreck": Vehicle(s, t, "bus", standalone, true); break;
            case "snowmobile":
            {
                var c = Pal.PaintYellow.Darkened(0.1f);
                s.Vis(t, new Vector3(0, 0.45f, 0.2f), new Vector3(0.9f, 0.45f, 1.6f), c, true);
                s.Vis(t, new Vector3(0, 0.78f, -0.4f), new Vector3(0.55f, 0.18f, 1.0f), Pal.Black);
                s.Vis(t * new Transform3D(new Basis(Vector3.Right, -0.6f), new Vector3(0, 0.85f, 0.75f)), Vector3.Zero, new Vector3(0.7f, 0.4f, 0.04f), Pal.Glass);
                s.Vis(t, new Vector3(0, 0.25f, -0.5f), new Vector3(0.6f, 0.35f, 1.5f), Pal.Black.Lightened(0.05f));
                for (int k = -1; k <= 1; k += 2) s.Vis(t, new Vector3(k * 0.45f, 0.06f, 1.2f), new Vector3(0.12f, 0.06f, 0.9f), Pal.Metal, true);
                s.Vis(t, new Vector3(0, 1.0f, 0.4f), new Vector3(0.7f, 0.05f, 0.05f), Pal.Black);
                s.ColBox(t, new Vector3(0, 0.5f, 0.1f), new Vector3(1.0f, 1.0f, 2.6f));
                break;
            }
            case "boat":
            {
                var c = Pal.Metal.Lerp(Pal.Whitewash, 0.3f);
                var k = s.Metal; var o = k.Xf; k.Xf = t;
                float L = 4.2f, B = 1.5f, Hh = 0.6f;
                var p0 = new Vector3(-B / 2, Hh, -L / 2); var p1 = new Vector3(B / 2, Hh, -L / 2); var p2 = new Vector3(B / 2 * 0.6f, Hh, L / 2 - 0.2f); var p3 = new Vector3(0, Hh + 0.1f, L / 2 + 0.2f); var p4 = new Vector3(-B / 2 * 0.6f, Hh, L / 2 - 0.2f);
                var q0 = new Vector3(-B / 2 * 0.7f, 0, -L / 2); var q1 = new Vector3(B / 2 * 0.7f, 0, -L / 2); var q2 = new Vector3(0, 0.05f, L / 2 - 0.1f);
                k.Quad(q0, q1, p1, p0, c); k.Quad(q1, q2, p2, p1, c.Darkened(0.05f)); k.Quad(q2, q0, p0, p4, c.Darkened(0.05f));
                k.Tri(q2, p3, p2, c); k.Tri(q2, p4, p3, c); k.Tri(q0, q2, q1, c.Darkened(0.3f));
                k.Quad(p0, p1, q1, q0, c.Darkened(0.4f)); k.Quad(p1, p2, q2, q1, c.Darkened(0.4f)); k.Quad(p4, p0, q0, q2, c.Darkened(0.4f));
                k.Xf = o;
                s.Vis(t, new Vector3(0, 0.35f, 0), new Vector3(1.2f, 0.06f, 0.3f), Pal.Wood);
                s.Vis(t, new Vector3(0, 0.35f, -1.2f), new Vector3(1.2f, 0.06f, 0.3f), Pal.Wood);
                s.Vis(t, new Vector3(0, 0.55f, -L / 2 - 0.15f), new Vector3(0.3f, 0.55f, 0.35f), Pal.Black, true); // outboard
                s.ColBox(t, new Vector3(0, 0.3f, 0), new Vector3(B, 0.6f, L));
                break;
            }
            case "sled":
                s.Vis(t, new Vector3(0, 0.3f, 0), new Vector3(0.7f, 0.06f, 1.8f), Pal.Wood);
                for (int k = -1; k <= 1; k += 2) { s.Vis(t, new Vector3(k * 0.32f, 0.12f, 0), new Vector3(0.05f, 0.05f, 2.0f), Pal.Wood.Darkened(0.2f)); for (int i = 0; i < 3; i++) s.Vis(t, new Vector3(k * 0.32f, 0.2f, -0.7f + i * 0.7f), new Vector3(0.04f, 0.2f, 0.04f), Pal.Wood.Darkened(0.2f)); }
                s.Pipe(t, new Vector3(-0.3f, 0.12f, 1.0f), new Vector3(-0.3f, 0.35f, 1.15f), 0.025f, Pal.Wood);
                s.Pipe(t, new Vector3(0.3f, 0.12f, 1.0f), new Vector3(0.3f, 0.35f, 1.15f), 0.025f, Pal.Wood);
                s.ColBox(t, new Vector3(0, 0.2f, 0), new Vector3(0.7f, 0.4f, 1.9f));
                break;
            default:
                GD.PushWarning($"[Props] unknown prop {id}");
                break;
        }
    }

    /// <summary>Vehicle bodies. Wrecks are rusty and sit lower; standalone vehicles get wheel nodes named Wheel*.</summary>
    public static void Vehicle(Site s, Transform3D t, string kind, bool separateWheels, bool wreck = false)
    {
        var r = s.R;
        Color body = kind switch
        {
            "uaz" => new Color("#4d5a3a"), "truck" => r.Pick(new[] { new Color("#4a5a6a"), new Color("#6a4a3a"), new Color("#4d5a3a") }), "car" => r.Pick(new[] { new Color("#7a7a6a"), new Color("#5a6a7a"), new Color("#8a5a3a") }),
            "tractor" => new Color("#8a4030"), "bus" => new Color("#b8a060"), _ => Pal.Metal
        };
        if (wreck) body = body.Lerp(Pal.Rust, r.Range(0.35f, 0.7f));
        float L, W, H, wr; Vector3[] wheels;
        switch (kind)
        {
            case "truck": L = 7f; W = 2.4f; H = 2.6f; wr = 0.55f; wheels = new[] { new Vector3(-1.05f, wr, 2.3f), new Vector3(1.05f, wr, 2.3f), new Vector3(-1.05f, wr, -1.6f), new Vector3(1.05f, wr, -1.6f), new Vector3(-1.05f, wr, -2.8f), new Vector3(1.05f, wr, -2.8f) }; break;
            case "car": L = 4.3f; W = 1.7f; H = 1.4f; wr = 0.32f; wheels = new[] { new Vector3(-0.75f, wr, 1.35f), new Vector3(0.75f, wr, 1.35f), new Vector3(-0.75f, wr, -1.35f), new Vector3(0.75f, wr, -1.35f) }; break;
            case "tractor": L = 3.8f; W = 1.9f; H = 2.6f; wr = 0.5f; wheels = new[] { new Vector3(-0.9f, 0.45f, 1.1f), new Vector3(0.9f, 0.45f, 1.1f), new Vector3(-0.95f, 0.75f, -0.9f), new Vector3(0.95f, 0.75f, -0.9f) }; break;
            case "bus": L = 8.5f; W = 2.5f; H = 2.9f; wr = 0.5f; wheels = new[] { new Vector3(-1.1f, wr, 2.8f), new Vector3(1.1f, wr, 2.8f), new Vector3(-1.1f, wr, -2.6f), new Vector3(1.1f, wr, -2.6f) }; break;
            default: L = 4.0f; W = 1.8f; H = 2.0f; wr = 0.4f; wheels = new[] { new Vector3(-0.8f, wr, 1.25f), new Vector3(0.8f, wr, 1.25f), new Vector3(-0.8f, wr, -1.25f), new Vector3(0.8f, wr, -1.25f) }; break;
        }
        float tilt = wreck ? r.Range(-0.06f, 0.06f) : 0;
        var bt = t * new Transform3D(new Basis(Vector3.Forward, tilt), new Vector3(0, wreck ? -0.15f : 0, 0));
        float chassisY = wr + 0.15f;
        var glass = wreck ? Pal.Black.Lightened(0.15f) : Pal.Glass;
        switch (kind)
        {
            case "truck":
                s.Vis(bt, new Vector3(0, chassisY, 0), new Vector3(W * 0.9f, 0.3f, L), Pal.Black, true);
                s.Vis(bt, new Vector3(0, chassisY + 0.95f, L / 2 - 1.1f), new Vector3(W, 1.6f, 1.9f), body, true);
                s.Vis(bt, new Vector3(0, chassisY + 1.35f, L / 2 - 0.15f), new Vector3(W * 0.85f, 0.6f, 0.05f), glass);
                s.Vis(bt, new Vector3(0, chassisY + 0.5f, L / 2 + 0.2f), new Vector3(W * 0.9f, 0.6f, 0.5f), body.Darkened(0.15f), true);
                s.Vis(bt, new Vector3(0, chassisY + 0.9f, -1.0f), new Vector3(W, 1.2f, L - 2.4f), wreck ? body.Darkened(0.2f) : Pal.Canvas, true);
                break;
            case "car":
                s.Vis(bt, new Vector3(0, chassisY + 0.3f, 0), new Vector3(W, 0.6f, L), body, true);
                s.Vis(bt, new Vector3(0, chassisY + 0.85f, -0.3f), new Vector3(W * 0.9f, 0.55f, 2.1f), body.Lightened(0.03f));
                s.Vis(bt, new Vector3(0, chassisY + 0.85f, 0.77f), new Vector3(W * 0.85f, 0.45f, 0.04f), glass);
                s.Vis(bt, new Vector3(0, chassisY + 0.85f, -1.37f), new Vector3(W * 0.85f, 0.45f, 0.04f), glass);
                break;
            case "tractor":
                s.Vis(bt, new Vector3(0, 1.0f, 0.9f), new Vector3(0.9f, 0.8f, 1.8f), body, true);
                s.Vis(bt, new Vector3(0, 1.6f, -0.7f), new Vector3(1.3f, 1.6f, 1.3f), body.Darkened(0.1f), true);
                s.Vis(bt, new Vector3(0, 1.9f, -0.04f), new Vector3(1.1f, 0.8f, 0.04f), glass);
                s.Pipe(bt, new Vector3(0.3f, 1.4f, 1.4f), new Vector3(0.3f, 2.5f, 1.4f), 0.05f, Pal.Black);
                break;
            case "bus":
                s.Vis(bt, new Vector3(0, chassisY + 1.3f, 0), new Vector3(W, 2.3f, L), body, true);
                s.Vis(bt, new Vector3(0, chassisY + 0.4f, 0), new Vector3(W + 0.02f, 0.5f, L + 0.02f), body.Darkened(0.3f));
                for (int k = -1; k <= 1; k += 2) s.Vis(bt, new Vector3(k * (W / 2 + 0.01f), chassisY + 1.7f, 0), new Vector3(0.02f, 0.7f, L - 1f), glass);
                s.Vis(bt, new Vector3(0, chassisY + 1.6f, L / 2 + 0.01f), new Vector3(W * 0.9f, 0.9f, 0.02f), glass);
                break;
            default: // uaz
                s.Vis(bt, new Vector3(0, chassisY + 0.35f, 0), new Vector3(W, 0.7f, L), body, true);
                s.Vis(bt, new Vector3(0, chassisY + 0.4f, L / 2 - 0.4f), new Vector3(W * 0.95f, 0.65f, 0.8f), body.Darkened(0.05f));
                s.Vis(bt, new Vector3(0, chassisY + 1.05f, -0.45f), new Vector3(W * 0.98f, 0.75f, 2.4f), body.Lightened(0.04f));
                s.Vis(bt, new Vector3(0, chassisY + 1.0f, 0.77f), new Vector3(W * 0.85f, 0.5f, 0.04f), glass);
                for (int k = -1; k <= 1; k += 2) s.Vis(bt, new Vector3(k * (W / 2 + 0.01f), chassisY + 1.05f, -0.2f), new Vector3(0.02f, 0.45f, 1.6f), glass);
                s.Vis(bt, new Vector3(0, chassisY + 0.3f, -L / 2 - 0.05f), new Vector3(0.6f, 0.6f, 0.15f), Pal.Black); // spare wheel
                s.Vis(bt, new Vector3(0, chassisY + 0.35f, L / 2 + 0.03f), new Vector3(W * 0.8f, 0.3f, 0.05f), Pal.Metal); // grille
                break;
        }
        s.ColBox(bt, new Vector3(0, H / 2 + 0.1f, 0), new Vector3(W, H - 0.2f, L));
        // wheels
        int wi = 0;
        foreach (var w in wheels)
        {
            float rad = kind == "tractor" ? w.Y : wr;
            bool missing = wreck && r.Chance(0.25f);
            if (missing) continue;
            float wy = wreck ? rad * 0.75f : rad;
            if (separateWheels && !wreck)
            {
                var k = new MeshKit();
                k.Xf = new Transform3D(new Basis(Vector3.Forward, MathF.PI / 2), Vector3.Zero);
                k.Cylinder(new Vector3(0, -0.14f, 0), 0.28f, rad, rad, 10, Pal.Black.Lightened(0.05f));
                k.Cylinder(new Vector3(0, -0.15f, 0), 0.3f, rad * 0.5f, rad * 0.5f, 8, Pal.Metal);
                var mi = new MeshInstance3D { Mesh = k.ToMesh(null, SMat.Main), Name = $"Wheel{wi++}", Position = new Vector3(w.X, wy, w.Z) };
                s.Add(mi, t);
            }
            else
            {
                var wt = bt * new Transform3D(new Basis(Vector3.Forward, MathF.PI / 2), new Vector3(w.X, wy, w.Z));
                s.Cyl(wt, new Vector3(0, -0.14f, 0), 0.28f, rad, rad, 8, wreck ? Pal.Black.Lightened(0.12f) : Pal.Black.Lightened(0.05f));
            }
        }
    }
}

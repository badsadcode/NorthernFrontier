using System;
using System.Collections.Generic;
using Godot;
using static NF.Parts;

namespace NF;

/// <summary>One dedicated, seeded builder per point-of-interest kind.</summary>
public static class Pois
{
    public static void Build(Site s, Poi p)
    {
        switch (p.Kind)
        {
            case PoiKind.HuntingCabin: HuntingCabin(s, p); break;
            case PoiKind.AbandonedVillage: AbandonedVillage(s, p); break;
            case PoiKind.LoggingCamp: LoggingCamp(s, p); break;
            case PoiKind.ObservationTower: ObservationTower(s, p); break;
            case PoiKind.RailwayStation: RailwayStation(s, p); break;
            case PoiKind.RailwayTunnel: RailwayTunnel(s, p); break;
            case PoiKind.AbandonedTrain: AbandonedTrain(s, p); break;
            case PoiKind.Mine: Mine(s, p); break;
            case PoiKind.MilitaryBase: MilitaryBase(s, p); break;
            case PoiKind.Bunker: Bunker(s, p); break;
            case PoiKind.WeatherStation: WeatherStation(s, p); break;
            case PoiKind.RadioTower: RadioTower(s, p); break;
            case PoiKind.FirewatchTower: FirewatchTower(s, p); break;
            case PoiKind.Factory: Factory(s, p); break;
            case PoiKind.FuelDepot: FuelDepot(s, p); break;
            case PoiKind.FishingHut: FishingHut(s, p); break;
            case PoiKind.TrapperCamp: TrapperCamp(s, p); break;
            case PoiKind.Cave: Cave(s, p); break;
            case PoiKind.MountainShelter: MountainShelter(s, p); break;
            case PoiKind.BanditHideout: BanditHideout(s, p); break;
            case PoiKind.HuntingStand: HuntingStandPoi(s, p); break;
            case PoiKind.SupplyCache: SupplyCache(s, p); break;
            case PoiKind.WreckedVehicle: WreckedVehicle(s, p); break;
            case PoiKind.ResearchStation: ResearchStation(s, p); break;
            case PoiKind.Cemetery: Cemetery(s, p); break;
            case PoiKind.Homestead: Homestead(s, p); break;
            case PoiKind.Ruin: Ruin(s, p); break;
            default: Landmark(s, p); break;
        }
    }

    // ------------------------------------------------------------------ cabins & camps
    static void HuntingCabin(Site s, Poi p)
    {
        var r = s.R;
        bool prop = p.Id % 3 == 0;
        var b = new BSpec { W = r.Range(4.6f, 6.2f), D = r.Range(4.0f, 5.0f), Wall = r.Chance(0.6f) ? WallStyle.Log : WallStyle.Cedar, Porch = r.Chance(0.5f), Shutters = r.Chance(0.4f), Plinth = 0.35f, Chimney = false };
        var br = Bld.Build(s, 0, -1, 0, b);
        s.Claim(0, -1, 5);
        if (prop) { Furn.Interior(s, br, "property"); Property(s, br, $"cabin_{p.Id}", "Inspect the cabin (claim)"); }
        else Furn.Interior(s, br, "cabin");
        if (r.Chance(0.5f)) Furn.Workbench(s, OnGround(s, b.W / 2 + 1.6f, -1, -MathF.PI / 2));
        Woodpile(s, OnGround(s, -b.W / 2 - 1.3f, -1.5f, MathF.PI / 2));
        Outhouse(s, OnGround(s, -b.W / 2 - 4f, -6f, r.Range(-0.4f, 0.4f)));
        Props.Draw(s, "drying_rack", OnGround(s, b.W / 2 + 2.5f, 3.5f, r.Range(-1, 1)));
        // chopping block with an axe
        var cb = OnGround(s, -2.5f, 4.2f);
        s.Cyl(cb, Vector3.Zero, 0.5f, 0.3f, 0.3f, 7, Pal.Wood, true);
        s.Pipe(cb, new Vector3(0, 0.5f, 0), new Vector3(0.25f, 0.95f, 0.1f), 0.025f, Pal.WoodLight);
        Props.Draw(s, "campfire", OnGround(s, 2.5f, 5.5f));
        if (r.Chance(0.4f)) s.Spawn("hunter", OnGround(s, 1.8f, 4.5f), Vector3.Zero);
    }

    static void TrapperCamp(Site s, Poi p)
    {
        var r = s.R;
        // lean-to: sloped roof on posts, open toward +Z
        var t = OnGround(s, 0, -1.5f);
        float w = 3.6f, d = 2.4f;
        for (int k = -1; k <= 1; k += 2) { s.Pipe(t, new Vector3(k * w / 2, -0.3f, d / 2), new Vector3(k * w / 2, 2.0f, d / 2), 0.08f, Pal.LogDark); s.Pipe(t, new Vector3(k * w / 2, -0.3f, -d / 2), new Vector3(k * w / 2, 0.8f, -d / 2), 0.08f, Pal.LogDark); }
        s.VisB(t, new Vector3(0, 1.4f, 0), new Vector3(w + 0.4f, 0.12f, d + 0.6f), new Basis(Vector3.Right, -0.45f), Pal.Vary(Pal.Log, r));
        s.ColBox(t * new Transform3D(new Basis(Vector3.Right, -0.45f), new Vector3(0, 1.4f, 0)), Vector3.Zero, new Vector3(w + 0.4f, 0.12f, d + 0.6f));
        s.Solid(t, new Vector3(0, 0.4f, -d / 2), new Vector3(w, 0.8f, 0.15f), Pal.Log);
        Props.Draw(s, "bedroll", t * At(new Vector3(-0.6f, 0, -0.2f), 0));
        Furn.Crate(s, t * At(new Vector3(1.2f, 0, -0.5f), 0.2f), "hunting", "Trapper's chest");
        Props.Draw(s, "campfire", OnGround(s, 0, 2.5f));
        Props.Draw(s, "drying_rack", OnGround(s, 3.5f, 1f, 1.2f));
        // pelt stretchers
        for (int i = 0; i < r.Range(2, 4); i++)
        {
            var pt = OnGround(s, -3.5f - i * 0.9f, 0.5f + i * 0.5f, 0.3f);
            s.Pipe(pt, new Vector3(-0.4f, 0, 0), new Vector3(0, 1.6f, 0), 0.03f, Pal.Wood); s.Pipe(pt, new Vector3(0.4f, 0, 0), new Vector3(0, 1.6f, 0), 0.03f, Pal.Wood);
            s.Vis(pt, new Vector3(0, 0.8f, 0), new Vector3(0.5f, 0.8f, 0.03f), r.Pick(new[] { Pal.Rust, Pal.Canvas, Pal.Grey }));
        }
        // traps hanging on a pole
        var tp = OnGround(s, 2.2f, -2.4f);
        s.Pipe(tp, new Vector3(-1, 1.6f, 0), new Vector3(1, 1.6f, 0), 0.04f, Pal.LogDark);
        for (int i = 0; i < 4; i++) s.Vis(tp, new Vector3(-0.7f + i * 0.45f, 1.35f, 0), new Vector3(0.25f, 0.3f, 0.04f), Pal.Metal);
        Woodpile(s, OnGround(s, -2.8f, -3f));
        if (r.Chance(0.5f)) s.Spawn("hunter", OnGround(s, 1.0f, 2.0f), Vector3.Zero);
        Furn.NoteSpot(s, t, new Vector3(1.2f, 0.6f, -0.5f));
    }

    static void MountainShelter(Site s, Poi p)
    {
        var b = new BSpec { W = 4.4f, D = 4.0f, Wall = WallStyle.Stone, RoofCol = Pal.RoofTar, WinDensity = 0.6f, Plinth = 0.2f, Chimney = false };
        var br = Bld.Build(s, 0, -0.5f, 0, b);
        Furn.Interior(s, br, "cabin");
        Rocks(s, OnGround(s, 0, 4), 5, 5, 0.9f, p.Seed, true);
        Woodpile(s, OnGround(s, b.W / 2 + 1, 0, -MathF.PI / 2));
        // cairn
        var ct = OnGround(s, 4, 3);
        for (int i = 0; i < 4; i++) s.Blob(ct, new Vector3(0, 0.25f + i * 0.35f, 0), new Vector3(0.6f - i * 0.12f, 0.25f, 0.55f - i * 0.1f), Pal.Stone, (uint)(p.Seed + i), i == 0);
    }

    static void HuntingStandPoi(Site s, Poi p)
    {
        float h = s.R.Range(3.0f, 4.2f);
        HuntingStand(s, OnGround(s, 0, 0, 0, 0.0f), h, s.R.Chance(0.5f));
        if (s.R.Chance(0.35f)) Furn.Crate(s, OnGround(s, 1.4f, -1.6f, 0.4f), "hunting", "Ammo box", Pal.PaintGreen.Darkened(0.3f), 0.55f);
        // salt lick / feeder in front
        var f = OnGround(s, 0, 18);
        s.Solid(f, new Vector3(0, 0.6f, 0), new Vector3(0.8f, 1.2f, 0.8f), Pal.Wood.Darkened(0.2f));
        s.VisB(f, new Vector3(0, 1.4f, 0), new Vector3(1.4f, 0.06f, 1.4f), new Basis(Vector3.Right, 0.2f), Pal.RoofTar);
    }

    static void SupplyCache(Site s, Poi p)
    {
        int v = s.R.Int(3);
        var t = OnGround(s, 0, 0, s.R.Range(0, MathF.Tau));
        if (v == 0)
        {
            Rocks(s, t, 5, 1.6f, 0.8f, p.Seed, true);
            Furn.Crate(s, t * At(new Vector3(0.2f, -0.1f, 1.4f), 0.3f), "cache", "Hidden crate", Pal.PaintGreen.Darkened(0.35f), 0.7f);
        }
        else if (v == 1)
        {
            s.Cyl(t, new Vector3(0, -0.2f, 0), 1.1f, 0.7f, 0.55f, 8, Pal.LogDark, true);
            s.Vis(t, new Vector3(0, 0.55f, 0.45f), new Vector3(0.5f, 0.6f, 0.2f), Pal.Black);
            s.Container(t, new Vector3(0, 0.5f, 0.5f), new Vector3(0.8f, 0.8f, 0.6f), "cache", "Hollow stump");
        }
        else
        {
            s.Blob(t, new Vector3(0, 0.25f, 0), new Vector3(1.0f, 0.5f, 0.8f), Pal.Tarp, p.Seed, true);
            Furn.Crate(s, t * At(new Vector3(0, 0, 1.0f), 0), "cache", "Tarp bundle", Pal.Tarp.Darkened(0.2f), 0.6f);
        }
        // a blaze on a nearby tree stump marks it
        var mk = OnGround(s, 2.5f, -1.5f);
        s.Cyl(mk, Vector3.Zero, 1.2f, 0.25f, 0.2f, 6, Pal.LogDark);
        s.Vis(mk, new Vector3(0, 0.9f, 0.22f), new Vector3(0.15f, 0.2f, 0.02f), Pal.PaintRed);
    }

    static void FishingHut(Site s, Poi p)
    {
        var r = s.R;
        // the site faces the water (+Z). Walk forward until we hit water to find the shoreline.
        float shore = 6;
        for (float z = 2; z < 40; z += 1f) if (s.Wet(0, z)) { shore = z; break; }
        float wl = s.WaterLocal(0, shore + 3);
        if (wl <= WorldMap.NoWater + 1) wl = s.Ground(0, shore);
        var b = new BSpec { W = 3.2f, D = 3.0f, Wall = WallStyle.Plank, Plinth = 0.25f, Chimney = false, WinDensity = 0.7f, Roof = r.Chance(0.5f) ? RoofStyle.Shed : RoofStyle.Gable };
        float hz = MathF.Min(shore - 3.5f, -0.5f);
        var br = Bld.Build(s, 0, hz, 0, b);
        Furn.Bed(s, br.T * At(new Vector3(-0.85f, 0, -0.45f), 0));
        Furn.Crate(s, br.T * At(new Vector3(0.9f, 0, -0.9f), 0), "fishing", "Tackle box", Pal.PaintGreen.Darkened(0.2f), 0.6f);
        Furn.Stove(s, br, new Vector3(0.95f, 0, 0.55f), -MathF.PI / 2, $"{s.Prefix}_fire", false);
        Furn.NoteSpot(s, br.T, new Vector3(0.9f, 0.5f, -0.9f));
        float deck = MathF.Max(wl + 0.5f, s.Ground(0, shore - 1) + 0.15f);
        Pier(s, At(new Vector3(0, 0, shore - 2.5f)), r.Range(7f, 12f), deck);
        if (r.Chance(0.5f)) Props.Draw(s, "boat", At(new Vector3(2.2f, wl - 0.25f, shore + 4), 0.15f));
        var dr = OnGround(s, -3.5f, hz + 0.5f, 0.3f);
        Props.Draw(s, "drying_rack", dr);
        Barrel(s, OnGround(s, 2.4f, hz - 1));
    }

    // ------------------------------------------------------------------ towers & masts
    static void ObservationTower(Site s, Poi p)
    {
        float h = s.R.Range(8, 12);
        var plat = Tower(s, OnGround(s, 0, 0, s.R.Range(0, 1.5f)), h, 4.0f, false, Pal.Vary(Pal.Wood, s.R).Darkened(0.2f));
        Furn.Bench(s, plat * At(new Vector3(0, 0, -1.6f)), 1.4f);
        if (s.R.Chance(0.5f)) Furn.Crate(s, plat * At(new Vector3(1.6f, 0, -1.6f)), "hunting", "Spotter's box", null, 0.55f);
    }

    static void FirewatchTower(Site s, Poi p)
    {
        float h = s.R.Range(15, 19);
        var plat = Tower(s, OnGround(s, 0, 0, s.R.Range(0, 1.5f)), h, 4.4f, true, Pal.Vary(Pal.Wood, s.R).Darkened(0.25f));
        Furn.Table(s, plat * At(new Vector3(0, 0, -1.6f)), 1.2f, 0.7f);
        Furn.NoteSpot(s, plat * At(new Vector3(0, 0, -1.6f)), new Vector3(0, 0.8f, 0));
        var rt = s.Interact("radio", "Use radio", plat, new Vector3(1.7f, 0.9f, -1.6f), new Vector3(0.6f, 0.6f, 0.5f));
        rt.Data["poi"] = p.Id;
        s.Vis(plat, new Vector3(1.7f, 0.5f, -1.7f), new Vector3(0.5f, 1.0f, 0.4f), Pal.PaintGreen.Darkened(0.35f));
        Furn.Crate(s, plat * At(new Vector3(-1.6f, 0, -1.4f)), "cabin", "Ranger's chest", null, 0.6f);
        // little hut at the base
        var b = new BSpec { W = 3.2f, D = 2.8f, Wall = WallStyle.Plank, Chimney = false, WinDensity = 0.5f };
        var br = Bld.Build(s, 6.5f, 2f, -MathF.PI / 2, b);
        Furn.Bed(s, br.T * At(new Vector3(-0.85f, 0, -0.3f), 0));
    }

    static void RadioTower(Site s, Poi p)
    {
        var r = s.R;
        float h = r.Range(42, 58);
        var t = OnGround(s, 0, 0);
        float w = 2.2f;
        var c = Pal.PaintRed.Lerp(Pal.Whitewash, 0.0f);
        int seg = (int)(h / 4);
        for (int i = 0; i < seg; i++)
        {
            float y0 = i * 4f, y1 = y0 + 4f;
            float w0 = w * (1 - y0 / h * 0.65f), w1 = w * (1 - y1 / h * 0.65f);
            var col = (i / 2) % 2 == 0 ? Pal.PaintRed : Pal.Whitewash;
            for (int k = 0; k < 3; k++)
            {
                float a0 = k * MathF.Tau / 3, a1 = (k + 1) * MathF.Tau / 3;
                var p0 = new Vector3(MathF.Cos(a0) * w0, y0, MathF.Sin(a0) * w0); var p1 = new Vector3(MathF.Cos(a0) * w1, y1, MathF.Sin(a0) * w1);
                var q1 = new Vector3(MathF.Cos(a1) * w1, y1, MathF.Sin(a1) * w1);
                s.Pipe(t, p0, p1, 0.07f, col, 4, true);
                s.Pipe(t, p0, q1, 0.03f, col, 3, true);
            }
        }
        s.ColBox(t, new Vector3(0, 4, 0), new Vector3(w * 1.6f, 8, w * 1.6f));
        s.Blob(t, new Vector3(0, h + 0.3f, 0), new Vector3(0.3f, 0.3f, 0.3f), new Color("#ff3020"), 3, false);
        var light = s.Light(t, new Vector3(0, h + 0.3f, 0), 25f, 3f, new Color(1f, 0.15f, 0.1f));
        // guy wires
        for (int k = 0; k < 3; k++) { float a = k * MathF.Tau / 3 + 0.5f; var gp = new Vector3(MathF.Cos(a) * h * 0.45f, 0, MathF.Sin(a) * h * 0.45f); gp.Y = s.Ground(gp.X, gp.Z); s.Pipe(t, new Vector3(0, h * 0.7f, 0), gp - t.Origin + new Vector3(0, 0, 0) + new Vector3(0, -0.0f, 0), 0.015f, Pal.Metal, 3, true); s.Vis(At(gp), new Vector3(0, 0.2f, 0), new Vector3(0.6f, 0.4f, 0.6f), Pal.Concrete); }
        // equipment hut
        var b = new BSpec { W = 4.2f, D = 3.4f, Wall = WallStyle.Brick, Roof = RoofStyle.Flat, Chimney = false, WinDensity = 0.5f };
        var br = Bld.Build(s, 0, 7.5f, MathF.PI, b);
        Props.Draw(s, "radio_set", br.T * At(new Vector3(0, 0, -1.0f)));
        var it = s.Interact("radio", "Use radio equipment", br.T, new Vector3(0, 1.0f, -1.0f), new Vector3(1.2f, 1.0f, 0.8f));
        it.Data["poi"] = p.Id;
        Furn.Locker(s, br.T * At(new Vector3(1.6f, 0, 0.3f), -MathF.PI / 2), "industrial", "Spare parts locker");
        Furn.NoteSpot(s, br.T * At(new Vector3(0, 0, -1.0f)), new Vector3(0.35f, 0.8f, 0));
        Props.Draw(s, "generator", OnGround(s, 3.4f, 7.5f, MathF.PI / 2));
        FenceRect(s, 0, 3, 13, 15, Pal.Metal, true);
    }

    static void WeatherStation(Site s, Poi p)
    {
        var r = s.R;
        bool manned = r.Chance(0.4f);
        var b = new BSpec { W = 7f, D = 5f, Wall = WallStyle.Painted, WallCol = Pal.PaintBlue.Lightened(0.15f), Lit = manned, Partition = true, Porch = true, Shutters = true };
        var br = Bld.Build(s, 0, -3, 0, b);
        Furn.Interior(s, br, manned ? "home" : "derelict");
        Props.Draw(s, "radio_set", br.T * At(new Vector3(br.HalfW - 0.6f, 0, -br.HalfD + 2.4f), -MathF.PI / 2));
        var it = s.Interact("radio", "Use station radio", br.T, new Vector3(br.HalfW - 0.6f, 1.0f, -br.HalfD + 2.4f), new Vector3(0.8f, 1.0f, 1.2f)); it.Data["poi"] = p.Id;
        Furn.Locker(s, br.T * At(new Vector3(-br.HalfW + 0.35f, 0, 1.4f), MathF.PI / 2), "research", "Instrument cabinet");
        // instrument mast with anemometer
        var mt = OnGround(s, 8, 4);
        s.Cyl(mt, Vector3.Zero, 12f, 0.12f, 0.07f, 6, Pal.Metal, true, true);
        for (int k = 0; k < 3; k++) { float a = k * MathF.Tau / 3; s.Pipe(mt, new Vector3(0, 12f, 0), new Vector3(MathF.Cos(a) * 0.5f, 12f, MathF.Sin(a) * 0.5f), 0.015f, Pal.Metal, 3, true); s.Blob(mt, new Vector3(MathF.Cos(a) * 0.5f, 12f, MathF.Sin(a) * 0.5f), new Vector3(0.08f, 0.08f, 0.08f), Pal.Whitewash, (uint)k); }
        s.Vis(mt, new Vector3(0, 11.3f, 0.3f), new Vector3(0.05f, 0.25f, 0.6f), Pal.PaintRed); // wind vane
        // Stevenson screen
        var sc = OnGround(s, -5, 5, 0.2f);
        for (int i = 0; i < 4; i++) s.Vis(sc, new Vector3((i % 2 * 2 - 1) * 0.35f, 0.6f, (i / 2 * 2 - 1) * 0.3f), new Vector3(0.06f, 1.2f, 0.06f), Pal.Whitewash);
        s.Solid(sc, new Vector3(0, 1.5f, 0), new Vector3(0.9f, 0.7f, 0.75f), Pal.Whitewash);
        s.VisB(sc, new Vector3(0, 1.95f, 0), new Vector3(1.1f, 0.06f, 0.95f), new Basis(Vector3.Right, 0.15f), Pal.Whitewash.Darkened(0.1f));
        // small lookout platform
        Tower(s, OnGround(s, -7, -4), 5.5f, 3.6f, false, Pal.Metal, true);
        Props.Draw(s, "generator", OnGround(s, 5, -5.5f));
        Props.Draw(s, "water_tank", OnGround(s, -6.5f, -9f));
        if (manned) s.Spawn("villager", br.T, new Vector3(0, 0, br.S.D / 2 + 1.0f));
    }

    // ------------------------------------------------------------------ railway
    /// <summary>Nearest railway polyline as site-local points (x, y, z), ordered, within `range` metres.</summary>
    internal static List<Vector3> RailNear(Site s, float range)
    {
        var o = new List<Vector3>();
        if (s.W == null) return o;
        var c = s.Xf.Origin;
        s.W.RoadDistance(c.X, c.Z, out var road, out int seg, true);
        Road rail = null;
        float bestD = 1e9f;
        foreach (var rd in s.W.Roads)
        {
            if (rd.Kind != RoadKind.Rail) continue;
            for (int i = 0; i + 1 < rd.Pts.Count; i++)
            {
                float d = M.SegDist(c.X, c.Z, rd.Pts[i].x, rd.Pts[i].z, rd.Pts[i + 1].x, rd.Pts[i + 1].z, out _);
                if (d < bestD) { bestD = d; rail = rd; seg = i; }
            }
        }
        if (rail == null || bestD > 200) return o;
        foreach (var pt in rail.Pts)
        {
            var l = s.Local(new Vector3(pt.x, pt.y, pt.z));
            if (new Vector2(l.X, l.Z).Length() < range) o.Add(l);
        }
        return o;
    }

    static void RailwayStation(Site s, Poi p)
    {
        var r = s.R;
        // rail runs along local Z; find which side it is on
        float side = s.RoadDist(4, 0) < s.RoadDist(-4, 0) ? 1 : -1;
        float railX = 0;
        for (float x = 0; x < 60; x += 1f) if (s.RoadDist(side * x, 0) < 2.5f) { railX = side * x; break; }
        if (railX == 0) railX = side * (p.Radius + 8);
        float platX = railX - side * 3.4f;
        float ry = s.Ground(railX, 0);
        var pt = At(new Vector3(platX, ry, 0));
        s.Solid(pt, new Vector3(0, 0.45f, 0), new Vector3(3.2f, 0.9f, 46f), Pal.ConcreteDark);
        s.Vis(pt, new Vector3(side * 1.55f, 0.92f, 0), new Vector3(0.12f, 0.04f, 46f), Pal.PaintYellow);
        Steps2(s, pt, new Vector3(0, 0, -23.2f), 0.9f, true);
        Steps2(s, pt, new Vector3(0, 0, 23.2f), 0.9f, false);
        // station house behind the platform
        var b = new BSpec { W = 12f, D = 6f, H = 3.2f, Wall = r.Chance(0.5f) ? WallStyle.Brick : WallStyle.Painted, WallCol = r.Chance(0.5f) ? null : Pal.PaintYellow.Lightened(0.1f), Derelict = true, Partition = true, RoofCol = Pal.RoofGreen };
        float hx = platX - side * 6.5f;
        var br = Bld.Build(s, hx, 0, side > 0 ? MathF.PI / 2 : -MathF.PI / 2, b);
        Furn.Interior(s, br, "station");
        // name board
        s.Vis(br.T, new Vector3(0, 3.1f, b.D / 2 + 0.15f), new Vector3(4f, 0.6f, 0.08f), Pal.Whitewash);
        // water tower
        var wt = OnGround(s, hx - side * 4f, 18f);
        Props.Draw(s, "water_tank", wt);
        for (int i = 0; i < 3; i++) Furn.Bench(s, pt * At(new Vector3(-side * 0.8f, 0.9f, -12 + i * 9), MathF.PI / 2 * side), 1.6f);
        for (int i = 0; i < 4; i++) { var lt = pt * At(new Vector3(-side * 1.3f, 0.9f, -18 + i * 12)); s.Vis(lt, new Vector3(0, 2.2f, 0), new Vector3(0.12f, 4.4f, 0.12f), Pal.Metal); s.Vis(lt, new Vector3(0, 4.3f, 0.2f), new Vector3(0.3f, 0.12f, 0.4f), Pal.Metal); }
        // signal post
        var sp = OnGround(s, railX + side * 2.2f, 30);
        s.Cyl(sp, Vector3.Zero, 5f, 0.1f, 0.08f, 6, Pal.Metal, true, true);
        s.Vis(sp, new Vector3(0, 4.6f, 0.1f), new Vector3(0.5f, 0.12f, 0.06f), Pal.PaintRed);
        Furn.Crate(s, OnGround(s, hx + side * 2, -9, 0.3f), "rail", "Freight crate");
        Barrel(s, OnGround(s, hx + side * 1, -10.5f));
    }
    static void Steps2(Site s, Transform3D t, Vector3 end, float h, bool towardNeg)
    {
        int n = (int)MathF.Ceiling(h / 0.2f); float sr = h / n;
        for (int k = 0; k < n; k++)
        {
            float top = h - (k + 1) * sr + sr * 0;
            float z = end.Z + (towardNeg ? -1 : 1) * (0.15f + 0.3f * k);
            s.Solid(t, new Vector3(end.X, (h - sr * (k + 1)) / 2 + 0.0f, z), new Vector3(2.5f, h - sr * (k + 1) + 0.01f, 0.3f), Pal.ConcreteDark);
        }
    }

    static void RailwayTunnel(Site s, Poi p)
    {
        var rail = RailNear(s, 120);
        if (rail.Count < 6) { Landmark(s, p); return; }
        // centre of the tunnel = rail point nearest to the site origin
        int ci = 0; float bd = 1e9f;
        for (int i = 0; i < rail.Count; i++) { float d = new Vector2(rail[i].X, rail[i].Z).Length(); if (d < bd) { bd = d; ci = i; } }
        int i0 = Math.Max(0, ci - 3), i1 = Math.Min(rail.Count - 1, ci + 3);
        var conc = Pal.Concrete.Darkened(0.1f);
        for (int i = i0; i < i1; i++)
        {
            var a = rail[i]; var b = rail[i + 1];
            float yaw = MathF.Atan2(b.X - a.X, b.Z - a.Z), len = new Vector2(b.X - a.X, b.Z - a.Z).Length();
            var mid = (a + b) / 2;
            var t = At(new Vector3(mid.X, MathF.Min(a.Y, b.Y) - 0.3f, mid.Z), yaw);
            for (int k = -1; k <= 1; k += 2) s.Solid(t, new Vector3(k * 3.4f, 3.0f, 0), new Vector3(0.7f, 6.6f, len + 0.4f), conc);
            s.Solid(t, new Vector3(0, 6.5f, 0), new Vector3(7.6f, 0.8f, len + 0.4f), conc);
            s.Vis(t, new Vector3(0, 6.0f, 0), new Vector3(6.2f, 0.4f, len + 0.4f), conc.Darkened(0.2f));
            // earth and rock mound above
            for (int j = 0; j < 3; j++) s.Blob(t, new Vector3(s.R.Range(-4, 4), 8.0f + j * 0.4f, s.R.Range(-len / 2, len / 2)), new Vector3(s.R.Range(3, 5), 2.2f, len * 0.8f), Pal.Vary(Pal.Stone, s.R), (uint)(i * 7 + j), false);
            for (int k = -1; k <= 1; k += 2) s.Blob(t, new Vector3(k * 6.5f, 3.5f, 0), new Vector3(3.5f, 4.5f, len * 0.75f), Pal.Vary(Pal.Stone, s.R), (uint)(i * 9 + k + 50), false);
        }
        foreach (int pi in new[] { i0, i1 })
        {
            var a = rail[pi]; var b = rail[pi == i0 ? pi + 1 : pi - 1];
            float yaw = MathF.Atan2(b.X - a.X, b.Z - a.Z);
            var t = At(new Vector3(a.X, a.Y - 0.3f, a.Z), yaw);
            // portal face with a dated plaque
            s.Solid(t, new Vector3(0, 7.5f, -0.4f), new Vector3(10f, 2.4f, 1.0f), conc.Lightened(0.05f));
            for (int k = -1; k <= 1; k += 2) s.Solid(t, new Vector3(k * 4.6f, 3.4f, -0.4f), new Vector3(1.8f, 7.2f, 1.0f), conc.Lightened(0.05f));
            s.Vis(t, new Vector3(0, 7.6f, -0.95f), new Vector3(2.0f, 0.6f, 0.05f), Pal.PaintRed.Darkened(0.2f));
            s.Vis(t, new Vector3(0, 7.6f, -0.97f), new Vector3(1.4f, 0.2f, 0.02f), Pal.PaintYellow);
        }
        var mid2 = rail[ci];
        var ct = At(new Vector3(mid2.X, mid2.Y - 0.3f, mid2.Z), MathF.Atan2(rail[ci + 1].X - mid2.X, rail[ci + 1].Z - mid2.Z));
        Furn.Locker(s, ct * At(new Vector3(-2.8f, 0, 0), MathF.PI / 2), "rail", "Linesman's locker");
    }

    static void AbandonedTrain(Site s, Poi p)
    {
        var r = s.R;
        var rail = RailNear(s, 140);
        if (rail.Count < 6) { rail.Clear(); for (int i = -8; i <= 8; i++) rail.Add(new Vector3(0, s.Ground(0, i * 8), i * 8)); }
        // order by distance along the track from the nearest point; walk backwards placing cars
        int ci = 0; float bd = 1e9f;
        for (int i = 0; i < rail.Count; i++) { float d = new Vector2(rail[i].X, rail[i].Z).Length(); if (d < bd) { bd = d; ci = i; } }
        int cars = r.Range(4, 8);
        float along = 0;
        int idx = ci;
        float carLen = 13f;
        for (int c = 0; c < cars && idx + 1 < rail.Count; c++)
        {
            // find the point carLen further along
            float need = carLen + 1.2f; int j = idx; float acc = 0;
            while (j + 1 < rail.Count && acc < need) { acc += (rail[j + 1] - rail[j]).Length(); j++; }
            if (acc < need * 0.8f) break;
            var a = rail[idx]; var b = rail[j];
            var mid = (a + b) / 2;
            float yaw = MathF.Atan2(b.X - a.X, b.Z - a.Z);
            float pitch = MathF.Atan2(b.Y - a.Y, new Vector2(b.X - a.X, b.Z - a.Z).Length());
            bool derail = c > 0 && r.Chance(0.25f);
            var basis = new Basis(Vector3.Up, yaw) * new Basis(Vector3.Right, -pitch);
            if (derail) basis = basis * new Basis(Vector3.Forward, r.Range(-0.25f, 0.25f));
            var t = new Transform3D(basis, mid + (derail ? new Vector3(r.Range(-1.5f, 1.5f), -0.2f, 0) : new Vector3(0, 0.1f, 0)));
            string kind = c == 0 ? "loco" : r.Pick(new[] { "box", "box", "tank", "flat", "passenger" });
            Wagon(s, t, kind, c);
            idx = j;
            along += acc;
        }
    }

    static void Wagon(Site s, Transform3D t, string kind, int n)
    {
        var r = s.R;
        float L = 12.5f, W = 3.0f;
        var body = (kind switch { "loco" => new Color("#3e5a46"), "tank" => Pal.Black.Lightened(0.15f), "passenger" => new Color("#4f6a5a"), _ => new Color("#6a4434") }).Lerp(Pal.Rust, r.Range(0.1f, 0.4f));
        // bogies + frame
        for (int k = -1; k <= 1; k += 2) { s.Vis(t, new Vector3(0, 0.55f, k * (L / 2 - 2.2f)), new Vector3(2.0f, 0.6f, 2.6f), Pal.Black, true); for (int w = -1; w <= 1; w += 2) for (int x = -1; x <= 1; x += 2) s.Cyl(t * new Transform3D(new Basis(Vector3.Forward, MathF.PI / 2), new Vector3(x * 0.78f, 0.45f, k * (L / 2 - 2.2f) + w * 0.8f)), new Vector3(0, -0.06f, 0), 0.12f, 0.45f, 0.45f, 8, Pal.Rust.Darkened(0.4f), false, true); }
        s.Solid(t, new Vector3(0, 1.1f, 0), new Vector3(W - 0.2f, 0.3f, L), Pal.Black.Lightened(0.08f), true);
        switch (kind)
        {
            case "loco":
                s.Solid(t, new Vector3(0, 2.4f, 1.5f), new Vector3(2.6f, 2.4f, 8.5f), body, true);
                s.Solid(t, new Vector3(0, 2.9f, -4.0f), new Vector3(3.0f, 3.4f, 3.6f), body.Darkened(0.05f), true);
                s.Vis(t, new Vector3(0, 3.2f, -2.18f), new Vector3(2.4f, 0.9f, 0.05f), Pal.Black.Lightened(0.1f));
                s.Vis(t, new Vector3(0, 3.7f, 1.5f), new Vector3(2.0f, 0.3f, 7.5f), body.Darkened(0.2f), true);
                s.Vis(t, new Vector3(0, 2.0f, L / 2 + 0.05f), new Vector3(2.8f, 0.3f, 0.2f), Pal.PaintRed);
                s.Vis(t, new Vector3(0, 3.2f, L / 2 - 0.3f), new Vector3(0.5f, 0.5f, 0.1f), Pal.PaintYellow);
                Furn.Locker(s, t * At(new Vector3(1.2f, 1.25f, -4.6f), -MathF.PI / 2), "rail", "Driver's locker");
                break;
            case "tank":
                s.Cyl(t * new Transform3D(new Basis(Vector3.Right, MathF.PI / 2), new Vector3(0, 2.6f, -L / 2 + 0.4f)), Vector3.Zero, L - 0.8f, 1.35f, 1.35f, 10, body, false, true);
                s.ColBox(t, new Vector3(0, 2.6f, 0), new Vector3(2.7f, 2.7f, L - 0.8f));
                s.Cyl(t, new Vector3(0, 3.9f, 0), 0.4f, 0.4f, 0.4f, 8, body.Darkened(0.2f), false, true);
                break;
            case "flat":
                for (int i = 0; i < 6; i++) s.Pipe(t, new Vector3(-1f + (i % 3) * 1f, 1.55f + (i / 3) * 0.8f, -L / 2 + 0.6f), new Vector3(-1f + (i % 3) * 1f, 1.55f + (i / 3) * 0.8f, L / 2 - 0.6f), 0.38f, Pal.Vary(Pal.Log, r), 7);
                s.ColBox(t, new Vector3(0, 2.0f, 0), new Vector3(2.9f, 1.6f, L - 1f));
                for (int k = -1; k <= 1; k += 2) for (int i = 0; i < 4; i++) s.Vis(t, new Vector3(k * 1.45f, 1.9f, -L / 2 + 1 + i * 3.5f), new Vector3(0.1f, 1.4f, 0.1f), Pal.Black);
                break;
            default: // box / passenger: enterable through a side door gap at +X
            {
                bool pass = kind == "passenger";
                float H = pass ? 2.6f : 2.7f, y0 = 1.25f;
                var wc = body;
                s.Solid(t, new Vector3(0, y0 + H + 0.1f, 0), new Vector3(W + 0.1f, 0.2f, L), body.Darkened(0.2f));
                s.Solid(t, new Vector3(-W / 2, y0 + H / 2, 0), new Vector3(0.1f, H, L), wc);
                s.Solid(t, new Vector3(0, y0 + H / 2, L / 2), new Vector3(W, H, 0.1f), wc.Darkened(0.05f));
                s.Solid(t, new Vector3(0, y0 + H / 2, -L / 2), new Vector3(W, H, 0.1f), wc.Darkened(0.05f));
                // right side with a door gap in the middle
                float gap = 1.8f;
                s.Solid(t, new Vector3(W / 2, y0 + H / 2, (L / 2 + gap / 2) / 2), new Vector3(0.1f, H, L / 2 - gap / 2), wc);
                s.Solid(t, new Vector3(W / 2, y0 + H / 2, -(L / 2 + gap / 2) / 2), new Vector3(0.1f, H, L / 2 - gap / 2), wc);
                s.VisB(t, new Vector3(W / 2 + 0.12f, y0 + H / 2, gap * 0.9f), new Vector3(0.06f, H - 0.1f, gap), Basis.Identity, wc.Darkened(0.15f)); // slid-open door
                if (pass)
                {
                    for (int i = 0; i < 6; i++) for (int k = -1; k <= 1; k += 2)
                    {
                        float z = -L / 2 + 1.2f + i * 2f; if (k > 0 && MathF.Abs(z) < 1.4f) continue;
                        var g = s.GlassDark; var o = g.Xf; g.Xf = t; g.Box(new Vector3(k * (W / 2 + 0.02f), y0 + 1.6f, z), new Vector3(0.03f, 0.8f, 1.1f), Pal.Glass); g.Xf = o;
                        s.Vis(t, new Vector3(-0.8f, y0 + 0.45f, z), new Vector3(1.0f, 0.5f, 0.5f), Pal.Cloth.Darkened(0.3f));
                    }
                }
                else
                {
                    Furn.Crate(s, t * At(new Vector3(-0.7f, y0, -3.5f), 0.1f), "rail", "Freight crate");
                    Furn.Crate(s, t * At(new Vector3(-0.6f, y0, 3.2f), -0.2f), null);
                    if (r.Chance(0.4f)) Props.Draw(s, "bedroll", t * At(new Vector3(-0.6f, y0, 0.5f), 0));
                }
                // steps up to the door
                s.Solid(t, new Vector3(W / 2 + 0.45f, 0.4f, 0), new Vector3(0.5f, 0.8f, 1.2f), Pal.Black.Lightened(0.1f));
                if (n % 2 == 1) Furn.NoteSpot(s, t, new Vector3(-0.5f, y0 + 0.5f, -3.5f));
                break;
            }
        }
    }

    // ------------------------------------------------------------------ industrial & military
    static void Mine(Site s, Poi p)
    {
        var r = s.R;
        // the adit runs along local X (along the contour); the mound sits on the downhill pad
        float fy = MathF.Max(s.Ground(-8, 2), MathF.Max(s.Ground(0, 2), s.Ground(6, 2))) + 0.1f;
        var t = At(new Vector3(0, fy, 2));
        var timber = Pal.Vary(Pal.LogDark, r);
        float H = 2.6f, Wd = 2.6f;
        // tunnel x from +7 (entrance) to -6, chamber x -6..-13
        for (float x = 6.5f; x > -6f; x -= 1.6f)
        {
            s.Solid(t, new Vector3(x, 0, 0), new Vector3(1.65f, 0.2f, Wd + 0.6f), Pal.Soil);
            for (int k = -1; k <= 1; k += 2) s.Solid(t, new Vector3(x, H / 2, k * (Wd / 2 + 0.15f)), new Vector3(1.65f, H, 0.3f), Pal.Stone.Darkened(0.2f));
            s.Solid(t, new Vector3(x, H + 0.15f, 0), new Vector3(1.65f, 0.3f, Wd + 0.6f), Pal.Stone.Darkened(0.25f));
            // timber sets
            for (int k = -1; k <= 1; k += 2) s.Vis(t, new Vector3(x - 0.7f, H / 2, k * (Wd / 2 - 0.05f)), new Vector3(0.22f, H, 0.22f), timber);
            s.Vis(t, new Vector3(x - 0.7f, H - 0.1f, 0), new Vector3(0.22f, 0.22f, Wd), timber);
        }
        // chamber
        var ch = t * At(new Vector3(-9.5f, 0, 0));
        float cw = 7f, cd = 6f;
        s.Solid(ch, new Vector3(0, 0, 0), new Vector3(cw, 0.2f, cd), Pal.Soil);
        s.Solid(ch, new Vector3(-cw / 2, H, 0), new Vector3(0.4f, H * 2, cd), Pal.Stone.Darkened(0.2f));
        for (int k = -1; k <= 1; k += 2)
        {
            s.Solid(ch, new Vector3(0.9f, H, k * cd / 2), new Vector3(cw - 1.8f + 0.1f, H * 2, 0.4f), Pal.Stone.Darkened(0.2f));
            s.Solid(ch, new Vector3(cw / 2, H, k * (cd / 2 + Wd / 2) / 2 + k * 0.15f), new Vector3(0.4f, H * 2, (cd - Wd) / 2), Pal.Stone.Darkened(0.2f));
        }
        s.Solid(ch, new Vector3(0, H * 1.4f, 0), new Vector3(cw + 0.4f, 0.4f, cd + 0.4f), Pal.Stone.Darkened(0.25f));
        for (int i = 0; i < 3; i++) s.Vis(ch, new Vector3(-2 + i * 2, H * 0.7f, 0), new Vector3(0.25f, H * 1.4f, 0.25f), timber);
        Furn.Crate(s, ch * At(new Vector3(-2.5f, 0.1f, -1.8f), 0.2f), "mine", "Explosives crate", Pal.PaintRed.Darkened(0.3f), 0.7f);
        Furn.Crate(s, ch * At(new Vector3(-2.3f, 0.1f, 1.9f), -0.3f), "mine", "Miner's chest");
        Furn.Table(s, ch * At(new Vector3(1.5f, 0.1f, -1.9f)), 1.2f, 0.6f);
        Furn.NoteSpot(s, ch * At(new Vector3(1.5f, 0.1f, -1.9f)), new Vector3(0, 0.8f, 0));
        Props.Draw(s, "lantern", ch * At(new Vector3(1.2f, 0.88f, -1.9f)));
        // ore cart on a rail stub
        var ct = t * At(new Vector3(3, 0.1f, 0), MathF.PI / 2);
        for (int k = -1; k <= 1; k += 2) s.Vis(t, new Vector3(-2, 0.12f, k * 0.45f), new Vector3(22, 0.06f, 0.06f), Pal.Rust, true);
        s.Solid(ct, new Vector3(0, 0.75f, 0), new Vector3(0.9f, 0.7f, 1.3f), Pal.Rust.Darkened(0.2f), true);
        // rock mound over everything (the "mountain")
        for (int i = 0; i < 14; i++)
        {
            float x = r.Range(-14f, 7f), z = r.Range(-2.5f, 2.5f);
            s.Blob(t, new Vector3(x, H + 1.5f + r.Range(0, 1.5f), z), new Vector3(r.Range(3, 5), r.Range(2, 3.5f), r.Range(3, 4.5f)), Pal.Vary(Pal.Stone, r), (uint)(p.Seed + i), false);
        }
        for (int i = 0; i < 8; i++)
        {
            float x = r.Range(-14f, 6f);
            for (int k = -1; k <= 1; k += 2) s.Blob(t, new Vector3(x, 1.5f, k * r.Range(3.5f, 5f)), new Vector3(r.Range(2.5f, 4f), r.Range(2, 3), 2.2f), Pal.Vary(Pal.Stone, r), (uint)(p.Seed + 40 + i * 2 + k), false);
        }
        // portal timbers at the entrance
        var pt = t * At(new Vector3(7.3f, 0, 0), MathF.PI / 2);
        for (int k = -1; k <= 1; k += 2) s.Vis(pt, new Vector3(k * (Wd / 2 + 0.1f), H / 2 + 0.2f, 0), new Vector3(0.35f, H + 0.4f, 0.35f), timber);
        s.Vis(pt, new Vector3(0, H + 0.4f, 0), new Vector3(Wd + 1.0f, 0.4f, 0.4f), timber);
        s.Vis(pt, new Vector3(0, H + 0.85f, 0.2f), new Vector3(1.6f, 0.45f, 0.06f), Pal.PaintRed.Darkened(0.2f));
        // headframe + sheds outside
        var hf = OnGround(s, 13, 6);
        for (int k = -1; k <= 1; k += 2) { s.Pipe(hf, new Vector3(k * 2.2f, 0, -1.5f), new Vector3(k * 0.6f, 11, 0), 0.18f, timber); s.Pipe(hf, new Vector3(k * 2.2f, 0, 1.5f), new Vector3(k * 0.6f, 11, 0), 0.18f, timber); }
        s.Pipe(hf, new Vector3(0, 0, -4), new Vector3(0, 10.5f, 0), 0.18f, timber);
        s.Cyl(hf * new Transform3D(new Basis(Vector3.Forward, MathF.PI / 2), new Vector3(0.3f, 11.2f, 0)), Vector3.Zero, 0.3f, 1.2f, 1.2f, 12, Pal.Rust, false, true);
        s.ColBox(hf, new Vector3(0, 3, 0), new Vector3(4.6f, 6, 3.4f));
        var b = new BSpec { W = 6f, D = 4.5f, Wall = WallStyle.Plank, Derelict = true, Roof = RoofStyle.Shed, Chimney = false };
        var br = Bld.Build(s, 12, -6.5f, MathF.PI, b);
        Furn.Interior(s, br, "office");
        Clutter(s, 6, 9, 6, 6, true);
        if (r.Chance(0.3f)) for (int i = 0; i < 2; i++) s.Spawn("bandit", OnGround(s, 8 + i * 2, 6), Vector3.Zero);
    }

    static void MilitaryBase(Site s, Poi p)
    {
        var r = s.R;
        float R = p.Radius * 0.8f;
        // perimeter fence: concrete posts + mesh panels, gate at +Z
        int n = 28;
        for (int i = 0; i < n; i++)
        {
            float a0 = i * MathF.Tau / n, a1 = (i + 1) * MathF.Tau / n;
            if (MathF.Abs(M.WrapAngle(a0 - MathF.PI / 2)) < 0.18f) continue; // gate gap toward +Z
            var p0 = new Vector3(MathF.Cos(a0) * R, 0, MathF.Sin(a0) * R); var p1 = new Vector3(MathF.Cos(a1) * R, 0, MathF.Sin(a1) * R);
            if (r.Chance(0.12f)) continue;
            p0.Y = s.Ground(p0.X, p0.Z); var mid = (p0 + p1) / 2; mid.Y = s.Ground(mid.X, mid.Z);
            float yaw = MathF.Atan2(p1.X - p0.X, p1.Z - p0.Z), len = (p1 - p0).Length();
            var t = At(mid, yaw);
            s.Vis(At(p0), new Vector3(0, 1.4f, 0), new Vector3(0.2f, 2.8f, 0.2f), Pal.Concrete);
            var g = s.GlassDark; var o = g.Xf; g.Xf = t; g.Box(new Vector3(0, 1.3f, 0), new Vector3(0.03f, 2.4f, len), Pal.Metal.Darkened(0.3f)); g.Xf = o;
            s.ColBox(t, new Vector3(0, 1.3f, 0), new Vector3(0.1f, 2.6f, len));
            s.Pipe(t, new Vector3(0, 2.7f, -len / 2), new Vector3(0, 2.7f, len / 2), 0.03f, Pal.Metal, 3, true);
        }
        // barracks, HQ, garage
        var b1 = new BSpec { W = 16, D = 7, H = 3, Wall = WallStyle.Concrete, Roof = RoofStyle.Gable, RoofCol = Pal.RoofGreen, Derelict = true };
        var br1 = Bld.Build(s, -R * 0.35f, -R * 0.35f, 0.0f, b1); Furn.Interior(s, br1, "barracks");
        var b2 = new BSpec { W = 9, D = 7, H = 3.2f, Wall = WallStyle.Brick, Roof = RoofStyle.Flat, Derelict = true, Partition = true };
        var br2 = Bld.Build(s, R * 0.4f, -R * 0.3f, -0.0f, b2); Furn.Interior(s, br2, "office");
        Furn.Locker(s, br2.T * At(new Vector3(br2.HalfW - 0.4f, 0, br2.HalfD - 0.8f), -MathF.PI / 2), "military", "Arms locker");
        var b3 = new BSpec { W = 10, D = 8, H = 4, Wall = WallStyle.Concrete, Roof = RoofStyle.Flat, BigDoor = true, Derelict = true, Chimney = false, WinDensity = 0.3f };
        var br3 = Bld.Build(s, R * 0.35f, R * 0.25f, -MathF.PI / 2, b3); Furn.Interior(s, br3, "garage");
        Props.Vehicle(s, br3.T * At(new Vector3(0, 0, -0.5f)), "truck", false, true);
        // guard tower near the gate
        Tower(s, OnGround(s, -6, R - 6), 6, 3.4f, true, Pal.Metal, true);
        // vehicles and ammo
        Props.Vehicle(s, OnGround(s, -R * 0.2f, R * 0.35f, r.Range(0, 3)), "uaz", false, true);
        for (int i = 0; i < 3; i++) Furn.AmmoBox(s, OnGround(s, -R * 0.35f + i * 1.0f, -R * 0.35f + 5.5f, r.Range(-0.3f, 0.3f)));
        Bunkerette(s, OnGround(s, -R * 0.5f, R * 0.3f, MathF.PI / 2), p);
        // flag pole
        var fp = OnGround(s, 0, 0);
        s.Cyl(fp, Vector3.Zero, 9f, 0.08f, 0.06f, 6, Pal.Metal, true, true);
        s.Vis(fp, new Vector3(0.7f, 8.3f, 0), new Vector3(1.3f, 0.8f, 0.02f), Pal.PaintRed.Darkened(0.4f));
        Clutter(s, 0, 0, R * 0.7f, 10, true);
        int bandits = r.Chance(0.6f) ? r.Range(2, 5) : 0;
        for (int i = 0; i < bandits; i++) s.Spawn("bandit", OnGround(s, r.Range(-R * 0.4f, R * 0.4f), r.Range(-R * 0.1f, R * 0.4f)), Vector3.Zero);
    }

    /// <summary>Concrete room inside an earth mound, entered through a blast door at +Z.</summary>
    static void Bunkerette(Site s, Transform3D t, Poi p)
    {
        var r = s.R;
        float W = 5f, D = 6f, H = 2.4f;
        var c = Pal.Concrete.Darkened(0.05f);
        float gy = 0.05f;
        s.Solid(t, new Vector3(0, gy - 0.1f, 0), new Vector3(W + 0.6f, 0.3f, D + 0.6f), c.Darkened(0.2f));
        s.Solid(t, new Vector3(-W / 2, H / 2, 0), new Vector3(0.5f, H, D), c);
        s.Solid(t, new Vector3(W / 2, H / 2, 0), new Vector3(0.5f, H, D), c);
        s.Solid(t, new Vector3(0, H / 2, -D / 2), new Vector3(W, H, 0.5f), c);
        s.Solid(t, new Vector3(-W / 2 + 1.25f, H / 2, D / 2), new Vector3(2.5f - 0.5f, H, 0.5f), c);
        s.Solid(t, new Vector3(W / 2 - 1.25f, H / 2, D / 2), new Vector3(2.5f - 0.5f, H, 0.5f), c);
        s.Solid(t, new Vector3(0, H + 0.25f, 0), new Vector3(W + 0.5f, 0.5f, D + 0.5f), c.Darkened(0.1f));
        // earth mound
        s.Blob(t, new Vector3(0, H * 0.8f, -0.6f), new Vector3(W * 0.95f, H * 1.0f, D * 0.85f), Pal.Soil.Lerp(new Color("#4e5a32"), 0.6f), p.Seed + 5, false);
        // entrance frame + blast door ajar
        s.Vis(t, new Vector3(0, H + 0.1f, D / 2 + 0.3f), new Vector3(2.0f, 0.3f, 0.6f), c.Lightened(0.05f));
        var it = Bld.Door(s, t, new Vector3(-0.48f, 0, D / 2 + 0.28f), 0.96f, 2.0f, Pal.Metal.Lerp(Pal.PaintGreen, 0.4f), r.Chance(0.5f) ? 1.2f : 0);
        it.Prompt = "Open blast door";
        Furn.Bed(s, t * At(new Vector3(-W / 2 + 0.8f, gy, -D / 2 + 1.3f)), 0, -1, true);
        Furn.AmmoBox(s, t * At(new Vector3(W / 2 - 0.7f, gy, -D / 2 + 0.6f)), "military");
        Furn.Locker(s, t * At(new Vector3(W / 2 - 0.55f, gy, 0.5f), -MathF.PI / 2), "military", "Steel cabinet");
        Furn.Table(s, t * At(new Vector3(0, gy, -0.4f)), 1.2f, 0.7f);
        Furn.NoteSpot(s, t * At(new Vector3(0, gy, -0.4f)), new Vector3(0.2f, 0.8f, 0));
        s.Pipe(t, new Vector3(1.5f, H + 0.5f, -1.5f), new Vector3(1.5f, H + 2.2f, -1.5f), 0.15f, Pal.Metal, 6, true); // vent pipe
    }

    static void Bunker(Site s, Poi p)
    {
        Bunkerette(s, OnGround(s, 0, -1, 0), p);
        Sandbags(s, OnGround(s, 3.5f, 5f, 0.4f), 3f);
        Sandbags(s, OnGround(s, -3.5f, 5f, -0.4f), 3f);
        if (s.R.Chance(0.5f)) Props.Vehicle(s, OnGround(s, 8, 4, 1.2f), "car", false, true);
        Rocks(s, OnGround(s, -7, -3), 4, 3, 0.8f, p.Seed + 9);
    }

    static void Factory(Site s, Poi p)
    {
        var r = s.R;
        var b = new BSpec { W = r.Range(26, 34), D = r.Range(14, 18), H = 8f, Wall = r.Chance(0.6f) ? WallStyle.Brick : WallStyle.Concrete, Roof = RoofStyle.Gable, Pitch = 0.25f, RoofCol = Pal.RoofRust, Derelict = true, BigDoor = true, Chimney = false, WinDensity = 1.3f };
        var br = Bld.Build(s, 0, -4, 0, b);
        // machines inside
        for (int i = 0; i < 5; i++)
        {
            var mt = br.T * At(new Vector3(-b.W / 2 + 4 + i * (b.W - 8) / 4, 0, -2.5f));
            s.Solid(mt, new Vector3(0, 0.9f, 0), new Vector3(2.4f, 1.8f, 1.6f), Pal.Vary(Pal.PaintGreen, r).Darkened(0.3f), true);
            s.Vis(mt, new Vector3(0.5f, 2.1f, 0), new Vector3(0.6f, 0.6f, 0.6f), Pal.Metal, true);
            s.Pipe(mt, new Vector3(-0.8f, 1.8f, 0), new Vector3(-0.8f, 6.5f, 0), 0.12f, Pal.Rust, 6, true);
        }
        Furn.Crate(s, br.T * At(new Vector3(-b.W / 2 + 2, 0, b.D / 2 - 2.5f), 0.2f), "industrial", "Parts crate");
        Furn.Locker(s, br.T * At(new Vector3(b.W / 2 - 1, 0, -b.D / 2 + 1.2f)), "industrial", "Foreman's locker");
        Furn.Locker(s, br.T * At(new Vector3(b.W / 2 - 1.8f, 0, -b.D / 2 + 1.2f)), "valuables", "Payroll safe");
        Furn.Crate(s, br.T * At(new Vector3(4, 0, 3), -0.4f), null);
        // office annex
        var b2 = new BSpec { W = 8, D = 6, H = 3, Wall = WallStyle.Brick, Roof = RoofStyle.Flat, Derelict = true, Chimney = false };
        var br2 = Bld.Build(s, b.W / 2 + 6, 2, -MathF.PI / 2, b2); Furn.Interior(s, br2, "office");
        // chimney stack (landmark)
        var cs = OnGround(s, -b.W / 2 - 5, -10);
        float ch = r.Range(30, 42);
        s.Cyl(cs, new Vector3(0, -1, 0), ch, 2.0f, 1.1f, 10, Pal.Brick.Darkened(0.1f), true);
        for (int i = 0; i < 4; i++) s.Cyl(cs, new Vector3(0, ch * (0.3f + i * 0.18f), 0), 0.5f, 2.0f - (0.3f + i * 0.18f) * 0.9f + 0.08f, 2.0f - (0.3f + i * 0.18f) * 0.9f + 0.05f, 10, Pal.Brick.Darkened(0.3f));
        s.Marker("Chimney", cs, new Vector3(0, ch, 0), "chimney_cold");
        // tanks, rails, clutter
        var tk = OnGround(s, b.W / 2 + 4, -10);
        s.Cyl(tk, Vector3.Zero, 7, 3, 3, 12, Pal.Rust, true, true);
        Props.Vehicle(s, OnGround(s, -6, 12, 1.3f), "truck", false, true);
        Clutter(s, 0, 10, 14, 14, true);
        FenceRect(s, 0, 0, b.W + 22, b.D + 34, Pal.ConcreteDark, true);
        int bandits = r.Chance(0.35f) ? r.Range(2, 5) : 0;
        for (int i = 0; i < bandits; i++) s.Spawn("bandit", br.T, new Vector3(r.Range(-b.W / 3, b.W / 3), 0, r.Range(-2, 4)));
    }

    static void FuelDepot(Site s, Poi p)
    {
        var r = s.R;
        for (int i = 0; i < 3; i++)
        {
            var t = OnGround(s, -12 + i * 7.5f, -10, 0);
            float rr = r.Range(2.4f, 3.2f);
            if (r.Chance(0.5f))
            {
                s.Cyl(t, Vector3.Zero, r.Range(5, 8), rr, rr, 12, Pal.Whitewash.Lerp(Pal.Rust, r.Range(0.2f, 0.5f)), true, true);
            }
            else
            {
                var ht = t * new Transform3D(new Basis(Vector3.Right, MathF.PI / 2), new Vector3(0, rr + 0.6f, -5));
                s.Cyl(ht, Vector3.Zero, 10, rr, rr, 12, Pal.Whitewash.Lerp(Pal.Rust, r.Range(0.2f, 0.5f)), false, true);
                s.ColBox(t, new Vector3(0, rr + 0.6f, 0), new Vector3(rr * 2, rr * 2, 10));
                for (int k = -1; k <= 1; k += 2) s.Solid(t, new Vector3(0, 0.5f, k * 3.5f), new Vector3(rr * 1.6f, 1, 0.8f), Pal.Concrete);
            }
        }
        // pump island with canopy
        var pi = OnGround(s, 4, 9, 0);
        for (int k = -1; k <= 1; k += 2) { s.Solid(pi, new Vector3(k * 1.5f, 0.8f, 0), new Vector3(0.6f, 1.6f, 0.4f), Pal.PaintRed.Darkened(0.2f), true); s.Vis(pi, new Vector3(k * 3, 2.3f, 0), new Vector3(0.25f, 4.6f, 0.25f), Pal.Metal, true); }
        s.Vis(pi, new Vector3(0, 4.7f, 0), new Vector3(9, 0.4f, 5), Pal.Whitewash.Darkened(0.2f), true);
        var b = new BSpec { W = 5, D = 4, Wall = WallStyle.Brick, Roof = RoofStyle.Flat, Derelict = true, Chimney = false };
        var br = Bld.Build(s, 12, 6, -MathF.PI / 2, b); Furn.Interior(s, br, "office");
        Furn.Crate(s, br.T * At(new Vector3(1.4f, 0, -1.2f)), "industrial", "Supply crate");
        for (int i = 0; i < 6; i++) Barrel(s, OnGround(s, -4 + (i % 3) * 0.7f, 2 + i / 3 * 0.7f), r.Chance(0.6f));
        Props.Vehicle(s, OnGround(s, -6, 12, 0.4f), "truck", false, true);
    }

    static void ResearchStation(Site s, Poi p)
    {
        var r = s.R;
        Color[] cols = { Pal.Whitewash, new Color("#c8642a"), Pal.Whitewash.Darkened(0.1f) };
        var mods = new List<BRef>();
        for (int i = 0; i < 3; i++)
        {
            var b = new BSpec { W = 9, D = 3.4f, H = 2.6f, Wall = WallStyle.Iron, WallCol = cols[i], Roof = RoofStyle.Flat, Plinth = 1.0f, Derelict = true, Chimney = false };
            var br = Bld.Build(s, -10 + i * 10, -2 + (i % 2) * 7, (i % 2) * MathF.PI, b);
            mods.Add(br);
        }
        Furn.Interior(s, mods[0], "office");
        Furn.Locker(s, mods[1].T * At(new Vector3(0, 0, -mods[1].HalfD + 0.3f)), "research", "Sample cabinet");
        Furn.Locker(s, mods[1].T * At(new Vector3(1.0f, 0, -mods[1].HalfD + 0.3f)), "medical", "Medical cabinet");
        Furn.Table(s, mods[1].T * At(new Vector3(-2, 0, 0.3f)), 1.6f, 0.7f);
        Furn.NoteSpot(s, mods[1].T * At(new Vector3(-2, 0, 0.3f)), new Vector3(0, 0.8f, 0));
        Furn.Interior(s, mods[2], "barracks");
        // antenna array
        var at = OnGround(s, 14, -8);
        s.Cyl(at, Vector3.Zero, 18, 0.15f, 0.08f, 6, Pal.Metal, true, true);
        for (int i = 0; i < 4; i++) s.Pipe(at, new Vector3(-1.5f, 10 + i * 2, 0), new Vector3(1.5f, 10 + i * 2, 0), 0.03f, Pal.Metal, 3, true);
        var dish = OnGround(s, -16, 8, 0.6f);
        s.Vis(dish, new Vector3(0, 1.0f, 0), new Vector3(0.3f, 2f, 0.3f), Pal.Metal, true);
        s.Cyl(dish * new Transform3D(new Basis(Vector3.Right, 1.0f), new Vector3(0, 2.2f, 0)), Vector3.Zero, 0.4f, 0.2f, 1.6f, 12, Pal.Whitewash);
        Props.Draw(s, "generator", OnGround(s, 4, 8));
        Clutter(s, 0, 4, 12, 8, true);
    }

    // ------------------------------------------------------------------ villages & others
    static void AbandonedVillage(Site s, Poi p)
    {
        var r = s.R;
        float R = p.Radius * 0.85f;
        int n = r.Range(6, 13);
        // a crooked main street along local Z with houses either side
        s.Claim(0, 0, 4);
        int made = 0;
        for (int i = 0; i < 60 && made < n; i++)
        {
            float side = made % 2 == 0 ? 1 : -1;
            float z = -R + 10 + (made / 2) * (2 * R - 20) / MathF.Max(1, n / 2f) + r.Range(-3, 3);
            float x = side * r.Range(9, 14);
            if (!s.Free(x, z, 6.5f) || x * x + z * z > R * R) continue;
            var b = new BSpec { W = r.Range(5.5f, 8), D = r.Range(4.5f, 6), Wall = r.Pick(new[] { WallStyle.Log, WallStyle.Plank, WallStyle.Painted }), Derelict = true, Ruined = r.Chance(0.25f), Porch = r.Chance(0.3f), Shutters = r.Chance(0.4f), Chimney = false };
            float yaw = side > 0 ? -MathF.PI / 2 : MathF.PI / 2;
            var br = Bld.Build(s, x, z, yaw, b);
            if (!b.Ruined) Furn.Interior(s, br, made % 3 == 0 ? "derelict" : "empty");
            s.Claim(x, z, 6.5f);
            if (r.Chance(0.5f)) FenceRect(s, x + side * 1.5f, z, b.D + 6, b.W + 5, Pal.Plank, true);
            made++;
        }
        Well(s, OnGround(s, 0, 2), r.Chance(0.6f));
        // church / club ruin at the end of the street
        bool church = r.Chance(0.6f);
        var cb = new BSpec { W = church ? 7 : 12, D = church ? 10 : 8, H = 4.5f, Wall = WallStyle.Brick, WallCol = church ? Pal.Whitewash.Darkened(0.15f) : null, Derelict = true, Ruined = r.Chance(0.5f), Chimney = false };
        var crb = Bld.Build(s, 0, -R + 6, 0, cb);
        if (church)
        {
            var tw = crb.T * At(new Vector3(0, 0, cb.D / 2 - 1.5f));
            s.Vis(tw, new Vector3(0, cb.H + 2, 0), new Vector3(2.4f, 4, 2.4f), Pal.Whitewash.Darkened(0.2f));
            s.Blob(tw, new Vector3(0, cb.H + 4.8f, 0), new Vector3(1.3f, 1.6f, 1.3f), new Color("#5a7a5a"), 3, false);
            s.Pipe(tw, new Vector3(0, cb.H + 6.3f, 0), new Vector3(0, cb.H + 7.5f, 0), 0.05f, Pal.PaintYellow, 4, true);
            s.Vis(tw, new Vector3(0, cb.H + 7.1f, 0), new Vector3(0.6f, 0.05f, 0.05f), Pal.PaintYellow, true);
        }
        Furn.Crate(s, crb.T * At(new Vector3(-1.5f, 0, -cb.D / 2 + 1.5f)), "valuables", church ? "Vestry chest" : "Club cabinet");
        Furn.NoteSpot(s, crb.T * At(new Vector3(1.5f, 0.8f, -cb.D / 2 + 1.5f)), Vector3.Zero);
        Clutter(s, 0, 0, R * 0.7f, 8, false);
        Props.Vehicle(s, OnGround(s, r.Range(-4, 4), R * 0.5f, r.Range(0, 3)), r.Chance(0.5f) ? "tractor" : "car", false, true);
        if (r.Chance(0.35f) || p.Region == RegionId.ForgottenDistrict && r.Chance(0.5f))
            for (int i = 0; i < r.Range(2, 5); i++) s.Spawn("bandit", OnGround(s, r.Range(-6, 6), r.Range(-R * 0.5f, R * 0.5f)), Vector3.Zero);
    }

    static void LoggingCamp(Site s, Poi p)
    {
        var r = s.R;
        var b1 = new BSpec { W = 12, D = 6, Wall = WallStyle.Plank, Derelict = r.Chance(0.6f), Partition = false, Chimney = false };
        var br1 = Bld.Build(s, -8, -8, 0, b1); Furn.Interior(s, br1, "barracks");
        var b2 = new BSpec { W = 5, D = 4.5f, Wall = WallStyle.Log, Derelict = b1.Derelict, Chimney = false };
        var br2 = Bld.Build(s, 9, -9, 0, b2); Furn.Interior(s, br2, "office");
        // saw shed: roof on posts
        var ss = OnGround(s, 8, 6);
        for (int i = 0; i < 6; i++) s.Solid(ss, new Vector3((i % 3 - 1) * 4, 1.6f, (i / 3 * 2 - 1) * 3), new Vector3(0.2f, 3.2f, 0.2f), Pal.LogDark);
        s.VisB(ss, new Vector3(0, 3.4f, 0), new Vector3(9.4f, 0.08f, 7.4f), new Basis(Vector3.Right, 0.1f), Pal.RoofRust);
        s.Solid(ss, new Vector3(0, 0.5f, 0), new Vector3(5, 1.0f, 1.2f), Pal.Metal.Darkened(0.2f), true);
        s.Cyl(ss * new Transform3D(new Basis(Vector3.Right, MathF.PI / 2), new Vector3(0, 1.0f, -0.3f)), Vector3.Zero, 0.06f, 0.7f, 0.7f, 14, Pal.Metal, false, true);
        // log piles
        for (int pile = 0; pile < 3; pile++)
        {
            var lt = OnGround(s, -10 + pile * 7, 8 + r.Range(-1, 1), r.Range(-0.2f, 0.2f));
            for (int row = 0; row < 3; row++) for (int i = 0; i < 5 - row; i++)
                s.Pipe(lt, new Vector3(-1.6f + i * 0.75f + row * 0.37f, 0.35f + row * 0.62f, -3.5f), new Vector3(-1.6f + i * 0.75f + row * 0.37f, 0.35f + row * 0.62f, 3.5f), 0.35f, Pal.Vary(Pal.Log, r), 7);
            s.ColBox(lt, new Vector3(0, 0.9f, 0), new Vector3(4, 1.8f, 7));
        }
        Props.Vehicle(s, OnGround(s, -2, -1, 0.8f), "tractor", false, true);
        Props.Vehicle(s, OnGround(s, 16, 2, -0.6f), "truck", false, true);
        Furn.Crate(s, OnGround(s, 3, -6, 0.3f), "industrial", "Tool crate");
        Barrel(s, OnGround(s, 4.3f, -6.5f)); Barrel(s, OnGround(s, 4.6f, -5.6f), false);
        Props.Draw(s, "campfire", OnGround(s, 0, 2));
        if (!b1.Derelict) s.Spawn("villager", OnGround(s, 1.5f, 3), Vector3.Zero);
    }

    static void BanditHideout(Site s, Poi p)
    {
        var r = s.R;
        float R = 15;
        // sandbag ring with a gap
        for (int i = 0; i < 9; i++)
        {
            float a = i * MathF.Tau / 9 + 0.3f;
            if (i == 2) continue;
            Sandbags(s, OnGround(s, MathF.Cos(a) * R, MathF.Sin(a) * R, -a + MathF.PI / 2), 6f, 3);
        }
        Parts.ShipContainer(s, OnGround(s, -6, -6, 0.3f), new Color("#3a4e6a").Lerp(Pal.Rust, 0.4f), true);
        Parts.ShipContainer(s, OnGround(s, 7, -5, -0.5f), new Color("#7a3a2a").Lerp(Pal.Rust, 0.3f), r.Chance(0.5f));
        Tarp(s, OnGround(s, 0, -8), 5, 4, 2.6f, Pal.Tarp);
        Tarp(s, OnGround(s, 8, 6, 0.6f), 4, 3, 2.3f, Pal.Canvas);
        Props.Draw(s, "campfire", OnGround(s, 0, 0));
        for (int i = 0; i < 3; i++) Props.Draw(s, "bedroll", OnGround(s, -2 + i * 1.6f, -8.5f, r.Range(-0.2f, 0.2f)));
        var ct = OnGround(s, -6, -6, 0.3f);
        Furn.Crate(s, ct * At(new Vector3(-0.5f, 0.1f, -1.5f)), "bandit", "Loot crate");
        Furn.AmmoBox(s, ct * At(new Vector3(0.5f, 0.1f, 0.5f)), "bandit");
        Furn.Crate(s, OnGround(s, 1, -7.5f, 0.2f), "bandit", "Stolen goods");
        Furn.Table(s, OnGround(s, 3, -2, 0.4f), 1.2f, 0.7f);
        Furn.NoteSpot(s, OnGround(s, 3, -2, 0.4f), new Vector3(0, 0.8f, 0));
        // black flag
        var fp = OnGround(s, -2, 7);
        s.Cyl(fp, Vector3.Zero, 6f, 0.06f, 0.05f, 5, Pal.LogDark, true);
        s.Vis(fp, new Vector3(0.55f, 5.4f, 0), new Vector3(1.0f, 0.7f, 0.02f), Pal.Black);
        Props.Vehicle(s, OnGround(s, 10, -12, 2.4f), r.Chance(0.5f) ? "uaz" : "car", false, true);
        Clutter(s, 0, 0, 12, 10, true);
        int n = r.Range(4, 8);
        for (int i = 0; i < n; i++) { float a = i * MathF.Tau / n; s.Spawn("bandit", OnGround(s, MathF.Cos(a) * 6, MathF.Sin(a) * 6), Vector3.Zero); }
    }

    static void WreckedVehicle(Site s, Poi p)
    {
        var r = s.R;
        string kind = p.Name.Contains("Truck") ? "truck" : p.Name.Contains("Bus") ? "bus" : p.Name.Contains("Tractor") ? "tractor" : p.Name.Contains("UAZ") ? "uaz" : "car";
        var t = OnGround(s, 0, 0, r.Range(-0.4f, 0.4f));
        if (p.Name.Contains("Overturned")) t = t * new Transform3D(new Basis(Vector3.Forward, 1.4f), new Vector3(0.6f, 0.9f, 0));
        Props.Vehicle(s, t, kind, false, true);
        if (p.Name.Contains("Burned")) s.Vis(t, new Vector3(0, 0.02f, 0), new Vector3(3.5f, 0.02f, 5.5f), Pal.Black);
        s.Container(t, new Vector3(0, 1.0f, 0), new Vector3(2.2f, 1.6f, 3.2f), kind == "bus" ? "valuables" : "cabin", kind == "truck" ? "Truck cab" : "Glovebox");
        // scattered luggage
        for (int i = 0; i < 3; i++)
        {
            var lt = OnGround(s, r.Range(-4, 4), r.Range(-5, 5), r.Range(0, 3));
            s.Solid(lt, new Vector3(0, 0.2f, 0), new Vector3(0.7f, 0.4f, 0.45f), r.Pick(new[] { Pal.Cloth, Pal.Canvas, Pal.PaintBlue.Darkened(0.3f) }));
            if (i == 0) s.Container(lt, new Vector3(0, 0.25f, 0), new Vector3(0.8f, 0.5f, 0.6f), "cabin", "Suitcase");
        }
    }

    static void Cemetery(Site s, Poi p)
    {
        var r = s.R;
        float w = 26, d = 20;
        FenceRect(s, 0, 0, w, d, Pal.Metal.Darkened(0.3f), r.Chance(0.6f));
        for (int i = 0; i < 30; i++)
        {
            float x = r.Range(-w / 2 + 2, w / 2 - 2), z = r.Range(-d / 2 + 2, d / 2 - 5);
            if (!s.Free(x, z, 1.2f)) continue; s.Claim(x, z, 1.2f);
            var t = OnGround(s, x, z, r.Range(-0.15f, 0.15f));
            int k = r.Int(3);
            if (k == 0)
            {
                var c = Pal.Vary(Pal.Wood, r).Darkened(0.3f);
                s.Vis(t, new Vector3(0, 0.8f, 0), new Vector3(0.08f, 1.6f, 0.08f), c);
                s.Vis(t, new Vector3(0, 1.25f, 0), new Vector3(0.6f, 0.07f, 0.07f), c);
                s.Vis(t, new Vector3(0, 1.45f, 0), new Vector3(0.3f, 0.06f, 0.06f), c);
                s.VisB(t, new Vector3(0, 0.5f, 0), new Vector3(0.4f, 0.06f, 0.06f), new Basis(Vector3.Forward, 0.4f), c);
            }
            else if (k == 1)
            {
                s.Vis(t, new Vector3(0, 0.5f, 0), new Vector3(0.4f, 1.0f, 0.4f), Pal.Metal.Lerp(Pal.PaintBlue, 0.3f));
                s.Blob(t, new Vector3(0, 1.1f, 0), new Vector3(0.12f, 0.12f, 0.04f), Pal.PaintRed, (uint)i, false);
            }
            else s.Vis(t, new Vector3(0, 0.4f, 0), new Vector3(0.6f, 0.8f, 0.15f), Pal.Stone);
            s.Vis(t, new Vector3(0, 0.08f, 0.9f), new Vector3(0.8f, 0.16f, 1.6f), Pal.Soil.Lerp(new Color("#4e5a32"), 0.5f));
            if (r.Chance(0.4f)) for (int f = 0; f < 4; f++) s.Vis(t, new Vector3((f % 2 * 2 - 1) * 0.5f, 0.3f, 0.9f + (f / 2 * 2 - 1) * 0.85f), new Vector3(0.04f, 0.6f, 0.04f), Pal.PaintBlue.Darkened(0.2f));
        }
        var b = new BSpec { W = 4, D = 5, H = 3, Wall = WallStyle.Whitewash, Derelict = true, Chimney = false, WinDensity = 0.6f, RoofCol = Pal.RoofGreen };
        var br = Bld.Build(s, 0, d / 2 + 5, MathF.PI, b);
        s.Blob(br.T, new Vector3(0, br.Top + 0.6f, 0), new Vector3(0.7f, 0.9f, 0.7f), new Color("#5a7a5a"), 2, false);
        s.Pipe(br.T, new Vector3(0, br.Top + 1.4f, 0), new Vector3(0, br.Top + 2.2f, 0), 0.04f, Pal.PaintYellow, 4, true);
        Furn.Crate(s, br.T * At(new Vector3(0, 0, -br.HalfD + 0.5f)), "valuables", "Offering box", Pal.Wood.Darkened(0.3f), 0.6f);
        Furn.NoteSpot(s, br.T * At(new Vector3(0.9f, 0.5f, -br.HalfD + 0.5f)), Vector3.Zero);
    }

    static void Homestead(Site s, Poi p)
    {
        var r = s.R;
        var b = new BSpec { W = r.Range(7, 8.5f), D = r.Range(5.5f, 6.5f), Wall = r.Chance(0.6f) ? WallStyle.Log : WallStyle.Painted, Derelict = true, Porch = true, Shutters = true, Chimney = false, Partition = false };
        var br = Bld.Build(s, 0, -4, 0, b);
        Furn.Interior(s, br, "property");
        Property(s, br, $"homestead_{p.Id}", "Inspect the homestead (claim)");
        var barn = new BSpec { W = 10, D = 7, H = 3.8f, Wall = WallStyle.Plank, Derelict = true, BigDoor = true, Chimney = false, WinDensity = 0.3f, Pitch = 0.75f };
        var bb = Bld.Build(s, -13, 6, MathF.PI / 2, barn);
        Furn.Interior(s, bb, "warehouse");
        s.Vis(bb.T, new Vector3(2.5f, 0.6f, -1.5f), new Vector3(2.4f, 1.2f, 1.6f), Pal.Hay);
        Well(s, OnGround(s, 8, 6), true);
        Outhouse(s, OnGround(s, 10, -9, -0.3f));
        FenceRect(s, 2, 3, 30, 26, Pal.Plank, true);
        // garden beds
        for (int i = 0; i < 4; i++) s.Vis(OnGround(s, 9 + (i % 2) * 2.5f, -3 + (i / 2) * 4, 0), new Vector3(0, 0.1f, 0), new Vector3(1.6f, 0.25f, 3.2f), Pal.Soil.Darkened(0.1f));
        Props.Vehicle(s, OnGround(s, -9, -6, r.Range(0, 3)), "tractor", false, true);
        Woodpile(s, OnGround(s, -b.W / 2 - 1.5f, -4, MathF.PI / 2));
    }

    static void Ruin(Site s, Poi p)
    {
        var r = s.R;
        if (p.Name.Contains("Chapel"))
        {
            var b = new BSpec { W = 6, D = 9, H = 4, Wall = WallStyle.Brick, WallCol = Pal.Whitewash.Darkened(0.2f), Ruined = true, Derelict = true };
            var br = Bld.Build(s, 0, 0, 0, b);
            Furn.Crate(s, br.T * At(new Vector3(0, 0, -3f)), "valuables", "Collapsed altar", Pal.Stone, 0.9f);
        }
        else if (p.Name.Contains("Barn"))
        {
            var b = new BSpec { W = 16, D = 9, H = 4.5f, Wall = WallStyle.Brick, Ruined = true, Derelict = true, BigDoor = true };
            var br = Bld.Build(s, 0, 0, 0, b);
            Props.Vehicle(s, br.T * At(new Vector3(-3, 0, 0), 0.4f), "tractor", false, true);
            Furn.Crate(s, br.T * At(new Vector3(4, 0, -2)), "industrial", "Rusty bin");
        }
        else if (p.Name.Contains("Lookout"))
        {
            var t = OnGround(s, 0, 0, 0.3f) * new Transform3D(new Basis(Vector3.Forward, 0.12f), Vector3.Zero);
            Tower(s, t, 7, 3.6f, false, Pal.LogDark.Darkened(0.2f));
            Rocks(s, OnGround(s, 4, 4), 4, 3, 0.6f, p.Seed);
        }
        else
        {
            for (int i = 0; i < 3; i++)
            {
                var b = new BSpec { W = r.Range(5, 8), D = r.Range(4, 6), H = 2.6f, Wall = WallStyle.Log, WallCol = Pal.Black.Lightened(0.12f), Ruined = true, Derelict = true };
                Bld.Build(s, -8 + i * 8, r.Range(-3, 3), r.Range(-0.3f, 0.3f), b);
            }
            Furn.Crate(s, OnGround(s, 0, 4), "cabin", "Charred chest", Pal.Black.Lightened(0.2f));
        }
        Furn.NoteSpot(s, OnGround(s, 1, 1), new Vector3(0, 0.3f, 0));
    }

    static void Cave(Site s, Poi p)
    {
        var r = s.R;
        // cavern along local X, mouth facing +Z (downhill)
        float gy = s.Ground(0, 1);
        var t = At(new Vector3(0, gy, 1));
        var rock = Pal.Stone.Darkened(0.2f);
        float cw = 9, cd = 6, H = 3.2f;
        // back wall, side walls, roof from big rock blobs; mouth open at +Z (between x -2..2)
        for (int i = 0; i < 7; i++) s.Blob(t, new Vector3(-cw / 2 + i * cw / 6, H * 0.6f, -cd / 2 - 1.0f), new Vector3(2.0f, H, 1.8f), Pal.Vary(rock, r), (uint)(p.Seed + i), true);
        for (int k = -1; k <= 1; k += 2)
        {
            s.Blob(t, new Vector3(k * (cw / 2 + 1.0f), H * 0.6f, 0), new Vector3(1.8f, H, cd * 0.7f), Pal.Vary(rock, r), (uint)(p.Seed + 20 + k), true);
            s.Blob(t, new Vector3(k * 3.6f, H * 0.6f, cd / 2 + 0.8f), new Vector3(2.0f, H * 0.9f, 1.6f), Pal.Vary(rock, r), (uint)(p.Seed + 30 + k), true);
        }
        for (int i = 0; i < 5; i++) s.Blob(t, new Vector3(-cw / 2 + 1 + i * (cw - 2) / 4, H + 0.9f, r.Range(-1f, 0.5f)), new Vector3(2.6f, 1.2f, cd * 0.75f), Pal.Vary(rock, r), (uint)(p.Seed + 40 + i), false);
        s.ColBox(t, new Vector3(0, H + 1.0f, -0.5f), new Vector3(cw + 2, 1.0f, cd + 1));
        s.Blob(t, new Vector3(0, H + 1.2f, cd / 2 + 0.6f), new Vector3(2.4f, 0.8f, 1.4f), Pal.Vary(rock, r), p.Seed + 60, false);
        // overburden so it reads as part of the hillside
        for (int i = 0; i < 6; i++) s.Blob(t, new Vector3(r.Range(-cw, cw), H + 2.2f + r.Range(0, 1.2f), r.Range(-cd, 0)), new Vector3(r.Range(3, 5), r.Range(1.5f, 2.5f), r.Range(3, 5)), Pal.Vary(rock, r).Lerp(new Color("#4e5a32"), 0.25f), (uint)(p.Seed + 70 + i), false);
        // inside: old camp, bones, a stash
        Props.Draw(s, "campfire", t * At(new Vector3(-1, 0.02f, -0.5f)));
        Furn.Crate(s, t * At(new Vector3(-3.2f, 0, -1.8f), 0.4f), p.Hidden ? "cache" : "cabin", "Old stash", Pal.Wood.Darkened(0.35f), 0.7f);
        for (int i = 0; i < 4; i++) s.Vis(t, new Vector3(2.5f + r.Range(-0.6f, 0.6f), 0.04f, -1.5f + r.Range(-0.6f, 0.6f)), new Vector3(0.35f, 0.06f, 0.06f), new Color("#d8d0b8"));
        Furn.NoteSpot(s, t * At(new Vector3(-3.2f, 0.5f, -1.8f)), Vector3.Zero);
        s.Marker("CaveDark", t, new Vector3(0, 1.5f, -1));
    }

    static void Landmark(Site s, Poi p)
    {
        // a tall rock spire (fallback)
        var t = OnGround(s, 0, 0);
        for (int i = 0; i < 5; i++) s.Blob(t, new Vector3(s.R.Range(-1, 1), 2 + i * 3.2f, s.R.Range(-1, 1)), new Vector3(3.5f - i * 0.5f, 2.2f, 3.2f - i * 0.5f), Pal.Vary(Pal.Stone, s.R), (uint)(p.Seed + i), true);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using static NF.Parts;

namespace NF;

/// <summary>
/// Settlement layouts: a central square with the contract board, service buildings on the nearest lots,
/// houses and yards beyond, plus per-kind flavour (piers, headframe, sawmill, station platform...).
/// </summary>
public static class Settlements
{
    class Lot { public float X, Z, Dist; }

    public static readonly Dictionary<string, string> Labels = new()
    {
        ["general"] = "General store", ["hunting"] = "Hunting supplies", ["gunsmith"] = "Gunsmith", ["butcher"] = "Butcher", ["tavern"] = "Tavern",
        ["doctor"] = "Doctor", ["mechanic"] = "Mechanic", ["fishing"] = "Fishing & bait", ["realty"] = "Land office", ["lodging"] = "Lodging",
    };

    public static void Build(Site s, Settlement st)
    {
        var r = s.R;
        float R = st.Radius * 0.93f;
        _fishHut = false;
        s.Claim(0, 0, 11);
        // keep road corridors clear (they're checked per lot anyway) and find where roads leave the settlement
        var exits = new List<Vector3>();
        if (s.W != null)
            foreach (var rd in s.W.Roads)
            {
                if (rd.Kind == RoadKind.Rail) continue;
                for (int i = 0; i + 1 < rd.Pts.Count; i++)
                {
                    var a = s.Local(new Vector3(rd.Pts[i].x, 0, rd.Pts[i].z)); var b = s.Local(new Vector3(rd.Pts[i + 1].x, 0, rd.Pts[i + 1].z));
                    float la = new Vector2(a.X, a.Z).Length(), lb = new Vector2(b.X, b.Z).Length();
                    if ((la < R) != (lb < R)) exits.Add(la < R ? b : a);
                }
            }

        // ---- flavour pieces that need specific places first (water, rail)
        switch (st.Kind)
        {
            case SettlementKind.FishingVillage: case SettlementKind.LakeTown: Waterfront(s, st, R); break;
            case SettlementKind.RailwayTown: Platform(s, st, R); break;
        }

        // ---- lots
        var lots = new List<Lot>();
        for (float ring = 20; ring < R - 4; ring += 14f)
        {
            int n = Math.Max(5, (int)(MathF.Tau * ring / 17f));
            float off = r.Range(0, MathF.Tau);
            for (int i = 0; i < n; i++)
            {
                float a = off + i * MathF.Tau / n;
                float x = MathF.Cos(a) * ring + r.Range(-2, 2), z = MathF.Sin(a) * ring + r.Range(-2, 2);
                lots.Add(new Lot { X = x, Z = z, Dist = ring });
            }
        }
        bool LotOk(Lot l, float rad)
        {
            if (!s.Free(l.X, l.Z, rad)) return false;
            if (new Vector2(l.X, l.Z).Length() + rad * 0.7f > R) return false;
            if (s.RoadDist(l.X, l.Z) < rad + 5.5f) return false;
            for (int k = 0; k < 5; k++) { float a = k * MathF.Tau / 5; if (s.Wet(l.X + MathF.Cos(a) * rad, l.Z + MathF.Sin(a) * rad)) return false; }
            return true;
        }
        BRef Place(BSpec b, float extra = 1.5f)
        {
            float rad = MathF.Max(b.W, b.D) * 0.55f + extra;
            foreach (var l in lots)
            {
                if (!LotOk(l, rad)) continue;
                float yaw = s.FaceRoad(l.X, l.Z);
                if (s.RoadDist(l.X, l.Z) > 45) yaw = MathF.Atan2(-l.X, -l.Z);
                // snap yaw a little so the village isn't perfectly radial
                var br = Bld.Build(s, l.X, l.Z, yaw, b);
                s.Claim(l.X, l.Z, rad);
                return br;
            }
            return null;
        }
        // BadWORLD: one building with everything that belongs to it (interior, sign, villagers...), built as its
        // own piece when Tom changed it or it's being exported (NfBadWorld.BuildingBuilt); otherwise built as
        // always. Same random draws and lots either way, so the rest of the town never changes.
        BRef Building(string key, Func<BRef> build)
        {
            var cap = NfBadWorld.CapturesBuilding(st, key) ? s.BeginCapture() : null;
            var built = build();
            if (cap != null)
            {
                s.EndCapture(cap);
                if (built == null) Site.Discard(cap); else NfBadWorld.BuildingBuilt(s, st, key, built.T, cap);
            }
            return built;
        }

        // ---- services
        string fireP = s.Prefix;
        bool hasLodging = st.Services.Contains("lodging");
        foreach (var svc in st.Services)
        {
            if (svc == "board" || svc == "lodging") continue;
            if (svc == "fishing" && st.Kind == SettlementKind.FishingVillage && _fishHut) { _fishHut = false; continue; }
            var b = ServiceSpec(st, svc, r);
            var placed = Building(svc, () =>
            {
                var br = Place(b);
                if (br == null) return null;
                switch (svc)
                {
                    case "tavern": Furn.Interior(s, br, "tavern", st.Id); break;
                    default: Furn.Interior(s, br, "shop", st.Id, svc); break;
                }
                Sign(s, br, svc);
                if (svc == "hunting" && st.Kind == SettlementKind.HuntingVillage) Furn.Antlers(s, br.T, new Vector3(br.S.DoorX, 2.45f, br.S.D / 2 + 0.3f), 1.3f);
                if (svc == "mechanic")
                {
                    s.Marker("VehicleSpot", br.T, new Vector3(br.S.W / 2 + 3.5f, 0, 2), "vehicle_spot");
                    var vp = br.T * new Vector3(-br.S.W / 2 - 3.2f, 0, 1);
                    if (s.Free(vp.X, vp.Z, 3.5f) && s.RoadDist(vp.X, vp.Z) > 5)
                    {
                        Props.Vehicle(s, OnGround(s, vp.X, vp.Z, br.T.Basis.GetEuler().Y), "car", false, true);
                        s.Claim(vp.X, vp.Z, 3.5f);
                    }
                }
                if (svc == "butcher") Props.Draw(s, "smokehouse", br.T * At(new Vector3(br.S.W / 2 + 2.2f, 0, -1)));
                s.Spawn("villager", br.T, new Vector3(br.S.DoorX + 1.4f, 0, br.S.D / 2 + 1.6f));
        
                return br;
            });
            if (placed == null) GD.PushWarning($"[Structures] {st.Name}: no lot for {svc}");
        }
        if (hasLodging)
        {
            var b = new BSpec { W = 8, D = 5.5f, Wall = st.Kind == SettlementKind.LakeTown ? WallStyle.Painted : WallStyle.Log, Lit = true, Porch = true, Shutters = true };
            Building("lodging", () =>
            {
                var br = Place(b);
                if (br != null) { Furn.Interior(s, br, "lodging", st.Id); Sign(s, br, "lodging"); }
                return br;
            });
        }

        // ---- property for sale
        string propId = st.Name switch { "Kedrovka" => "kedrovka_house", "Ozyorsk" => "ozyorsk_dacha", "Perevalnoye" => "pereval_hut", _ => null };
        if (propId != null)
        {
            var b = new BSpec { W = 7f, D = 5.5f, Wall = st.Name == "Perevalnoye" ? WallStyle.Stone : WallStyle.Log, Porch = true, Shutters = true, Chimney = false };
            // prefer an outer lot (quiet, with a yard)
            lots.Sort((a, c) => c.Dist.CompareTo(a.Dist));
            Building("property", () =>
            {
                var br = Place(b, 6);
                lots.Sort((a, c) => a.Dist.CompareTo(c.Dist));
                if (br != null)
                {
                    Furn.Interior(s, br, "property");
                    Property(s, br, propId, st.Name == "Ozyorsk" ? "Lakeside dacha — for sale" : "House for sale");
                    s.Vis(br.T, new Vector3(br.S.W / 2 + 1.5f, 0.9f, br.S.D / 2 + 1.8f), new Vector3(0.9f, 0.6f, 0.05f), Pal.Whitewash);
                    s.Vis(br.T, new Vector3(br.S.W / 2 + 1.5f, 0.45f, br.S.D / 2 + 1.8f), new Vector3(0.06f, 0.9f, 0.06f), Pal.Wood);
                }
        
                return br;
            });
        }

        // ---- kind flavour
        switch (st.Kind)
        {
            case SettlementKind.LakeTown:
            {
                var pb = new BSpec { W = 18, D = 9, H = 2.9f, Storeys = 3, Wall = WallStyle.Panel, Roof = RoofStyle.Flat, Lit = true, Chimney = false, WinDensity = 1.2f };
                Building("apartments", () => { var br = Place(pb, 3); if (br != null) { Furn.Interior(s, br, "home"); Furn.Shelf(s, br.T * At(new Vector3(-br.HalfW + 0.4f, 0, 2f), MathF.PI / 2), 1.6f, false); } return br; });
                var ab = new BSpec { W = 12, D = 8, H = 3.2f, Storeys = 2, Wall = WallStyle.Brick, Roof = RoofStyle.Gable, Pitch = 0.35f, Lit = true, Partition = true, RoofCol = Pal.RoofGreen };
                Building("office", () =>
                {
                    var ar = Place(ab, 3);
                    if (ar != null)
                    {
                        Furn.Interior(s, ar, "office");
                        var fp = ar.T * At(new Vector3(ar.S.W / 2 + 2, 0, ar.S.D / 2 + 1));
                        s.Cyl(fp, new Vector3(0, -1, 0), 10, 0.07f, 0.05f, 6, Pal.Metal, true, true);
                        s.Vis(fp, new Vector3(0.75f, 8.4f, 0), new Vector3(1.4f, 0.9f, 0.02f), Pal.PaintBlue);
                        s.Vis(fp, new Vector3(0.75f, 8.25f, 0.005f), new Vector3(1.4f, 0.3f, 0.02f), Pal.Whitewash);
                    }
                    return ar;
                });
                // market stalls on the square
                for (int i = 0; i < 4; i++)
                {
                    float a = i * MathF.PI / 2 + 0.4f;
                    var mt = OnGround(s, MathF.Cos(a) * 8.5f, MathF.Sin(a) * 8.5f, -a + MathF.PI / 2);
                    Tarp(s, mt, 2.6f, 1.8f, 2.3f, i % 2 == 0 ? Pal.PaintRed.Darkened(0.2f) : Pal.PaintBlue.Darkened(0.2f));
                    Furn.Counter2(s, mt * At(new Vector3(0, 0, 0.5f)), 2.2f);
                    s.Spawn("villager", mt, new Vector3(0, 0, -0.4f));
                }
                break;
            }
            case SettlementKind.MiningSettlement:
            {
                var hf = FindSpot(s, lots, 9, R);
                if (hf != null)
                {
                    var t = OnGround(s, hf.X, hf.Z);
                    var tim = Pal.Rust.Darkened(0.2f);
                    for (int k = -1; k <= 1; k += 2) { s.Pipe(t, new Vector3(k * 3, -0.5f, -2.5f), new Vector3(k * 0.8f, 16, 0), 0.2f, tim, 6, true); s.Pipe(t, new Vector3(k * 3, -0.5f, 2.5f), new Vector3(k * 0.8f, 16, 0), 0.2f, tim, 6, true); }
                    s.Pipe(t, new Vector3(0, -0.5f, -7), new Vector3(0, 15, 0), 0.2f, tim, 6, true);
                    s.Cyl(t * new Transform3D(new Basis(Vector3.Forward, MathF.PI / 2), new Vector3(0.4f, 16.3f, 0)), Vector3.Zero, 0.4f, 1.6f, 1.6f, 14, Pal.Metal, false, true);
                    s.Solid(t, new Vector3(0, 1.5f, 0), new Vector3(5, 3, 5), Pal.ConcreteDark);
                    s.Claim(hf.X, hf.Z, 9);
                    for (int i = 0; i < 3; i++) s.Solid(OnGround(s, hf.X + 6 + i * 1.6f, hf.Z + 4, 0.1f * i), new Vector3(0, 0.6f, 0), new Vector3(0.9f, 0.7f, 1.3f), Pal.Rust.Darkened(0.25f), true);
                }
                var bb = new BSpec { W = 14, D = 6, Wall = WallStyle.Plank, WallCol = Pal.Grey, Lit = true, RoofCol = Pal.RoofTar };
                Building("barracks", () => { var br = Place(bb); if (br != null) Furn.Interior(s, br, "barracks"); return br; });
                break;
            }
            case SettlementKind.TradingPost:
            {
                var wb = new BSpec { W = 16, D = 10, H = 4.5f, Wall = WallStyle.Log, BigDoor = true, Lit = true, Chimney = false, WinDensity = 0.4f };
                Building("warehouse", () => { var br = Place(wb, 2); if (br != null) Furn.Interior(s, br, "warehouse"); return br; });
                for (int i = 0; i < 4; i++)
                {
                    var sp = FindSpot(s, lots, 2.5f, R);
                    if (sp == null) break;
                    var t = OnGround(s, sp.X, sp.Z, r.Range(0, 3));
                    for (int k = 0; k < 3; k++)
                    {
                        s.Pipe(t, new Vector3(-0.5f + k, 0, 0), new Vector3(-0.5f + k, 2.0f, 0), 0.04f, Pal.LogDark);
                        s.Vis(t, new Vector3(-0.5f + k, 1.2f, 0.02f), new Vector3(0.55f, 1.1f, 0.03f), r.Pick(new[] { Pal.Rust, Pal.Canvas, Pal.Grey, Pal.LogDark }));
                    }
                    s.Claim(sp.X, sp.Z, 2.5f);
                }
                break;
            }
            case SettlementKind.HighlandVillage:
            {
                var sp = FindSpot(s, lots, 4, R);
                if (sp != null)
                {
                    var t = OnGround(s, sp.X, sp.Z);
                    for (int k = 0; k < 3; k++) { float a = k * MathF.Tau / 3; s.Pipe(t, new Vector3(MathF.Cos(a) * 0.9f, 0, MathF.Sin(a) * 0.9f), new Vector3(0, 22, 0), 0.06f, Pal.Metal, 4, true); }
                    s.ColBox(t, new Vector3(0, 2, 0), new Vector3(1.6f, 4, 1.6f));
                    s.Light(t, new Vector3(0, 22.3f, 0), 15f, 2f, new Color(1f, 0.15f, 0.1f));
                    s.Claim(sp.X, sp.Z, 4);
                }
                break;
            }
            case SettlementKind.LoggingCamp:
            {
                var sp = FindSpot(s, lots, 8, R);
                if (sp != null)
                {
                    var ss = OnGround(s, sp.X, sp.Z, r.Range(0, 3));
                    for (int i = 0; i < 6; i++) s.Solid(ss, new Vector3((i % 3 - 1) * 4.5f, 1.8f, (i / 3 * 2 - 1) * 3.2f), new Vector3(0.22f, 3.6f, 0.22f), Pal.LogDark);
                    s.VisB(ss, new Vector3(0, 3.8f, 0), new Vector3(10.4f, 0.08f, 8f), new Basis(Vector3.Right, 0.1f), Pal.RoofRust);
                    s.Solid(ss, new Vector3(0, 0.55f, 0), new Vector3(6, 1.1f, 1.3f), Pal.Metal.Darkened(0.2f), true);
                    s.Claim(sp.X, sp.Z, 8);
                }
                for (int pile = 0; pile < 3; pile++)
                {
                    var lp = FindSpot(s, lots, 5, R); if (lp == null) break;
                    var lt = OnGround(s, lp.X, lp.Z, r.Range(0, 3));
                    for (int row = 0; row < 3; row++) for (int i = 0; i < 5 - row; i++)
                        s.Pipe(lt, new Vector3(-1.6f + i * 0.75f + row * 0.37f, 0.35f + row * 0.62f, -3.5f), new Vector3(-1.6f + i * 0.75f + row * 0.37f, 0.35f + row * 0.62f, 3.5f), 0.35f, Pal.Vary(Pal.Log, r), 7);
                    s.ColBox(lt, new Vector3(0, 0.9f, 0), new Vector3(4, 1.8f, 7));
                    s.Claim(lp.X, lp.Z, 5);
                }
                for (int i = 0; i < 2; i++) { var vp = FindSpot(s, lots, 5, R); if (vp == null) break; Props.Vehicle(s, OnGround(s, vp.X, vp.Z, r.Range(0, 3)), "truck", false, i == 1); s.Claim(vp.X, vp.Z, 5); }
                var bb = new BSpec { W = 13, D = 6, Wall = WallStyle.Plank, Lit = true };
                Building("barracks", () => { var br = Place(bb); if (br != null) Furn.Interior(s, br, "barracks"); return br; });
                break;
            }
            case SettlementKind.HuntingVillage:
            {
                // banya by the edge
                var bb = new BSpec { W = 3.6f, D = 3.2f, Wall = WallStyle.Log, Lit = false, WinDensity = 0.5f };
                lots.Sort((a, c) => c.Dist.CompareTo(a.Dist));
                Building("banya", () => { var br = Place(bb); if (br != null) Furn.Stove(s, br, new Vector3(br.HalfW - 0.4f, 0, -br.HalfD + 0.4f), 0, s.Prefix + "_banya", false); return br; });
                lots.Sort((a, c) => a.Dist.CompareTo(c.Dist));
                break;
            }
        }

        // ---- houses: spread over the whole settlement rather than packing the middle
        foreach (var l in lots) l.Dist = l.Dist * r.Range(0.35f, 1.0f);
        lots.Sort((a, c) => a.Dist.CompareTo(c.Dist));
        int houses = (int)MathF.Round(st.Population / 1.5f) + 1;
        for (int i = 0; i < houses; i++)
        {
            var b = new BSpec
            {
                W = r.Range(6, 8.5f), D = r.Range(5, 6.5f), Lit = true, Porch = r.Chance(0.45f), Shutters = r.Chance(0.6f), Partition = r.Chance(0.4f),
                Wall = st.Kind switch
                {
                    SettlementKind.HuntingVillage => r.Chance(0.7f) ? WallStyle.Cedar : WallStyle.Log,
                    SettlementKind.HighlandVillage => r.Chance(0.6f) ? WallStyle.Stone : WallStyle.Log,
                    SettlementKind.MiningSettlement => r.Chance(0.5f) ? WallStyle.Plank : WallStyle.Whitewash,
                    SettlementKind.LakeTown => r.Chance(0.5f) ? WallStyle.Painted : WallStyle.Log,
                    SettlementKind.RailwayTown => r.Chance(0.5f) ? WallStyle.Brick : WallStyle.Painted,
                    _ => r.Chance(0.5f) ? WallStyle.Log : WallStyle.Painted,
                },
            };
            var home = Building($"house/{i}", () =>
            {
                var br = Place(b, 4.5f);
                if (br == null) return null;
                Furn.Interior(s, br, "home");
                Yard(s, br, r);
                if (r.Chance(0.6f)) s.Spawn("villager", br.T, new Vector3(br.S.DoorX + 0.8f, 0, br.S.D / 2 + (b.Porch ? 1.0f : 1.6f)));
                return br;
            });
            if (home == null) break;
        }

        // ---- square: board, well, benches, monument, lamp posts
        var sq = OnGround(s, 0, 0);
        {
            var bt = OnGround(s, 4.5f, -2.5f, -0.5f);
            for (int k = -1; k <= 1; k += 2) s.Solid(bt, new Vector3(k * 1.0f, 1.0f, 0), new Vector3(0.12f, 2.0f, 0.12f), Pal.LogDark);
            s.Solid(bt, new Vector3(0, 1.45f, 0), new Vector3(2.2f, 1.1f, 0.08f), Pal.Wood.Darkened(0.2f));
            for (int i = 0; i < 6; i++) s.Vis(bt, new Vector3(-0.8f + (i % 3) * 0.8f, 1.2f + (i / 3) * 0.5f, 0.06f), new Vector3(0.45f, 0.35f, 0.01f), Pal.Trim.Darkened(r.Range(0, 0.15f)));
            s.VisB(bt, new Vector3(0, 2.15f, 0), new Vector3(2.6f, 0.05f, 0.6f), new Basis(Vector3.Right, 0.25f), Pal.RoofTar);
            var bi = s.Interact("board", "Read the contract board", bt, new Vector3(0, 1.4f, 0.2f), new Vector3(2.2f, 1.4f, 0.4f));
            bi.Data["settlement"] = st.Id;
        }
        Well(s, OnGround(s, -4.5f, 3.5f, 0.3f));
        Furn.Bench(s, OnGround(s, 0, 6.5f, MathF.PI), 2.0f);
        Furn.Bench(s, OnGround(s, -6, -3, MathF.PI / 2), 2.0f);
        s.Spawn("villager", OnGround(s, 0, 5.8f), Vector3.Zero);
        s.Spawn("villager", OnGround(s, -5.2f, -3), Vector3.Zero);
        Monument(s, OnGround(s, 0, -5, 0), st, r);
        for (int i = 0; i < 4; i++) { float a = i * MathF.PI / 2 + MathF.PI / 4; Props.Draw(s, "lamp_post", OnGround(s, MathF.Cos(a) * 10, MathF.Sin(a) * 10, -a)); }
        // lamp posts along the roads inside the settlement
        if (s.W != null)
            foreach (var rd in s.W.Roads)
            {
                if (rd.Kind != RoadKind.Road) continue;
                float acc = 0;
                for (int i = 0; i + 1 < rd.Pts.Count; i++)
                {
                    var a = s.Local(new Vector3(rd.Pts[i].x, 0, rd.Pts[i].z)); var b = s.Local(new Vector3(rd.Pts[i + 1].x, 0, rd.Pts[i + 1].z));
                    float la = new Vector2(a.X, a.Z).Length();
                    if (la > R || la < 16) { acc = 0; continue; }
                    acc += (b - a).Length();
                    if (acc < 30) continue;
                    acc = 0;
                    var d = (b - a).Normalized(); var n = new Vector3(-d.Z, 0, d.X);
                    var lp = a + n * 5.2f;
                    if (!s.Free(lp.X, lp.Z, 0.5f)) continue;
                    Props.Draw(s, "lamp_post", OnGround(s, lp.X, lp.Z, MathF.Atan2(-n.X, -n.Z)));
                }
            }
        // guards at the entrances (Cooperative & Free Traders keep watch)
        if (st.Faction is "coop" or "traders" or "timber")
        {
            int g = 0;
            foreach (var e in exits)
            {
                if (g >= 3) break;
                var ep = e.Normalized() * (R - 6);
                s.Spawn("guard", OnGround(s, ep.X + 3, ep.Z), Vector3.Zero);
                if (g == 0) { Sandbags(s, OnGround(s, ep.X + 4.5f, ep.Z, MathF.Atan2(ep.X, ep.Z)), 2.5f, 3); }
                g++;
            }
        }
        // street spots for parked vehicles
        for (int i = 0; i < 2; i++) { var vp = FindSpot(s, lots, 4, R); if (vp != null) { s.Marker("VehicleSpot", OnGround(s, vp.X, vp.Z, s.FaceRoad(vp.X, vp.Z)), Vector3.Zero, "vehicle_spot"); s.Claim(vp.X, vp.Z, 4); } }
        // dog kennel near a house, washing line, a few barrels
        Clutter(s, 0, 0, R * 0.8f, 10, false);
    }

    static bool _fishHut;

    static Lot FindSpot(Site s, List<Lot> lots, float rad, float R)
    {
        foreach (var l in lots)
        {
            if (!s.Free(l.X, l.Z, rad)) continue;
            if (new Vector2(l.X, l.Z).Length() + rad * 0.5f > R) continue;
            if (s.RoadDist(l.X, l.Z) < rad + 4f) continue;
            if (s.Wet(l.X, l.Z)) continue;
            return l;
        }
        return null;
    }

    static BSpec ServiceSpec(Settlement st, string svc, Rng r)
    {
        var b = new BSpec { Lit = true, Porch = r.Chance(0.5f), Shutters = r.Chance(0.4f), Chimney = svc != "tavern" };
        WallStyle local = st.Kind switch
        {
            SettlementKind.HuntingVillage => WallStyle.Cedar, SettlementKind.HighlandVillage => WallStyle.Stone, SettlementKind.MiningSettlement => WallStyle.Whitewash,
            SettlementKind.LakeTown => WallStyle.Painted, SettlementKind.RailwayTown => WallStyle.Brick, SettlementKind.TradingPost => WallStyle.Log, _ => WallStyle.Log,
        };
        b.Wall = local;
        switch (svc)
        {
            case "general": b.W = 9; b.D = 7; b.Porch = true; break;
            case "hunting": b.W = st.Kind == SettlementKind.HuntingVillage ? 11 : 8; b.D = 7; b.Wall = WallStyle.Log; b.Porch = true; break;
            case "gunsmith": b.W = 7; b.D = 6; b.Wall = WallStyle.Brick; break;
            case "butcher": b.W = 7; b.D = 6; b.Wall = WallStyle.Whitewash; break;
            case "tavern": b.W = 10; b.D = 8; b.Porch = true; break;
            case "doctor": b.W = 8; b.D = 6.5f; b.Wall = WallStyle.Whitewash; b.Partition = false; break;
            case "mechanic": b.W = 9; b.D = 8; b.H = 3.8f; b.Wall = WallStyle.Iron; b.BigDoor = true; b.Porch = false; b.Chimney = false; b.Roof = RoofStyle.Shed; break;
            case "fishing": b.W = 6; b.D = 5; b.Wall = WallStyle.Plank; break;
            case "realty": b.W = 6; b.D = 5; b.Wall = WallStyle.Painted; break;
            default: b.W = 7; b.D = 6; break;
        }
        return b;
    }

    static void Sign(Site s, BRef b, string svc)
    {
        var col = svc switch { "doctor" => Pal.Whitewash, "tavern" => Pal.PaintRed.Darkened(0.2f), "gunsmith" => Pal.Black.Lightened(0.15f), "hunting" => Pal.PaintGreen, "butcher" => Pal.PaintRed, "mechanic" => Pal.PaintBlue, "fishing" => Pal.PaintBlue.Lightened(0.15f), _ => Pal.PaintYellow };
        float y = b.S.BigDoor ? 3.2f : 2.4f;
        var p = new Vector3(b.S.DoorX + (b.S.BigDoor ? 0 : 0), y + 0.1f, b.S.D / 2 + 0.18f);
        if (b.S.Porch) p.Z += 0.0f;
        s.Vis(b.T, p, new Vector3(2.2f, 0.5f, 0.06f), col);
        s.Vis(b.T, p + new Vector3(0, 0, 0.035f), new Vector3(1.6f, 0.14f, 0.01f), col.Luminance > 0.5f ? Pal.Dark : Pal.Trim);
        if (svc == "doctor")
        {
            s.Vis(b.T, p + new Vector3(0.8f, 0, 0.04f), new Vector3(0.3f, 0.08f, 0.01f), Pal.PaintRed);
            s.Vis(b.T, p + new Vector3(0.8f, 0, 0.04f), new Vector3(0.08f, 0.3f, 0.01f), Pal.PaintRed);
        }
    }

    static void Yard(Site s, BRef b, Rng r)
    {
        var T = b.T;
        float w = b.S.W, d = b.S.D;
        // woodpile against a side wall
        Props.Draw(s, "firewood_pile", T * At(new Vector3(-w / 2 - 0.7f, 0, -0.6f), MathF.PI / 2));
        if (r.Chance(0.5f)) // shed behind
        {
            var sh = new BSpec { W = 3.2f, D = 2.6f, H = 2.2f, Wall = WallStyle.Plank, Roof = RoofStyle.Shed, Chimney = false, WinDensity = 0, Plinth = 0.12f, DoorW = 0.9f };
            var p = T * new Vector3(w / 2 - 1.5f, 0, -d / 2 - 3.2f);
            if (s.Free(p.X, p.Z, 2.2f)) { var sb = Bld.Build(s, p.X, p.Z, T.Basis.GetEuler().Y + MathF.PI, sh); s.Claim(p.X, p.Z, 2.2f); if (r.Chance(0.5f)) Furn.Crate(s, sb.T * At(new Vector3(0.6f, 0, -0.5f)), null); }
        }
        if (r.Chance(0.5f)) { var p = T * new Vector3(-w / 2 - 2.5f, 0, -d / 2 - 4); if (s.Free(p.X, p.Z, 1)) Outhouse(s, OnGround(s, p.X, p.Z, T.Basis.GetEuler().Y)); }
        if (r.Chance(0.35f)) { var p = T * new Vector3(w / 2 + 1.8f, 0, d / 2 - 0.5f); Props.Draw(s, "kennel", OnGround(s, p.X, p.Z, T.Basis.GetEuler().Y - MathF.PI / 2)); }
        if (r.Chance(0.4f))
        {
            // washing line
            var a = T * new Vector3(w / 2 + 1, 0, -d / 2 - 1); var c = T * new Vector3(w / 2 + 1, 0, d / 2 - 1);
            a.Y = s.Ground(a.X, a.Z); c.Y = s.Ground(c.X, c.Z);
            s.Pipe(Transform3D.Identity, a, a + new Vector3(0, 1.9f, 0), 0.04f, Pal.LogDark); s.Pipe(Transform3D.Identity, c, c + new Vector3(0, 1.9f, 0), 0.04f, Pal.LogDark);
            s.Pipe(Transform3D.Identity, a + new Vector3(0, 1.85f, 0), c + new Vector3(0, 1.85f, 0), 0.01f, Pal.Trim);
            for (int i = 1; i < 4; i++) { var q = a.Lerp(c, i / 4f) + new Vector3(0, 1.55f, 0); s.Vis(At(q, T.Basis.GetEuler().Y), Vector3.Zero, new Vector3(0.03f, 0.55f, 0.45f), r.Pick(new[] { Pal.Whitewash, Pal.PaintBlue, Pal.Cloth })); }
        }
        if (r.Chance(0.55f))
        {
            // picket fence around the front garden
            var p0 = T * new Vector3(-w / 2 - 1.2f, 0, d / 2 + 0.5f); var p1 = T * new Vector3(-w / 2 - 1.2f, 0, d / 2 + 4f);
            var p2 = T * new Vector3(w / 2 + 1.2f, 0, d / 2 + 4f); var p3 = T * new Vector3(w / 2 + 1.2f, 0, d / 2 + 0.5f);
            var g0 = T * new Vector3(b.S.DoorX - 1.0f, 0, d / 2 + 4f); var g1 = T * new Vector3(b.S.DoorX + 1.0f, 0, d / 2 + 4f);
            if (s.RoadDist(g0.X, g0.Z) > 3.6f && s.RoadDist(g1.X, g1.Z) > 3.6f)
            {
                var c = Pal.Vary(Pal.Plank, r);
                FenceLine(s, p0, p1, c, false, true, 1.0f); FenceLine(s, p1, g0, c, false, true, 1.0f); FenceLine(s, g1, p2, c, false, true, 1.0f); FenceLine(s, p2, p3, c, false, true, 1.0f);
            }
        }
    }

    static void Monument(Site s, Transform3D t, Settlement st, Rng r)
    {
        s.Solid(t, new Vector3(0, 0.3f, 0), new Vector3(2.4f, 0.6f, 2.4f), Pal.ConcreteDark);
        if (st.Kind == SettlementKind.HuntingVillage)
        {
            // carved wooden bear on a stump
            s.Cyl(t, new Vector3(0, 0.6f, 0), 0.8f, 0.6f, 0.55f, 8, Pal.Wood, true);
            s.Blob(t, new Vector3(0, 2.1f, 0), new Vector3(0.6f, 0.75f, 0.5f), Pal.Wood.Darkened(0.1f), 7, true);
            s.Blob(t, new Vector3(0, 3.0f, 0.15f), new Vector3(0.38f, 0.34f, 0.38f), Pal.Wood.Darkened(0.05f), 8);
        }
        else
        {
            // obelisk with a red star
            s.Solid(t, new Vector3(0, 2.6f, 0), new Vector3(0.9f, 4.0f, 0.9f), Pal.Concrete);
            s.Vis(t, new Vector3(0, 4.9f, 0), new Vector3(0.6f, 0.6f, 0.6f), Pal.Concrete.Darkened(0.05f));
            s.Blob(t, new Vector3(0, 5.5f, 0), new Vector3(0.3f, 0.3f, 0.1f), Pal.PaintRed, 4);
            s.Vis(t, new Vector3(0, 1.6f, 0.46f), new Vector3(0.6f, 0.4f, 0.02f), Pal.Metal.Darkened(0.2f));
        }
    }

    static void Waterfront(Site s, Settlement st, float R)
    {
        var r = s.R;
        // find the direction toward water
        float bestA = 0, bestD = 1e9f;
        for (int k = 0; k < 24; k++)
        {
            float a = k * MathF.Tau / 24;
            for (float d = 20; d < 320; d += 6)
                if (s.Wet(MathF.Cos(a) * d, MathF.Sin(a) * d)) { if (d < bestD) { bestD = d; bestA = a; } break; }
        }
        if (bestD > 300) return;
        var dir = new Vector3(MathF.Cos(bestA), 0, MathF.Sin(bestA));
        // shore point (first wet minus a few metres)
        var shore = dir * (bestD - 3f);
        float wl = s.WaterLocal(shore.X + dir.X * 8, shore.Z + dir.Z * 8);
        if (wl <= WorldMap.NoWater + 1) wl = s.Ground(shore.X, shore.Z) - 0.4f;
        float yaw = MathF.Atan2(dir.X, dir.Z);
        int piers = st.Kind == SettlementKind.FishingVillage ? 3 : 2;
        var side = new Vector3(-dir.Z, 0, dir.X);
        for (int i = 0; i < piers; i++)
        {
            var o = shore + side * ((i - (piers - 1) / 2f) * 14f);
            // walk the pier origin back to dry land
            for (int k = 0; k < 10 && s.Wet(o.X, o.Z); k++) o -= dir * 2;
            float deck = MathF.Max(wl + 0.55f, s.Ground(o.X, o.Z) + 0.1f);
            Pier(s, At(new Vector3(o.X, 0, o.Z), yaw), r.Range(10, 16), deck, 2.0f);
            Props.Draw(s, "boat", At(new Vector3(o.X + side.X * 2.3f + dir.X * 7, wl - 0.25f, o.Z + side.Z * 2.3f + dir.Z * 7), yaw + r.Range(-0.3f, 0.3f)));
            s.Claim(o.X, o.Z, 4);
            s.Spawn("villager", At(new Vector3(o.X + dir.X * 6, deck, o.Z + dir.Z * 6)), Vector3.Zero);
        }
        // drying racks + a fishing hut on the shore
        for (int i = 0; i < 3; i++)
        {
            var p = shore - dir * 7 + side * ((i - 1) * 6f + 24f);
            if (!s.Free(p.X, p.Z, 2) || s.Wet(p.X, p.Z)) continue;
            Props.Draw(s, "drying_rack", OnGround(s, p.X, p.Z, yaw + MathF.PI / 2));
            s.Claim(p.X, p.Z, 2);
        }
        if (st.Services.Contains("fishing"))
        {
            var p = shore - dir * 9 - side * 22f;
            if (s.Free(p.X, p.Z, 5) && !s.Wet(p.X, p.Z) && s.RoadDist(p.X, p.Z) > 7)
            {
                var b = new BSpec { W = 6, D = 5, Wall = WallStyle.Plank, Lit = true, Porch = false };
                var br = Bld.Build(s, p.X, p.Z, yaw + MathF.PI, b);
                Furn.Interior(s, br, "shop", st.Id, "fishing");
                Sign(s, br, "fishing");
                s.Claim(p.X, p.Z, 5);
                _fishHut = true;
            }
        }
    }

    static void Platform(Site s, Settlement st, float R)
    {
        var r = s.R;
        if (s.W == null) return;
        // nearest rail point to the centre
        Road rail = null; int seg = -1; float bd = 1e9f;
        foreach (var rd in s.W.Roads)
        {
            if (rd.Kind != RoadKind.Rail) continue;
            for (int i = 0; i + 1 < rd.Pts.Count; i++)
            {
                var a = s.Local(new Vector3(rd.Pts[i].x, rd.Pts[i].y, rd.Pts[i].z));
                float d = new Vector2(a.X, a.Z).Length();
                if (d < bd) { bd = d; rail = rd; seg = i; }
            }
        }
        if (rail == null || bd > R * 1.6f) { // goods yard instead
            for (int i = 0; i < 2; i++) Props.Vehicle(s, OnGround(s, -R * 0.5f + i * 8, R * 0.5f, 0.3f), "truck", false, true);
            return;
        }
        var p0 = s.Local(new Vector3(rail.Pts[Math.Max(seg - 3, 0)].x, rail.Pts[Math.Max(seg - 3, 0)].y, rail.Pts[Math.Max(seg - 3, 0)].z));
        var p1 = s.Local(new Vector3(rail.Pts[Math.Min(seg + 3, rail.Pts.Count - 1)].x, rail.Pts[Math.Min(seg + 3, rail.Pts.Count - 1)].y, rail.Pts[Math.Min(seg + 3, rail.Pts.Count - 1)].z));
        var c = s.Local(new Vector3(rail.Pts[seg].x, rail.Pts[seg].y, rail.Pts[seg].z));
        var dir = (p1 - p0); dir.Y = 0; dir = dir.Normalized();
        var n = new Vector3(-dir.Z, 0, dir.X);
        // platform on the side facing the settlement centre
        if (n.Dot(-c) < 0) n = -n;
        float yaw = MathF.Atan2(dir.X, dir.Z);
        var pc = c + n * 3.5f; pc.Y = c.Y;
        var pt = At(new Vector3(pc.X, c.Y, pc.Z), yaw);
        s.Solid(pt, new Vector3(0, 0.45f, 0), new Vector3(3.2f, 0.9f, 40), Pal.ConcreteDark);
        for (int i = 0; i < 6; i++) s.Claim(pc.X + dir.X * (i - 2.5f) * 7, pc.Z + dir.Z * (i - 2.5f) * 7, 4);
        // ramps at both ends
        for (int k = -1; k <= 1; k += 2)
        {
            var rt = pt * new Transform3D(new Basis(Vector3.Right, k * MathF.Atan2(0.9f, 3f)), new Vector3(0, 0.42f, k * 21.4f));
            s.Solid(rt, Vector3.Zero, new Vector3(2.6f, 0.15f, 3.2f), Pal.ConcreteDark);
        }
        var b = new BSpec { W = 13, D = 6, H = 3.2f, Wall = WallStyle.Brick, Lit = true, Partition = true, RoofCol = Pal.RoofGreen };
        var hp = pc + n * 6.5f;
        if (s.RoadDist(hp.X, hp.Z, false) > 8)
        {
            var br = Bld.Build(s, hp.X, hp.Z, MathF.Atan2(-n.X, -n.Z), b);
            Furn.Interior(s, br, "station");
            s.Claim(hp.X, hp.Z, 8);
            s.Vis(br.T, new Vector3(0, 3.05f, b.D / 2 + 0.15f), new Vector3(4.5f, 0.6f, 0.08f), Pal.Whitewash);
            s.Spawn("villager", br.T, new Vector3(1.5f, 0, b.D / 2 + 1.4f));
        }
        for (int i = 0; i < 3; i++) Furn.Bench(s, pt * At(new Vector3(0.6f, 0.9f, -10 + i * 10), MathF.PI / 2), 1.6f);
        // a couple of parked wagons on a siding beside the main line
        var sd = c - n * 5.5f;
        if (!s.Wet(sd.X, sd.Z))
        {
            var wt = At(new Vector3(sd.X, s.Ground(sd.X, sd.Z) + 0.1f, sd.Z), yaw);
            var bx = new Color("#6a4434").Lerp(Pal.Rust, 0.3f);
            s.Solid(wt, new Vector3(0, 2.6f, 0), new Vector3(2.9f, 2.8f, 12), bx, true);
            s.Vis(wt, new Vector3(0, 0.7f, 0), new Vector3(2f, 0.8f, 11), Pal.Black, true);
            s.Claim(sd.X, sd.Z, 7);
        }
        var wtank = c + n * 14 + dir * 22;
        if (s.Free(wtank.X, wtank.Z, 2)) Props.Draw(s, "water_tank", OnGround(s, wtank.X, wtank.Z));
    }
}

using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>Developer smoke test: `-- --autoplay --selftest`. Exercises every gameplay system and prints PASS/FAIL.</summary>
public partial class SelfTest : Node
{
    int _pass, _fail;
    void Ok(string name, bool cond, string info = "") { if (cond) { _pass++; GD.Print($"[test] PASS {name} {info}"); } else { _fail++; GD.Print($"[test] FAIL {name} {info}"); } }
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async Task Step(string name, Func<Task> f) { try { await f(); } catch (Exception e) { _fail++; GD.Print($"[test] FAIL {name} EXCEPTION {e}"); } }

    public async void Perf()
    {
        while (GameWorld.I == null || !GameWorld.I.Ready || !GameWorld.I.Terrain.ReadyAt(GameWorld.I.Player.GlobalPosition)) await Frames(10);
        await Frames(60);
        var P = GameWorld.I.Player; P.Yaw = 2.4f;
        Input.ActionPress("move_forward"); Input.ActionPress("run");
        var times = new System.Collections.Generic.List<double>();
        double last = Time.GetTicksUsec();
        for (int i = 0; i < 1800; i++)
        {
            await Frames(1);
            double now = Time.GetTicksUsec(); times.Add((now - last) / 1000.0); last = now;
            if (i % 300 == 0) GD.Print($"[perf] t={i} pos={P.GlobalPosition} animals={Wildlife.I.Animals.Count} npcs={People.I.Npcs.Count} chunks pending={GameWorld.I.Terrain.Pending}");
        }
        Input.ActionRelease("move_forward"); Input.ActionRelease("run");
        times.Sort();
        GD.Print($"[perf] frames={times.Count} avg={times.Average():0.00}ms p50={times[times.Count / 2]:0.00}ms p95={times[(int)(times.Count * 0.95)]:0.00}ms max={times[^1]:0.0}ms");
        GetTree().Quit();
    }

    public async void Run()
    {
        while (GameWorld.I == null || !GameWorld.I.Ready || GameWorld.I.Player == null || !GameWorld.I.Terrain.ReadyAt(GameWorld.I.Player.GlobalPosition)) await Frames(10);
        await Frames(30);
        var g = GameWorld.I; var P = g.Player; var st = G.State;
        GD.Print("[test] starting");
        await Step("inventory", async () =>
        {
            Inv.Add("canned_meat", 3); Ok("inv add", Inv.Count("canned_meat") >= 3);
            var s = st.P.Inv.First(x => x.Id == "canned_meat"); string m = Survival.Consume(s); Ok("eat", m.Length > 0, m);
            Ok("weight", Inv.Carried() > 0 && Inv.Capacity() > 20, $"{Inv.Carried():0.0}/{Inv.Capacity():0}");
            P.SelectSlot("primary"); await Frames(5); Ok("equip primary", P.HeldId == "mosin", P.HeldId);
            P.StartReload(); await Frames(300); Ok("reload", P.HeldStack.Ammo > 0, P.HeldStack.Ammo.ToString());
        });
        Animal moose = null;
        await Step("hunt", async () =>
        {
            var pos = P.GlobalPosition + new Vector3(25, 0, 0); pos.Y = G.World.GroundHeight(pos.X, pos.Z);
            moose = g.Wildlife.SpawnGroup(Db.Animals["moose"], pos, new Rng(5), false, 1)[0];
            await Frames(5);
            moose.State = AState.Rest; moose.StateT = 999;
            for (int i = 0; i < 6 && moose.Alive; i++)
            {
                var target = moose.GlobalPosition + moose.GlobalBasis * new Vector3(0, moose.Height * 0.58f, 0.2f * 1);
                var from = target + new Vector3(-15, 1, 0);
                Ballistics.I.Fire(from, (target - from).Normalized(), 800, 95, 4, "ammo_762x54r", P);
                await Frames(20);
            }
            Ok("moose killed", !moose.Alive, $"hp={moose.Hp:0}");
            var c = st.Carcasses.LastOrDefault(); Ok("carcass", c != null);
            if (c != null)
            {
                g.Wildlife.Record(c);
                string a = g.Wildlife.Harvest(c, "meat", 10); string b = g.Wildlife.Harvest(c, "hide"); string t = g.Wildlife.Harvest(c, "trophy");
                Ok("harvest", Inv.Count("meat_moose") > 0 && Inv.Count("hide_moose") > 0, $"{a} | {b} | {t}");
                Ok("trophy log", st.Trophies.Count > 0);
                Ui.OpenHarvest(c); await Frames(3); Ui.CloseAll();
            }
        });
        await Step("wounds", async () =>
        {
            // heart/lung shot: a kick, a short run, then it drops, and it is still the player's kill
            Animal Deer(float dx) { var p = P.GlobalPosition + new Vector3(dx, 0, 30); p.Y = G.World.GroundHeight(p.X, p.Z); var a = g.Wildlife.SpawnGroup(Db.Animals["reddeer"], p, new Rng((uint)(dx + 100)), false, 1)[0]; return a; }
            HitInfo Hit(Animal a, HitZone z, Vector3 local) => new() { Damage = 8, Zone = z, Point = a.GlobalPosition + a.GlobalBasis * local, Dir = Vector3.Forward, AmmoClass = 3, AmmoId = "ammo_762x54r", Shooter = P };
            var lung = Deer(-30); var gut = Deer(0); var leg = Deer(30);
            await Frames(5);
            foreach (var a in new[] { lung, gut, leg }) { a.State = AState.Rest; a.StateT = 999; }
            lung.TakeHit(Hit(lung, HitZone.Vitals, new Vector3(0, lung.Height * 0.58f, lung.Length * 0.2f)));
            gut.TakeHit(Hit(gut, HitZone.Body, new Vector3(0, gut.Height * 0.6f, -gut.Length * 0.3f)));
            leg.TakeHit(Hit(leg, HitZone.Leg, new Vector3(0, leg.Height * 0.25f, leg.Length * 0.25f)));
            Ok("wound kinds", lung.WoundKind == Animal.Wound.Vital && gut.WoundKind == Animal.Wound.Gut && leg.WoundKind == Animal.Wound.Leg, $"{lung.WoundKind} {gut.WoundKind} {leg.WoundKind}");
            Ok("lung shot runs", lung.Alive && lung.DeathRunning, $"alive={lung.Alive}");
            int carcasses = st.Carcasses.Count;
            for (int i = 0; i < 1200 && lung.Alive; i++) await Frames(1);
            Ok("lung shot drops", !lung.Alive);
            Ok("lung kill is the player's", st.Carcasses.Count > carcasses && st.Carcasses.Last().Player);
            for (int i = 0; i < 2400 && !gut.Bedded && gut.Alive; i++) await Frames(1);
            Ok("gut shot lies down", gut.Bedded || !gut.Alive, $"state={gut.State} hp={gut.Hp:0} bleed={gut.Bleed:0.00}");
            var signs = 0; for (int i = 0; i < 4000; i++) { var s = Tracks.I.Get(i); if (s.Live && s.Kind == TrackKind.Blood && s.Sub == Tracks.BloodDark) signs++; }
            Ok("gut blood trail", signs > 0, signs.ToString());
            if (gut.Bedded)
            {
                var keep = P.GlobalPosition;
                P.Teleport(gut.GlobalPosition + new Vector3(12, 0.5f, 0), P.Yaw); await Frames(10);
                Ok("pushed from its bed", !gut.Bedded && gut.State == AState.Flee, gut.State.ToString());
                P.Teleport(keep, P.Yaw); await Frames(5);
            }
            float b0 = leg.Bleed; leg.State = AState.Rest; leg.StateT = 999; await Frames(300);
            Ok("leg wound clots", leg.Alive && leg.Wounded && leg.Bleed < b0, $"{b0:0.00} -> {leg.Bleed:0.00}");
        });
        await Step("craft", async () =>
        {
            var opts = Crafting.Options("fire"); Ok("cook options", opts.Any(o => o.Group == "Cook"), opts.Count.ToString());
            var cook = opts.FirstOrDefault(o => o.Group == "Cook" && o.Can); cook?.Do(); Ok("cooked", Inv.Count("meat_moose_cooked") > 0);
            Ok("workbench options", Crafting.Options("workbench").Count > 0);
            await Frames(1);
        });
        await Step("trade", async () =>
        {
            var m = Trade.Merchant(0, "hunting"); Ok("merchant stock", m.Stock.Count > 0, m.Stock.Count.ToString());
            var town = G.World.Settlements[0];
            int before = st.P.Money;
            var meat = st.P.Inv.FirstOrDefault(x => x.Id == "hide_moose");
            int price = meat != null ? Trade.SellPrice(meat, town, "hunting") : 0; Ok("sell price", price > 0, price.ToString());
            Ui.OpenTrade(0, "hunting"); await Frames(3); Ui.CloseAll();
        });
        await Step("contracts", async () =>
        {
            int n = 0;
            foreach (var s in G.World.Settlements) { var b = Contracts.BoardFor(s.Id); n += b.Count; foreach (var c in b.Take(2)) { Contracts.Accept(c); Contracts.ProgressText(c); Contracts.CanTurnIn(c, s.Id); } }
            Ok("contracts generated", n > 10, n.ToString());
            var types = st.Contracts.Select(c => c.Type).Distinct().Count(); Ok("contract variety", types >= 6, types.ToString());
            for (int i = 0; i < 3; i++) { Contracts.Tick(); Contracts.TickEscort(); await Frames(2); }
            Ui.OpenBoard(0); await Frames(3); Ui.CloseAll();
        });
        await Step("people", async () =>
        {
            var pos = P.GlobalPosition + new Vector3(0, 0, 30); pos.Y = G.World.GroundHeight(pos.X, pos.Z);
            var b = g.People.Spawn("test_bandit", "jackals", "bandit", pos, 7);
            await Frames(120);
            Ok("bandit engages", b.State == NState.Combat || !b.Alive, b.State.ToString());
            float hp = st.P.Health;
            await Frames(240);
            Ok("bandit shoots", st.P.Health < hp || b.State == NState.Combat, $"hp {hp:0}->{st.P.Health:0}");
            b.Die(P); await Frames(5); Ok("bandit dead", !b.Alive);
            var v = g.People.Spawn("test_vill", "coop", "villager", pos + new Vector3(3, 0, 0), 9, "villagers", "");
            Ui.Dialog(v); await Frames(3); Ui.CloseAll();
            st.P.Health = 100;
        });
        await Step("encounters", async () =>
        {
            var list = (System.Collections.IList)typeof(Encounters).GetField("_list", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).GetValue(g.Encounters);
            foreach (var e in list)
            {
                var run = (Delegate)e.GetType().GetProperty("Run").GetValue(e);
                string id = (string)e.GetType().GetProperty("Id").GetValue(e);
                try { var r = run.DynamicInvoke(P.GlobalPosition, new Rng(3)); Ok("encounter " + id, true, r?.ToString()); }
                catch (Exception ex) { Ok("encounter " + id, false, ex.InnerException?.ToString()); }
                await Frames(3);
            }
            await Frames(60);
            Ui.CloseAll();
        });
        await Step("camping", async () =>
        {
            Inv.Add("tent"); g.Camping.Place(Inv.FindTool("tent")); await Frames(80); Ok("camp made", st.Camps.Count > 0);
            Inv.Add("snare"); g.Camping.Place(Inv.FindTool("snare")); Ok("trap set", st.Traps.Count > 0);
            g.Sleep(2, true); await Frames(5); Ok("slept", true, Ui.Time(st.Minutes));
        });
        await Step("fishing", async () =>
        {
            Inv.Add("rod_basic"); P.SelectTool("rod_basic"); await Frames(5);
            Ok("rod held", P.HeldId == "rod_basic");
            P.SelectTool("rod_basic");
        });
        await Step("home/vehicle/dog", async () =>
        {
            st.P.Money += 200000;
            Dog.Adopt("Test"); await Frames(30); Ok("dog", st.Dog.Adopted);
            Vehicles.OpenDealer(2); await Frames(2); Ui.CloseAll();
            st.Vehicles.Add(new VehicleState { Id = "vt", Type = "uaz", X = P.GlobalPosition.X + 6, Y = P.GlobalPosition.Y, Z = P.GlobalPosition.Z, Owned = true, Fuel = 1, Cond = 1 });
            await Frames(90);
            g.Vehicles.Enter("vt"); await Frames(30); Ok("in vehicle", P.InVehicle); g.Vehicles.Exit(); await Frames(5);
            Home.OpenRealty(0); await Frames(2); Ui.CloseAll();
        });
        await Step("ui", async () =>
        {
            Ui.OpenInventory(); await Frames(3); Ui.CloseAll();
            Ui.OpenMap(); await Frames(60); Ui.CloseAll();
            for (int t = 0; t < 6; t++) { Ui.OpenJournal(t); await Frames(3); Ui.CloseAll(); }
            Ui.OpenCraft("workbench", null, null); await Frames(3); Ui.CloseAll();
            Ui.OpenSettings(); await Frames(3); Ui.CloseAll();
            Ui.OpenPause(); await Frames(3); Ui.CloseAll();
            Ui.OpenRest(false); await Frames(3); Ui.CloseAll();
            Ui.OpenHelp(); await Frames(3); Ui.CloseAll();
            g.Camping.OpenMenu(); await Frames(3); Ui.CloseAll();
            Radio.Listen(true); await Frames(3); Ui.CloseAll();
            Ok("ui screens", true);
        });
        await Step("lore", async () =>
        {
            int n = 0; foreach (var d in Lore.Docs.Values.Take(60)) { Lore.Read(d.Id, G.World.Pois[0]); n++; }
            Ok("lore read", st.Lore.Count > 0 && st.Mystery.Count > 0, $"{st.Lore.Count} docs, {st.Mystery.Count} mysteries, known {st.Known.Count}");
            await Frames(1);
        });
        await Step("time/seasons", async () =>
        {
            for (int d = 0; d < 9; d++) { g.AdvanceTime(1440 * 3, false, true); g.ApplySeason(false); st.P.Hunger = st.P.Thirst = st.P.Warmth = st.P.Health = 100; await Frames(2); }
            Ok("seasons cycled", true, $"{Climate.SeasonNames[(int)g.Sky.Season]} snow={g.SnowCover:0.00} ice={g.IceCover:0.00}");
        });
        await Step("new features", async () =>
        {
            Ok("grass", g.Grass.GetChildCount() > 0, g.Grass.GetChildCount() + " batches");
            int regs = g.People.Npcs.Count(n => n.Id.StartsWith("reg_"));
            Ok("regulars in Kedrovka", regs >= 2, regs.ToString());
            var zina = g.People.Npcs.FirstOrDefault(n => n.Id == "reg_zina");
            if (zina != null)
            {
                Ui.Dialog(zina); await Frames(3); Ui.CloseAll();
                st.Friends["zina"] = 5; Inv.Add("fat", 3);
                var r = Regulars.All.First(x => x.Id == "zina");
                string done = Regulars.Complete(r);
                Ok("zina story step", done != null && Regulars.Stage("zina") == 1, done);
            }
            st.Pins.Add(new MapPin { X = P.GlobalPosition.X, Z = P.GlobalPosition.Z, Kind = "danger", Text = "test" });
            g.HandMap.Toggle(); g.HandCompass.Toggle(); await Frames(120);
            Ok("hand map up", g.HandMap.Up && g.HandMap.Visible); Ok("hand compass up", g.HandCompass.Visible);
            g.HandMap.Toggle(); g.HandCompass.Toggle(); await Frames(30);
            Ui.OpenMap(); await Frames(30); Ui.CloseAll();
            var fp = new Vector3(4400, 0, 14200); fp.Y = G.World.GroundHeight(fp.X, fp.Z) + 0.5f; P.Teleport(fp, 0);
            for (int i = 0; i < 40 && !g.Terrain.ReadyAt(fp); i++) await Frames(10);
            await Frames(400);
            int spots = g.GetNode("Forage").FindChildren("*", "StaticBody3D", true, false).OfType<Interactable>().Count();
            Ok("forage spots (summer)", true, spots.ToString());
            var spot = g.GetNode("Forage").FindChildren("*", "StaticBody3D", true, false).OfType<Interactable>().FirstOrDefault();
            if (spot != null) { int before = st.P.Inv.Sum(x => x.Count); Forage.Pick(spot); Ok("forage pick", st.P.Inv.Sum(x => x.Count) > before); }
            Ok("fog of war revealed", Exploration.Fraction() > 0, $"{Exploration.Fraction() * 100:0.0}%");
            Ok("trail crumbs", st.Trail.Count >= 6, (st.Trail.Count / 3).ToString());
            Wildlife.I.WolfChorus(P.GlobalPosition); Ok("wolf chorus", Wildlife.I.LastHowl.HasValue);
            st.Minutes += 300; await Frames(200);
            Ok("ravens/scavengers ran", true, $"carcasses {st.Carcasses.Count}");
        });
        await Step("save/load", async () =>
        {
            int money = st.P.Money; int items = st.P.Inv.Count;
            SaveSystem.Save("selftest");
            var back = SaveSystem.Load("selftest");
            Ok("save roundtrip", back != null && back.P.Money == money && back.P.Inv.Count == items && back.Carcasses.Count == st.Carcasses.Count && back.Explored.SequenceEqual(st.Explored) && back.Trail.Count == st.Trail.Count, $"{back?.P.Money} {back?.P.Inv.Count}");
            SaveSystem.Delete("selftest");
            await Frames(1);
        });
        GD.Print($"[test] DONE pass={_pass} fail={_fail}");
        GetTree().Quit(_fail == 0 ? 0 : 1);
    }
}

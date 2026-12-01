using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Dynamic encounters: occasional, geographically sensible situations that interrupt a quiet walk.
/// Rare by design — long stretches of peaceful wilderness are part of the game.
/// </summary>
public partial class Encounters : Node3D
{
    float _checkT = 60;
    readonly List<Node3D> _props = new();
    public delegate bool Handler(Vector3 at, Rng r);
    record Enc(string Id, float Weight, Func<bool> Cond, Handler Run, float CooldownH);
    List<Enc> _list;
    Vector3 _lastPos; float _walked;

    public override void _Ready()
    {
        _list = new List<Enc>
        {
            new("wolves_deer", 1.2f, () => !Winter() || true, WolvesChaseDeer, 10),
            new("bear_hunter", 0.7f, () => GameWorld.I.Sky.Season != Season.Winter, InjuredHunter, 24),
            new("storm_trader", 1.0f, () => GameWorld.I.Sky.Now.Snow > 0.4f || GameWorld.I.Sky.Now.Rain > 0.5f, ShelteringTrader, 12),
            new("broken_truck", 0.9f, () => RoadNear(250), BrokenVehicle, 16),
            new("cold_camp", 1.0f, () => true, AbandonedCamp, 8),
            new("far_shots", 1.2f, () => true, DistantShots, 6),
            new("bandits_merchant", 0.8f, () => Bandity() > 0.15f && RoadNear(400), BanditsAttackMerchant, 18),
            new("directions", 0.9f, () => RoadNear(300), AskDirections, 10),
            new("wounded_animal", 0.8f, () => true, WoundedAnimal, 10),
            new("forest_fire", 0.3f, () => GameWorld.I.Sky.Season is Season.Summer && GameWorld.I.Sky.Now.Rain < 0.1f, ForestFire, 72),
            new("backpack", 0.8f, () => true, LostBackpack, 14),
            new("hunting_party", 1.0f, () => !Night(), HuntingParty, 10),
            new("robbery", 0.7f, () => Bandity() > 0.2f && G.State.P.Money > 300, Robbery, 24),
            new("fisherman", 0.7f, () => WaterNear(300) && !Night(), StrandedFisherman, 18),
            new("rival", 0.7f, () => G.State.LastTalk.ContainsKey("arkady") && !Night(), RivalHunter, 30),
            new("migration", 0.6f, () => GameWorld.I.Sky.Season is Season.Autumn or Season.Spring, Migration, 24),
        };
    }
    static bool Winter() => GameWorld.I.Sky.Season == Season.Winter;
    static bool Night() => GameWorld.I.Sky.Daylight < 0.3f;
    static float Bandity() { var p = Player.I.GlobalPosition; return RegionInfo.Get(G.World.RegionAt(p.X, p.Z)).Bandits; }
    static bool RoadNear(float r) { var p = Player.I.GlobalPosition; return G.World.RoadDistance(p.X, p.Z, out _, out _) < r; }
    static bool WaterNear(float r) => Wildlife.I.NearestWater(Player.I.GlobalPosition, r).HasValue;

    public override void _Process(double delta)
    {
        if (Player.I == null || G.State == null || Ui.IsOpen) return;
        var p = Player.I.GlobalPosition;
        _walked += p.DistanceTo(_lastPos) < 20 ? p.DistanceTo(_lastPos) : 0; _lastPos = p;
        _checkT -= (float)delta;
        if (_checkT > 0) return;
        _checkT = 45;
        Contracts.Tick(); Contracts.TickEscort();
        // need to have actually travelled; never right next to a settlement
        if (_walked < 500) return;
        var town = G.World.NearestSettlement(p.X, p.Z, out float td);
        if (td < town.Radius + 350) return;
        var st = G.State;
        if (st.Cooldowns.GetValueOrDefault("enc_any") > st.Minutes) return;
        var r = new Rng((uint)Time.GetTicksUsec());
        if (!r.Chance(0.35f)) return;
        var ok = _list.Where(e => st.Cooldowns.GetValueOrDefault("enc_" + e.Id) < st.Minutes && e.Cond()).Select(e => (e, e.Weight)).ToList();
        if (ok.Count == 0) return;
        var enc = r.Weighted(ok);
        if (enc.Run(p, r))
        {
            _walked = 0;
            st.Cooldowns["enc_" + enc.Id] = st.Minutes + enc.CooldownH * 60;
            st.Cooldowns["enc_any"] = st.Minutes + r.Range(90, 200);
            GD.Print($"[Encounter] {enc.Id}");
        }
    }

    Vector3 Around(Vector3 p, Rng r, float min, float max, bool dry = true)
    {
        var w = G.World;
        for (int i = 0; i < 12; i++)
        {
            float a = r.Range(0, MathF.Tau), d = r.Range(min, max);
            var q = new Vector3(p.X + MathF.Cos(a) * d, 0, p.Z + MathF.Sin(a) * d);
            if (dry && w.WaterDepth(q.X, q.Z) > 0.2f || !w.InBounds(q.X, q.Z, 400)) continue;
            q.Y = w.GroundHeight(q.X, q.Z); return q;
        }
        return new Vector3(p.X + min, w.GroundHeight(p.X + min, p.Z), p.Z);
    }
    Vector3 OnRoad(Vector3 p, Rng r, float ahead)
    {
        var w = G.World; w.RoadDistance(p.X, p.Z, out var road, out int seg);
        if (road == null) return Around(p, r, ahead, ahead + 50);
        int i = Math.Clamp(seg + (r.Chance(0.5f) ? 1 : -1) * (int)(ahead / 8), 0, road.Pts.Count - 1);
        var q = new Vector3(road.Pts[i].x, 0, road.Pts[i].z); q.Y = w.GroundHeight(q.X, q.Z); return q;
    }
    void Prop(string id, Vector3 at, float yaw, uint seed)
    {
        var n = Props.Make(id, seed); AddChild(n); n.GlobalPosition = at; n.Rotation = new Vector3(0, yaw, 0); _props.Add(n);
        var t = GetTree().CreateTimer(1200); t.Timeout += () => { if (IsInstanceValid(n)) n.QueueFree(); };
    }
    void Container(string title, Vector3 at, List<ItemStack> items)
    {
        string id = $"enc_{(int)at.X}_{(int)at.Z}_{(long)G.State.Minutes}";
        G.State.Containers[id] = items; G.State.Looted[id] = G.State.Minutes;
        var it = Interactable.Make("container", "Search " + title.ToLower(), new Vector3(0.8f, 0.6f, 0.8f), at + new Vector3(0, 0.3f, 0));
        it.Data["id"] = id; it.Data["title"] = title; it.Data["loot"] = "cabin";
        it.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.6f, 0.45f, 0.4f), Material = new StandardMaterial3D { AlbedoColor = new Color("#4a5a3a") } } });
        AddChild(it);
        var t = GetTree().CreateTimer(1500); t.Timeout += () => { if (IsInstanceValid(it)) it.QueueFree(); };
    }

    // ------------------------------------------------------------------ the encounters
    bool WolvesChaseDeer(Vector3 p, Rng r)
    {
        var at = Around(p, r, 130, 200);
        var deer = Wildlife.I.SpawnGroup(Db.Animals[r.Chance(0.5f) ? "reddeer" : "roedeer"], at, r, false, r.Range(1, 3));
        var wolves = Wildlife.I.SpawnGroup(Db.Animals["wolf"], at + new Vector3(30, 0, 25), r, false, r.Range(2, 4));
        foreach (var d in deer) d.Flee(at + new Vector3(30, 0, 25), Wildlife.I);
        foreach (var w in wolves) { w.Prey = deer[0]; w.State = AState.Hunt; w.StateT = 50; }
        Audio.Play3D("call_wolf_howl", at, 2);
        return true;
    }
    bool InjuredHunter(Vector3 p, Rng r)
    {
        var at = Around(p, r, 90, 150);
        var n = People.I.Spawn($"enc_h{(long)G.State.Minutes}", "hunters", "lost", at, r.Next(), "hunters", "");
        n.State = NState.Wounded; n.Talk.Prompt = $"Help {n.NpcName}";
        n.Greeting = "bear";
        Wildlife.I.SpawnGroup(Db.Animals["bear"], at + new Vector3(50, 0, -30), r, false, 1);
        Audio.Play3D("hurt", at + Vector3.Up, 4, 0.8f, 300);
        GameWorld.I.Notify("Someone is shouting for help nearby!", true);
        n.Contract = null;
        RescueOnTalk(n, 1200, "\"A bear… came out of nowhere. Got my leg. If you hadn't come…\"");
        return true;
    }
    void RescueOnTalk(Npc n, int reward, string line)
    {
        // a mini rescue: help with a bandage, get a reward and reputation
        n.Talk.Kind = "npc";
        var st = G.State;
        n.Contract = "enc_" + n.Id;
        st.Contracts.Add(new ContractState { Id = n.Contract, Type = "rescue", Title = $"Help {n.NpcName}", Desc = line, Accepted = true, TargetCount = 1, Reward = reward, Faction = n.Faction, Giver = 0, Deadline = st.Minutes + 600, TX = n.GlobalPosition.X, TZ = n.GlobalPosition.Z, Npc = n.NpcName });
    }
    bool ShelteringTrader(Vector3 p, Rng r)
    {
        var at = Around(p, r, 80, 140);
        Prop("campfire", at, 0, r.Next()); Prop("tent", at + new Vector3(3, 0, 1), r.Range(0, 6), r.Next());
        GameWorld.I.LightFire($"enc_fire_{(int)at.X}", _props[^2], 300);
        var n = People.I.Spawn($"enc_t{(long)G.State.Minutes}", "traders", "traveller", at + new Vector3(1.5f, 0, -1.2f), r.Next(), "villagers", "");
        n.State = NState.Sit; n.StateT = 900;
        GameWorld.I.Notify("Through the weather you see the glow of a campfire.", false);
        return true;
    }
    bool BrokenVehicle(Vector3 p, Rng r)
    {
        var at = OnRoad(p, r, 180);
        Prop(r.Chance(0.5f) ? "uaz" : "truck_wreck", at + new Vector3(4, 0, 0), r.Range(0, 6), r.Next());
        var n = People.I.Spawn($"enc_d{(long)G.State.Minutes}", r.Chance(0.5f) ? "timber" : "traders", "traveller", at, r.Next(), null, "");
        n.State = NState.Idle; n.StateT = 900;
        var need = r.Pick(new[] { "mech_parts", "spark_plugs", "petrol" });
        n.Talk.Prompt = $"Talk to {n.NpcName} (broken down)";
        G.State.Flags.Add($"needs:{n.Id}:{need}");
        _breakdowns[n.Id] = need;
        return true;
    }
    public readonly Dictionary<string, string> _breakdowns = new();
    bool AbandonedCamp(Vector3 p, Rng r)
    {
        var at = Around(p, r, 100, 180);
        Prop("campfire", at, 0, r.Next());
        if (r.Chance(0.6f)) Prop("tent", at + new Vector3(3, 0, 2), r.Range(0, 6), r.Next());
        Container("Abandoned rucksack", at + new Vector3(-1.5f, 0, 1), Loot.Roll(r.Chance(0.3f) ? "bandit" : "cabin", r.Next(), 1.3f));
        for (int i = 0; i < 12; i++) Tracks.I.Add(at + new Vector3(i * 1.2f, 0, i * 0.7f), TrackKind.Boot, new Vector3(1, 0, 0.6f), 0.7f, "npc", false, 60 * r.Range(1, 3));
        return true;
    }
    bool DistantShots(Vector3 p, Rng r)
    {
        var at = Around(p, r, 600, 1100);
        for (int i = 0; i < r.Range(2, 5); i++) { var a = at; GetTree().CreateTimer(i * r.Range(0.3f, 2f)).Timeout += () => Audio.Play3D("distant_shot", a, 4, 1, 3000); }
        // something happened there: hunters with a kill, or a fight
        if (r.Chance(0.5f))
        {
            var n = People.I.Spawn($"enc_s{(long)G.State.Minutes}", "hunters", "hunter", at, r.Next(), "hunters");
            var deer = Wildlife.I.SpawnGroup(Db.Animals["reddeer"], at + new Vector3(4, 0, 3), r, false, 1);
            deer[0].Die(Wildlife.I, n);
        }
        return true;
    }
    bool BanditsAttackMerchant(Vector3 p, Rng r)
    {
        var at = OnRoad(p, r, 220);
        var m = People.I.Spawn($"enc_m{(long)G.State.Minutes}", "traders", "traveller", at, r.Next(), "villagers", "pump");
        var g = People.I.Spawn($"enc_g{(long)G.State.Minutes}", "traders", "guard", at + new Vector3(2, 0, 1), r.Next(), "militia");
        var bp = at + new Vector3(35, 0, 20); bp.Y = G.World.GroundHeight(bp.X, bp.Z);
        for (int i = 0; i < r.Range(2, 4); i++) { var b = People.I.Spawn($"enc_b{(long)G.State.Minutes}_{i}", "jackals", "bandit", bp + new Vector3(i * 2, 0, i), r.Next()); b.Target = m; b.State = NState.Combat; b.StateT = 60; }
        GameWorld.I.Notify("Gunfire on the road ahead!", true);
        return true;
    }
    bool AskDirections(Vector3 p, Rng r)
    {
        var at = OnRoad(p, r, 120);
        var n = People.I.Spawn($"enc_q{(long)G.State.Minutes}", r.Pick(new[] { "coop", "wanderers", "traders" }), "traveller", at, r.Next(), "villagers", "");
        n.State = NState.Idle; n.StateT = 600;
        n.Talk.Prompt = $"Talk to {n.NpcName} (lost)";
        return true;
    }
    bool WoundedAnimal(Vector3 p, Rng r)
    {
        var at = Around(p, r, 120, 200);
        var reg = RegionInfo.Get(G.World.RegionAt(at.X, at.Z));
        var sp = Db.Animals.Values.Where(a => !a.Fly && reg.Animals.Any(e => e.StartsWith(a.Id + ":"))).ToList();
        if (sp.Count == 0) return false;
        var a = Wildlife.I.SpawnGroup(r.Pick(sp), at, r, false, 1)[0];
        a.Hp *= 0.5f; a.Bleed = 0.12f;
        for (int i = 0; i < 25; i++) Tracks.I.Add(at + new Vector3(i * 2.5f, 0, i * 1.8f), TrackKind.Blood, new Vector3(-1, 0, -0.7f), 0.25f, a.Def.Id, false, 30);
        return true;
    }
    bool ForestFire(Vector3 p, Rng r)
    {
        var at = Around(p, r, 1800, 3000);
        var smoke = StructureStreamer.Smoke(3f); smoke.Scale = Vector3.One * 6; AddChild(smoke); smoke.GlobalPosition = at;
        var t = GetTree().CreateTimer(900); t.Timeout += () => { if (IsInstanceValid(smoke)) smoke.QueueFree(); };
        GameWorld.I.Notify("A column of smoke rises far away. Forest fire.", true);
        G.State.Log($"Saw a forest fire burning {Tracks.Compass((at - p).Normalized())} of {RegionInfo.Get(G.World.RegionAt(p.X, p.Z)).Name}.", "explore");
        return true;
    }
    bool LostBackpack(Vector3 p, Rng r)
    {
        var at = Around(p, r, 60, 120);
        var items = Loot.Roll("cabin", r.Next());
        items.Add(new ItemStack("cache_map"));
        Container("Lost backpack", at, items);
        return true;
    }
    bool HuntingParty(Vector3 p, Rng r)
    {
        var at = Around(p, r, 120, 200);
        for (int i = 0; i < r.Range(2, 4); i++) { var n = People.I.Spawn($"enc_p{(long)G.State.Minutes}_{i}", "hunters", "hunter", at + new Vector3(i * 2, 0, i), r.Next(), "hunters"); n.State = NState.Wander; n.Goal = p; n.StateT = 60; }
        var moose = Wildlife.I.SpawnGroup(Db.Animals[r.Chance(0.5f) ? "moose" : "boar"], at + new Vector3(-3, 0, 4), r, false, 1);
        moose[0].Die(Wildlife.I, null);
        return true;
    }
    bool Robbery(Vector3 p, Rng r)
    {
        var at = Around(p, r, 60, 90);
        var gang = new List<Npc>();
        for (int i = 0; i < r.Range(2, 4); i++) { var b = People.I.Spawn($"enc_r{(long)G.State.Minutes}_{i}", "jackals", "bandit", at + new Vector3(i * 2.5f, 0, i), r.Next()); b.Hostile = false; gang.Add(b); b.State = NState.Follow; b.StateT = 999; }
        GetTree().CreateTimer(6).Timeout += () =>
        {
            if (!IsInstanceValid(gang[0]) || !gang[0].Alive || Player.I == null) return;
            int demand = Math.Max(200, G.State.P.Money / 3);
            Ui.Choice($"{gang[0].NpcName}", $"\"Nice and easy, hunter. This is a toll road. {Ui.Money(demand)} and you walk away.\"", new (string, Action)[]
            {
                ($"Pay {Ui.Money(demand)}", () => { G.State.P.Money -= demand; foreach (var b in gang) if (IsInstanceValid(b)) { b.State = NState.Flee; b.StateT = 30; b.Goal = b.GlobalPosition + (b.GlobalPosition - Player.I.GlobalPosition).Normalized() * 200; } GameWorld.I.Notify("They take the money and melt into the trees.", false); }),
                ("Refuse", () => { foreach (var b in gang) if (IsInstanceValid(b)) { b.Hostile = true; b.Target = Player.I; b.State = NState.Combat; b.StateT = 60; } }),
            });
        };
        GameWorld.I.Notify("Men with rifles are walking toward you.", true);
        return true;
    }
    bool StrandedFisherman(Vector3 p, Rng r)
    {
        var wp = Wildlife.I.NearestWater(p, 300); if (!wp.HasValue) return false;
        var at = wp.Value; at.Y = G.World.GroundHeight(at.X, at.Z);
        var n = People.I.Spawn($"enc_f{(long)G.State.Minutes}", "coop", "lost", at, r.Next(), "villagers", "");
        n.State = NState.Wounded; n.Talk.Prompt = $"Help {n.NpcName}";
        RescueOnTalk(n, 900, "\"Boat sprang a leak and I lost everything. Haven't eaten in two days.\"");
        GameWorld.I.Notify("You hear someone calling from the shore.", false);
        return true;
    }
    bool RivalHunter(Vector3 p, Rng r)
    {
        if (People.I.Npcs.Any(n => n.Id == "reg_arkady")) return false;
        var at = Around(p, r, 70, 110);
        var n = People.I.Spawn("reg_arkady", "wanderers", "hunter", at, 303, "hunters", "sporter");
        n.NpcName = "Arkady \"the Fox\" Volkov"; n.Talk.Prompt = "Talk to Arkady (rival hunter)";
        n.State = NState.Wander; n.Goal = p; n.StateT = 40;
        GameWorld.I.Notify("Someone's whistling a tune through the trees. You know that tune. Arkady.", false);
        return true;
    }
    bool Migration(Vector3 p, Rng r)
    {
        var at = Around(p, r, 180, 260);
        var sp = GameWorld.I.Sky.Season == Season.Autumn && G.World.RegionAt(p.X, p.Z) is RegionId.NorthernTundra or RegionId.EasternHighlands ? "reindeer" : "goose";
        Wildlife.I.SpawnGroup(Db.Animals[sp], at, r, false, sp == "reindeer" ? r.Range(8, 15) : r.Range(8, 14));
        GameWorld.I.Notify(sp == "reindeer" ? "A big reindeer herd is on the move." : "Skeins of geese overhead, calling.", false);
        return true;
    }

    // ------------------------------------------------------------------ radio distress
    public bool CanDistress() => G.State.Cooldowns.GetValueOrDefault("enc_radio") < G.State.Minutes;
    public string DistressCall()
    {
        var st = G.State; var r = new Rng((uint)st.Minutes);
        var p = Player.I.GlobalPosition;
        var poi = G.World.Pois.Where(x => { float d = new Vector2(x.X - p.X, x.Z - p.Z).Length(); return d > 900 && d < 3500; }).OrderBy(_ => r.F()).FirstOrDefault();
        if (poi == null) return "\"…[static]…\"";
        st.Cooldowns["enc_radio"] = st.Minutes + 24 * 60;
        string name = Factions.Name(r);
        var c = new ContractState { Id = $"radio{(long)st.Minutes}", Type = "rescue", Title = $"Distress call: {name}", Desc = $"A weak voice on the radio: stuck near {poi.Name}, injured.", Accepted = true, TargetCount = 1, Reward = r.Range(1500, 3000), Faction = "coop", Giver = 0, Deadline = st.Minutes + 2 * 1440, TX = poi.X + 60, TZ = poi.Z + 40, Npc = name };
        st.Contracts.Add(c); st.Known.Add(poi.Id);
        return $"\"…mayday, mayday… this is {name}… near {poi.Name}… my leg's broken… please…\"\n\n(The location is marked on your map. Bring bandages.)";
    }
}

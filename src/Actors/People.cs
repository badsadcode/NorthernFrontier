using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Everyone who isn't you: settlement residents and traders (spawned when a settlement is built), bandits at
/// hideouts, hunters, travellers on the roads and patrols in bandit country. Only people near the player exist.
/// </summary>
public partial class People : Node3D
{
    public static People I;
    public readonly List<Npc> Npcs = new();
    readonly Dictionary<string, List<Npc>> _byKey = new();
    static Dictionary<string, List<string>> _bodies;
    float _spawnT = 5, _thinkT;
    public event Action<Npc, object> NpcKilled;

    public override void _Ready()
    {
        I = this;
        var s = GameWorld.I.Structures;
        s.Built += OnBuilt; s.Unbuilt += OnUnbuilt;
    }

    public static string Body(string folder, uint seed)
    {
        if (_bodies == null)
        {
            _bodies = new();
            foreach (var f in new[] { "hunters", "villagers", "workers", "militia", "jackals", "mercs" })
            {
                var l = new List<string>();
                using var d = DirAccess.Open($"res://assets/characters/{f}");
                if (d != null) foreach (var file in d.GetFiles())
                {
                    string n = file.EndsWith(".import") ? file[..^7] : file.EndsWith(".remap") ? file[..^6] : file;
                    if (n.EndsWith(".glb") && !l.Contains($"res://assets/characters/{f}/{n}")) l.Add($"res://assets/characters/{f}/{n}");
                }
                _bodies[f] = l;
            }
        }
        var list = _bodies.GetValueOrDefault(folder);
        if (list == null || list.Count == 0) list = _bodies["villagers"];
        return list[(int)(seed % (uint)list.Count)];
    }

    public Npc Spawn(string id, string faction, string role, Vector3 pos, uint seed, string bodyFolder = null, string weapon = null, string key = null)
    {
        var f = Factions.Get(faction);
        var r = new Rng(seed);
        if (weapon == "" ) weapon = null;
        else if (weapon == null && role is "bandit" or "guard" or "hunter" or "merc" or "traveller") weapon = role == "traveller" && r.Chance(0.5f) ? null : r.Pick(f.Weapons);
        var n = Npc.Create(id, faction, role, Body(bodyFolder ?? f.Bodies, seed), weapon, seed);
        n.Home = pos; n.Position = pos;
        AddChild(n);
        n.Rotation = new Vector3(0, r.Range(0, MathF.Tau), 0);
        n.Died += OnDied;
        Npcs.Add(n);
        if (key != null) { if (!_byKey.TryGetValue(key, out var l)) _byKey[key] = l = new(); l.Add(n); }
        return n;
    }

    void OnBuilt(string key, Node3D root, Settlement s, Poi poi)
    {
        var markers = root.FindChildren("*", "Marker3D", true, false).Cast<Marker3D>().Where(m => m.IsInGroup("npc_spawn")).ToList();
        var st = G.State;
        int i = 0;
        bool night = GameWorld.I.Sky.Hour < 6 || GameWorld.I.Sky.Hour > 22;
        if (s != null)
        {
            string folder = s.Kind switch { SettlementKind.HuntingVillage or SettlementKind.TradingPost => "hunters", SettlementKind.MiningSettlement or SettlementKind.LoggingCamp => "workers", _ => "villagers" };
            foreach (var m in markers)
            {
                string role = m.HasMeta("role") ? (string)m.GetMeta("role") : "villager";
                string id = $"{key}_{i++}";
                if (st.Cooldowns.TryGetValue("dead:" + id, out var until) && until > st.Minutes) continue;
                if (role == "villager" && (night ? Hash.F(i, s.Id, 5) < 0.75f : Hash.F(i, s.Id, 5) < 0.25f)) continue;
                string fac = role == "guard" ? "militia" : s.Faction;
                var n = Spawn(id, fac, role, m.GlobalPosition, Hash.U(i, s.Id, 99), role == "guard" ? "militia" : Hash.F(i, s.Id, 3) < 0.6f ? folder : "villagers", role is "trader" or "villager" ? "" : null, key);
                n.Settlement = s.Id; n.Service = m.HasMeta("service") ? (string)m.GetMeta("service") : null;
                n.Rotation = new Vector3(0, m.GlobalRotation.Y, 0);
                if (n.Service != null) n.Talk.Prompt = $"Talk to {n.NpcName} ({ServiceName(n.Service)})";
            }
            Regulars.Populate(s, root, _byKey.GetValueOrDefault(key) ?? new List<Npc>(), this, key);
        }
        else if (poi != null)
        {
            int week = (int)(st.Minutes / (1440 * 6));
            bool cleared = st.Cooldowns.TryGetValue("cleared:" + key, out var cu) && cu > st.Minutes;
            float occ = poi.Kind == PoiKind.BanditHideout ? 1f : RegionInfo.Get(poi.Region).Bandits * (poi.Kind is PoiKind.MilitaryBase or PoiKind.Factory or PoiKind.AbandonedVillage ? 0.6f : 0.25f);
            bool occupied = !cleared && Hash.F(poi.Id, week, 31) < occ;
            foreach (var m in markers)
            {
                string role = m.HasMeta("role") ? (string)m.GetMeta("role") : "bandit";
                string id = $"{key}_{i++}";
                if (role == "bandit" && occupied && Hash.F(i, poi.Id, week) < 0.85f)
                {
                    bool merc = poi.Kind == PoiKind.MilitaryBase && Hash.F(poi.Id, 3, week) < 0.4f;
                    Spawn(id, merc ? "mercs" : "jackals", merc ? "merc" : "bandit", m.GlobalPosition, Hash.U(i, poi.Id, (uint)week), null, null, key);
                }
                else if (role == "hunter" && Hash.F(poi.Id, week, 7) < 0.4f)
                {
                    var n = Spawn(id, "hunters", "hunter", m.GlobalPosition, Hash.U(i, poi.Id, (uint)week), "hunters", null, key);
                    n.State = NState.Sit; n.StateT = 120;
                }
            }
        }
    }
    public static string ServiceName(string s) => s switch { "general" => "General store", "hunting" => "Hunting supplies", "gunsmith" => "Gunsmith", "butcher" => "Butcher", "tavern" => "Tavern", "doctor" => "Doctor", "mechanic" => "Mechanic", "fishing" => "Fishing tackle", "realty" => "Land office", "lodging" => "Lodging", _ => s };

    void OnUnbuilt(string key)
    {
        if (!_byKey.TryGetValue(key, out var l)) return;
        foreach (var n in l) { Npcs.Remove(n); if (IsInstanceValid(n)) n.QueueFree(); }
        _byKey.Remove(key);
    }

    void OnDied(Npc n, object killer)
    {
        var st = G.State;
        st.Cooldowns["dead:" + n.Id] = st.Minutes + 5 * 1440;
        if (killer is Player)
        {
            if (n.Faction == "jackals") { st.AddRep("militia", 2); st.AddRep("coop", 1); st.AddRep("jackals", -3); st.Stat("bandits"); Skills.Gain("shooting", 6); }
            else if (n.Hostile) st.AddRep(n.Faction, -5);
            else { st.AddRep(n.Faction, -30); st.AddRep("militia", -20); GameWorld.I.Notify("You killed an innocent person. Word will get around.", true); }
        }
        // hideout cleared?
        foreach (var (key, l) in _byKey)
        {
            if (!l.Contains(n) || !key.StartsWith("poi")) continue;
            if (l.All(x => !x.Alive || x.Faction != "jackals" && x.Faction != "mercs"))
            {
                st.Cooldowns["cleared:" + key] = st.Minutes + 6 * 1440;
                var poi = G.World.Pois[int.Parse(key[3..])];
                if (poi.Kind == PoiKind.BanditHideout || l.Count >= 3) { GameWorld.I.Notify($"{poi.Name} is clear.", true); st.Log($"Cleared the Jackals out of {poi.Name}.", "combat"); st.AddRep("militia", 5); st.AddRep("coop", 4); }
            }
        }
        NpcKilled?.Invoke(n, killer);
    }

    public void Alert(Npc n)
    {
        foreach (var o in Npcs) if (o != n && o.Alive && o.Faction == n.Faction && o.State != NState.Combat && o.GlobalPosition.DistanceTo(n.GlobalPosition) < 70) { o.Target = n.Target; o.State = NState.Combat; o.StateT = 60; }
        if (n.Faction == "jackals" && n.Target is Player && G.State.Cooldowns.GetValueOrDefault("shout") < G.State.Minutes) { G.State.Cooldowns["shout"] = G.State.Minutes + 30; GameWorld.I.Notify($"{n.NpcName}: \"Hey! You there!\"", true); }
    }

    public void Arrived(Npc n) { Contracts.OnArrive(n); Npcs.Remove(n); n.QueueFree(); foreach (var l in _byKey.Values) l.Remove(n); }

    public float Danger(Vector3 p)
    {
        float d = 0;
        foreach (var n in Npcs) if (n.Alive && n.State == NState.Combat && n.GlobalPosition.DistanceTo(p) < 150) d = 1;
        foreach (var a in Wildlife.I?.Animals ?? new()) if (a.Alive && a.State == AState.Charge && a.GlobalPosition.DistanceTo(p) < 80) d = 1;
        return d;
    }
    public bool HostileNear(Vector3 p, float r) => Npcs.Any(n => n.Alive && n.Hostile && n.Weapon != null && n.State != NState.Surrender && n.GlobalPosition.DistanceTo(p) < r);

    public override void _Process(double delta)
    {
        if (Player.I == null || G.State == null) return;
        float dt = (float)delta;
        foreach (var n in Npcs.ToArray()) if (IsInstanceValid(n)) n.Think(dt, this);
        // tidy: far-away free spawns (travellers, patrols) go away
        var pp = Player.I.GlobalPosition;
        foreach (var n in Npcs.ToArray())
        {
            if (!IsInstanceValid(n)) { Npcs.Remove(n); continue; }
            if (_byKey.Values.Any(l => l.Contains(n))) continue;
            if (n.GlobalPosition.DistanceTo(pp) > 700 || !n.Alive && n.GlobalPosition.DistanceTo(pp) > 250) { Npcs.Remove(n); n.QueueFree(); }
        }
        _spawnT -= dt;
        if (_spawnT <= 0) { _spawnT = 25; WildSpawn(pp); }
    }

    int _serial;
    void WildSpawn(Vector3 pp)
    {
        var w = G.World; var r = new Rng((uint)Time.GetTicksUsec());
        int free = Npcs.Count(n => n.Alive && !_byKey.Values.Any(l => l.Contains(n)));
        if (free >= 6) return;
        var town = w.NearestSettlement(pp.X, pp.Z, out float td);
        if (td < town.Radius + 200) return;
        var reg = RegionInfo.Get(w.RegionAt(pp.X, pp.Z));
        float roll = r.F();
        // travellers on the road
        if (roll < 0.35f)
        {
            float rd = w.RoadDistance(pp.X, pp.Z, out var road, out int seg);
            if (road == null || rd > 400 || road.A < 0) return;
            int start = Math.Clamp(seg + (r.Chance(0.5f) ? -40 : 40), 0, road.Pts.Count - 1);
            bool toB = r.Chance(0.5f);
            var route = new List<Vector3>();
            if (toB) for (int i = start; i < road.Pts.Count; i += 3) route.Add(new Vector3(road.Pts[i].x, 0, road.Pts[i].z));
            else for (int i = start; i >= 0; i -= 3) route.Add(new Vector3(road.Pts[i].x, 0, road.Pts[i].z));
            if (route.Count < 5) return;
            var p0 = route[0]; p0.Y = w.GroundHeight(p0.X, p0.Z);
            if (p0.DistanceTo(pp) < 150) return;
            string fac = r.Pick(new[] { "traders", "coop", "hunters", "timber", "wanderers" });
            int count = r.Range(1, 3);
            for (int k = 0; k < count; k++)
            {
                var n = Spawn($"trav{_serial++}", fac, "traveller", p0 + new Vector3(k * 1.5f, 0, k), r.Next(), fac == "traders" ? "villagers" : null);
                n.Route = route; n.State = NState.Travel;
            }
            return;
        }
        // bandit patrol in bandit country
        if (roll < 0.35f + reg.Bandits * 0.4f * (G.State.DiffHostiles == 0 ? 0.6f : 1f))
        {
            for (int t = 0; t < 6; t++)
            {
                float a = r.Range(0, MathF.Tau), dd = r.Range(260, 420);
                var p = new Vector3(pp.X + MathF.Cos(a) * dd, 0, pp.Z + MathF.Sin(a) * dd);
                if (w.WaterDepth(p.X, p.Z) > 0.2f) continue;
                p.Y = w.GroundHeight(p.X, p.Z);
                int count = r.Range(2, 4);
                for (int k = 0; k < count; k++) { var n = Spawn($"pat{_serial++}", "jackals", "bandit", p + new Vector3(k * 2, 0, k), r.Next()); n.State = NState.Wander; n.Goal = pp + new Vector3(r.Range(-80, 80), 0, r.Range(-80, 80)); n.StateT = 90; n.Home = n.Goal; }
                return;
            }
            return;
        }
        // a hunter in the woods
        if (roll < 0.85f)
        {
            float a = r.Range(0, MathF.Tau), dd = r.Range(200, 380);
            var p = new Vector3(pp.X + MathF.Cos(a) * dd, 0, pp.Z + MathF.Sin(a) * dd);
            if (w.WaterDepth(p.X, p.Z) > 0.2f) return;
            p.Y = w.GroundHeight(p.X, p.Z);
            var n = Spawn($"hunt{_serial++}", "hunters", "hunter", p, r.Next(), "hunters");
            n.State = NState.Wander; n.Goal = p + new Vector3(r.Range(-60, 60), 0, r.Range(-60, 60)); n.StateT = 60;
        }
    }

    // ------------------------------------------------------------------ talking
    public void Talk(Interactable it)
    {
        var n = Npcs.FirstOrDefault(x => x.Id == it.Str("id"));
        if (n == null || !n.Alive) return;
        if (n.State == NState.Surrender) { Ui.Surrendered(n); return; }
        if (n.Hostile) { GameWorld.I.Notify($"{n.NpcName} isn't in a talking mood.", false); return; }
        Ui.Dialog(n);
    }

    public string Rumour(Npc n)
    {
        var st = G.State; var w = G.World; var r = new Rng((uint)(st.Minutes / 120) ^ Hash.Str(n.Id));
        float roll = r.F();
        if (roll < 0.35f)
        {
            var poi = w.Pois.Where(p => !st.Known.Contains(p.Id) && !p.Hidden).OrderBy(p => (p.X - n.GlobalPosition.X) * (p.X - n.GlobalPosition.X) + (p.Z - n.GlobalPosition.Z) * (p.Z - n.GlobalPosition.Z)).Skip(r.Int(3)).FirstOrDefault();
            if (poi != null) { st.Known.Add(poi.Id); return $"\"Have you been out to {poi.Name}? It's {Tracks.Compass(new Vector3(poi.X - n.GlobalPosition.X, 0, poi.Z - n.GlobalPosition.Z).Normalized())} of here, about {new Vector2(poi.X - n.GlobalPosition.X, poi.Z - n.GlobalPosition.Z).Length() / 1000:0.0} km. {PoiTalk(poi.Kind)}\"\n\n(Marked on your map.)"; }
        }
        if (roll < 0.5f)
        {
            var leg = Db.Animals.Values.Where(a => a.Legend != null && !st.Legends.Contains(a.Id)).ToList();
            if (leg.Count > 0) { var a = r.Pick(leg); st.Flags.Add("legend_hint_" + a.Id); return $"\"My cousin swears he saw {a.Legend} — a {a.Name.ToLower()} the size of a truck — out in {RegionInfo.Get(Wildlife.LegendRegion[a.Id]).Name}. Nobody's taken it yet.\""; }
        }
        if (roll < 0.65f) return $"\"Weather's turning. The old radio says {Climate.WeatherNames[st.Weather.Next].ToLower()} for a while, then who knows.\"";
        if (roll < 0.8f)
        {
            var reg = RegionInfo.All.OrderByDescending(x => x.Bandits).First();
            return $"\"Stay out of {reg.Name} unless you're looking for trouble. The Jackals run things there.\"";
        }
        var best = w.Settlements.OrderBy(_ => r.F()).First();
        return r.Pick(new[]
        {
            $"\"Polyarny pays the best for furs. {best.Name} pays for… well, whatever they're short of this week.\"",
            "\"Hunt into the wind, and the deer will never know you were there.\"",
            "\"Lake ice is safe after the first proper frost. The river ice — never trust it.\"",
            "\"Smoked fish sells for twice the fresh. Takes time, but what else have we got?\"",
            "\"If a bear stands up, it's just looking. If it drops and comes — then you worry.\"",
            "\"The Company keeps cutting closer to the cedars. The Association won't stand for it much longer.\"",
        });
    }
    static string PoiTalk(PoiKind k) => k switch
    {
        PoiKind.Mine => "Flooded years ago. People say there's still things down there.",
        PoiKind.HuntingCabin => "Good cabin. Leave it as you found it.",
        PoiKind.BanditHideout => "Jackals hole up there. Don't go alone.",
        PoiKind.AbandonedVillage => "My grandmother was born there. Nobody's left now.",
        PoiKind.FishingHut => "Best grayling I ever had.",
        PoiKind.WeatherStation => "Nobody's read those instruments in years.",
        PoiKind.MilitaryBase => "Army left in a hurry. Didn't take everything.",
        _ => "Worth a look, if you're passing.",
    };
}

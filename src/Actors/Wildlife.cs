using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Keeps the wilderness alive around the player: spawns herds/packs/flocks from regional populations,
/// thins them where they've been hunted (pressure recovers over days), handles seasonal migration,
/// legendary animals, callers, gunshot panic, predator-prey chases and carcasses.
/// Only animals near the player are simulated; the rest of the territory is just numbers.
/// </summary>
public partial class Wildlife : Node3D
{
    public static Wildlife I;
    public readonly List<Animal> Animals = new();
    readonly Dictionary<int, Vector3> _home = new();
    readonly Dictionary<string, (CarcassState st, Animal node)> _carcass = new();
    int _nextGroup = 1; float _spawnT, _thinkT;
    public int TargetGroups = 13;
    public event Action<Animal, object> Killed;

    public static readonly Dictionary<string, RegionId> LegendRegion = new()
    {
        ["moose"] = RegionId.WhitewaterValley, ["reindeer"] = RegionId.NorthernTundra, ["reddeer"] = RegionId.SouthernTaiga, ["boar"] = RegionId.BlackPine,
        ["bear"] = RegionId.IronRidge, ["wolf"] = RegionId.BlackPine, ["lynx"] = RegionId.EasternHighlands,
    };

    public override void _Ready()
    {
        I = this;
        if (Ballistics.I != null) Ballistics.I.Gunshot += OnGunshot;
    }
    public override void _ExitTree() { if (Ballistics.I != null) Ballistics.I.Gunshot -= OnGunshot; }

    static long CellKey(float x, float z) => ((long)(x / 1024f) << 16) | (long)(z / 1024f);

    public float Pressure(float x, float z) => G.State.HuntPressure.TryGetValue(CellKey(x, z), out var p) ? p : 0;

    /// <summary>Daily recovery of hunted areas.</summary>
    public void DayPassed(float days)
    {
        foreach (var k in G.State.HuntPressure.Keys.ToList())
        {
            float v = G.State.HuntPressure[k] - 0.14f * days;
            if (v <= 0) G.State.HuntPressure.Remove(k); else G.State.HuntPressure[k] = v;
        }
        // unattended carcasses get picked over by scavengers
        foreach (var c in G.State.Carcasses) if (G.State.Minutes - c.Died > 720) c.MeatLeft *= MathF.Pow(0.6f, days);
        // old carcasses rot away
        G.State.Carcasses.RemoveAll(c => G.State.Minutes - c.Died > 3 * 1440);
    }

    float SeasonFactor(string id)
    {
        var s = GameWorld.I.Sky.Season; float yf = GameWorld.I.Sky.YearF;
        return id switch
        {
            "bear" => s == Season.Winter ? 0.02f : yf > 3.0f && yf < 3.25f ? 0.4f : 1f,
            "duck" or "goose" => s == Season.Winter ? 0f : 1f,
            "beaver" => s == Season.Winter ? 0.3f : 1f,
            "boar" => GameWorld.I.SnowCover > 0.6f ? 0.5f : 1f,
            _ => 1f,
        };
    }

    // ------------------------------------------------------------------ frame
    public override void _Process(double delta)
    {
        if (G.State == null || Player.I == null || GameWorld.I == null) return;
        float dt = (float)delta;
        var pp = Player.I.GlobalPosition;
        // think (staggered)
        _thinkT += dt;
        foreach (var a in Animals.ToArray()) if (IsInstanceValid(a)) a.Think(dt, this);
        // despawn far animals
        for (int i = Animals.Count - 1; i >= 0; i--)
        {
            var a = Animals[i];
            if (!IsInstanceValid(a)) { Animals.RemoveAt(i); continue; }
            float d = a.GlobalPosition.DistanceTo(pp);
            if (a.Alive && (d > 760 || d > 520 && a.Hp >= a.MaxHp) || !a.Alive && a.CarcassId == null && d > 300) Remove(a);
        }
        // carcass nodes stream with distance
        foreach (var c in G.State.Carcasses)
        {
            float d = new Vector2(c.X - pp.X, c.Z - pp.Z).Length();
            bool have = _carcass.TryGetValue(c.Id, out var e) && e.node != null && IsInstanceValid(e.node);
            if (d < 400 && !have) SpawnCarcass(c);
            else if (d > 560 && have) { e.node.QueueFree(); _carcass.Remove(c.Id); }
        }
        _spawnT -= dt;
        if (_spawnT <= 0) { _spawnT = 1.6f; TrySpawn(pp); NightHowls(pp); }
        _ravenT -= dt; if (_ravenT <= 0) { _ravenT = 3; Ravens(pp); }
        _scavT -= dt; if (_scavT <= 0) { _scavT = 20; Scavengers(pp); }
    }

    int Groups() => Animals.Where(a => a.Alive).Select(a => a.Group).Distinct().Count();

    void TrySpawn(Vector3 pp)
    {
        if (Groups() >= TargetGroups) return;
        var W = G.World;
        var r = new Rng((uint)(Time.GetTicksUsec() ^ 0x9E37));
        for (int attempt = 0; attempt < 8; attempt++)
        {
            float ang = r.Range(0, MathF.Tau), dist = r.Range(170, 470);
            float x = pp.X + MathF.Cos(ang) * dist, z = pp.Z + MathF.Sin(ang) * dist;
            bool howlSpot = false;
            if (LastHowl.HasValue && G.State.Minutes - _howlAt < 360 && r.Chance(0.35f))
            {
                var h = LastHowl.Value; float hd = new Vector2(h.X - pp.X, h.Z - pp.Z).Length();
                if (hd < 470 && hd > 150 && !Animals.Any(a => a.Def.Id == "wolf" && a.Alive)) { x = h.X; z = h.Z; howlSpot = true; }
            }
            if (!W.InBounds(x, z, 500)) continue;
            var town = W.NearestSettlement(x, z, out float td);
            if (td < town.Radius + 160) continue;
            var reg = RegionInfo.Get(W.RegionAt(x, z));
            var choices = new List<(string, float)>();
            foreach (var e in reg.Animals)
            {
                var parts = e.Split(':'); if (!Db.Animals.TryGetValue(parts[0], out var def)) continue;
                float wgt = float.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) * SeasonFactor(def.Id) * reg.Wildlife;
                if (def.Id == "reindeer" && GameWorld.I.Sky.Season == Season.Winter) wgt *= 1.5f; // herds come down in winter
                if (!Habitat(def, x, z)) wgt *= 0.1f;
                wgt *= MathF.Max(0.12f, 1f - Pressure(x, z) * 0.55f);
                if (wgt > 0) choices.Add((def.Id, wgt));
            }
            // winter visitors: reindeer drift into the taiga
            if (GameWorld.I.Sky.Season == Season.Winter && reg.Id is RegionId.SouthernTaiga or RegionId.LakeSeverny) choices.Add(("reindeer", 2f));
            if (choices.Count == 0) continue;
            var sp = Db.Animals[howlSpot ? "wolf" : r.Weighted(choices)];
            if (sp.Habitat == "water" || sp.Swim && sp.Fly)
            {
                var wp = NearestWater(new Vector3(x, 0, z), 160);
                if (!wp.HasValue) continue;
                x = wp.Value.X; z = wp.Value.Z;
                if (sp.Fly) { x += r.Range(-8, 8); z += r.Range(-8, 8); }
            }
            else if (W.WaterDepth(x, z) > 0.3f) continue;
            if (W.GroundNormalY(x, z) < 0.6f) continue;
            bool legend = sp.Legend != null && !G.State.Legends.Contains(sp.Id) && LegendRegion.TryGetValue(sp.Id, out var lr) && lr == reg.Id && r.Chance(G.State.Flags.Contains("legend_hint_" + sp.Id) ? 0.22f : 0.05f) && !Animals.Any(a => a.Legendary);
            SpawnGroup(sp, new Vector3(x, W.GroundHeight(x, z), z), r, legend);
            return;
        }
    }

    bool Habitat(AnimalDef d, float x, float z)
    {
        float f = Foliage.ForestDensity(G.World, x, z);
        return d.Habitat switch
        {
            "forest" => f > 0.25f,
            "open" => f < 0.45f,
            "water" => NearestWater(new Vector3(x, 0, z), 160).HasValue,
            "wet" => f > 0.15f || NearestWater(new Vector3(x, 0, z), 300).HasValue,
            _ => true,
        };
    }

    public List<Animal> SpawnGroup(AnimalDef sp, Vector3 at, Rng r, bool legend = false, int count = 0)
    {
        int n = count > 0 ? count : legend ? 1 : r.Range(sp.GroupMin, sp.GroupMax + 1);
        int g = _nextGroup++;
        _home[g] = at;
        Animal leader = null;
        var list = new List<Animal>();
        var W = G.World;
        for (int i = 0; i < n; i++)
        {
            var p = at + (i == 0 ? Vector3.Zero : new Vector3(r.Range(-8, 8), 0, r.Range(-8, 8)));
            float gy = W.GroundHeight(p.X, p.Z);
            float wl = W.WaterLevel(p.X, p.Z);
            if (sp.Swim && wl > gy) gy = wl - (sp.Fly ? 0.05f : 0.3f);
            p.Y = gy;
            var a = Animal.Spawn(sp, p, r.Next(), legend && i == 0);
            a.Group = g; a.Leader = leader;
            if (legend) { a.LegendName = sp.Legend; a.Name = sp.Legend; }
            AddChild(a);
            Animals.Add(a); list.Add(a);
            leader ??= a;
        }
        // signs of their recent passage: a trail of older prints, droppings and a bed
        if (!sp.Fly)
        {
            var dir = new Vector3(r.Range(-1, 1), 0, r.Range(-1, 1)).Normalized();
            var p = at; float age = 0.3f + r.F() * 2;
            int steps = r.Range(40, 90);
            for (int s = 0; s < steps; s++)
            {
                dir = dir.Rotated(Vector3.Up, r.Range(-0.25f, 0.25f));
                p -= dir * 3.2f;
                if (W.WaterDepth(p.X, p.Z) > 0.3f) break;
                age += 0.06f;
                Tracks.I?.Add(p, sp.Track == "paw" ? TrackKind.Paw : TrackKind.Hoof, dir, Math.Clamp(sp.Class * 0.07f + 0.05f, 0.08f, 0.36f), sp.Id, false, age * 60);
                if (r.Chance(0.03f)) Tracks.I?.Add(p + new Vector3(0.6f, 0, 0.4f), TrackKind.Droppings, dir, 0.3f, sp.Id, false, age * 60);
            }
            if (r.Chance(0.5f)) Tracks.I?.Add(p, TrackKind.Bed, dir, 1.2f, sp.Id, false, age * 60 + 120);
        }
        return list;
    }

    public void Remove(Animal a)
    {
        Animals.Remove(a);
        if (IsInstanceValid(a)) a.QueueFree();
    }

    // ------------------------------------------------------------------ queries used by animals
    public Vector3 HomeOf(Animal a) => _home.TryGetValue(a.Group, out var h) ? h : a.GlobalPosition;
    public int PackSize(Animal a) => Animals.Count(o => o.Group == a.Group && o.Alive);
    public void AlarmGroup(Animal a, Vector3 from)
    {
        foreach (var o in Animals) if (o != a && o.Group == a.Group && o.Alive && o.State != AState.Flee && o.State != AState.Charge) o.Flee(from, this);
    }
    public Animal FindPrey(Animal hunter, float r)
    {
        Animal best = null; float bd = r;
        foreach (var o in Animals)
        {
            if (!o.Alive || o == hunter || Array.IndexOf(hunter.Def.Prey, o.Def.Id) < 0) continue;
            float d = o.GlobalPosition.DistanceTo(hunter.GlobalPosition);
            if (d < bd) { bd = d; best = o; }
        }
        return best;
    }
    public Vector3? NearestWater(Vector3 p, float r)
    {
        var W = G.World;
        for (float d = 20; d <= r; d += 20)
            for (int k = 0; k < 12; k++)
            {
                float a = k / 12f * MathF.Tau;
                float x = p.X + MathF.Cos(a) * d, z = p.Z + MathF.Sin(a) * d;
                if (W.WaterLevel(x, z) > WorldMap.NoWater + 1) return new Vector3(x, W.GroundHeight(x, z), z);
            }
        return null;
    }

    void OnGunshot(Vector3 pos, object shooter, float loud)
    {
        foreach (var a in Animals)
        {
            if (!a.Alive) continue;
            float d = a.GlobalPosition.DistanceTo(pos);
            if (d < loud * (a.Def.Hear / 140f))
            {
                if (a.State == AState.Charge) continue;
                if (a.Def.Role == "predator" && a.Def.Id == "bear" && d > 200 && new Rng((uint)a.GetInstanceId()).Chance(0.15f)) { a.Lure(pos); continue; } // bears know a shot means a meal
                a.Alertness = 1; a.Flee(pos, this);
            }
        }
    }

    public void OnCaller(Vector3 pos, string[] species)
    {
        var r = new Rng((uint)Time.GetTicksUsec());
        bool any = false;
        foreach (var a in Animals)
        {
            if (!a.Alive || Array.IndexOf(species, a.Def.Id) < 0) continue;
            float d = a.GlobalPosition.DistanceTo(pos);
            float range = a.Rutting ? 950 : 650;
            if (d < range && a.Alertness < (a.Rutting ? 0.8f : 0.6f) && r.Chance(a.Rutting ? 0.95f : 0.75f)) { a.Lure(pos); any = true; }
        }
        if (!any && r.Chance((Animal.Rut ? 0.65f : 0.45f) + Skills.Level("hunting") * 0.03f))
        {
            var reg = RegionInfo.Get(G.World.RegionAt(pos.X, pos.Z));
            var ok = species.Where(s => reg.Animals.Any(e => e.StartsWith(s + ":")) && Db.Animals.ContainsKey(s) && SeasonFactor(s) > 0.1f).ToList();
            if (ok.Count == 0) return;
            var sp = Db.Animals[r.Pick(ok)];
            for (int t = 0; t < 10; t++)
            {
                float ang = r.Range(0, MathF.Tau), dist = r.Range(320, 520);
                float x = pos.X + MathF.Cos(ang) * dist, z = pos.Z + MathF.Sin(ang) * dist;
                if (G.World.WaterDepth(x, z) > 0.3f && !sp.Swim) continue;
                var g = SpawnGroup(sp, new Vector3(x, G.World.GroundHeight(x, z), z), r, false, sp.Fly ? r.Range(2, 6) : 1);
                foreach (var a in g) { if (sp.Fly) { a.Lure(pos); } else a.Lure(pos); }
                break;
            }
        }
    }

    // ------------------------------------------------------------------ voices across the valleys
    public Vector3? LastHowl; double _howlAt, _chorusCd;
    /// <summary>Another pack answers from far away. Their direction is real: the next wolves you meet come from there.</summary>
    public void WolfChorus(Vector3 from)
    {
        var st = G.State; if (st.Minutes < _chorusCd) return;
        _chorusCd = st.Minutes + 30;
        var r = new Rng((uint)(st.Minutes * 3));
        float a = r.Range(0, MathF.Tau), d = r.Range(900, 1600);
        var p = new Vector3(from.X + MathF.Cos(a) * d, 0, from.Z + MathF.Sin(a) * d);
        if (!G.World.InBounds(p.X, p.Z, 500)) return;
        p.Y = G.World.GroundHeight(p.X, p.Z) + 2;
        LastHowl = p; _howlAt = st.Minutes;
        GetTree().CreateTimer(r.Range(3f, 7f)).Timeout += () => { Audio.Play3D("call_wolf_howl", p, 6, r.Range(0.9f, 1.05f), 2600); };
    }
    /// <summary>Night ambience: packs howl from where they actually are (approximately).</summary>
    void NightHowls(Vector3 pp)
    {
        var st = G.State; var sky = GameWorld.I.Sky;
        if (sky.Night < 0.6f || st.Minutes < _chorusCd) return;
        var reg = RegionInfo.Get(G.World.RegionAt(pp.X, pp.Z));
        if (!reg.Animals.Any(e => e.StartsWith("wolf:"))) return;
        var r = new Rng((uint)(st.Minutes * 7));
        if (!r.Chance(0.02f)) return;
        float a = r.Range(0, MathF.Tau), d = r.Range(700, 1400);
        var p = new Vector3(pp.X + MathF.Cos(a) * d, 0, pp.Z + MathF.Sin(a) * d);
        p.Y = G.World.GroundHeight(p.X, p.Z) + 2;
        Audio.Play3D("call_wolf_howl", p, 6, 1, 2600);
        WolfChorus(p);
        LastHowl = p; _howlAt = st.Minutes;
    }

    // scavengers find what you leave behind
    double _scavT;
    void Scavengers(Vector3 pp)
    {
        var st = G.State; var r = new Rng((uint)(st.Minutes * 11));
        foreach (var (c, node) in _carcass.Values.ToList())
        {
            if (node == null || !IsInstanceValid(node) || c.MeatLeft < 4) continue;
            double age = st.Minutes - c.Died;
            if (age < 150 || st.Cooldowns.GetValueOrDefault("scav:" + c.Id) > st.Minutes) continue;
            float d = new Vector2(c.X - pp.X, c.Z - pp.Z).Length();
            if (d < 120 || d > 450) continue; // they come while you're away, not in front of you
            st.Cooldowns["scav:" + c.Id] = st.Minutes + 240;
            if (!r.Chance(0.45f)) continue;
            bool night = GameWorld.I.Sky.Night > 0.5f; var season = GameWorld.I.Sky.Season;
            string sp = season != Season.Winter && (Animal.HungryBears ? r.Chance(0.5f) : r.Chance(0.2f)) ? "bear" : night || season == Season.Winter ? "wolf" : r.Chance(0.6f) ? "fox" : "wolf";
            if (!RegionInfo.Get(G.World.RegionAt(c.X, c.Z)).Animals.Any(e => e.StartsWith(sp + ":")) && sp != "fox") sp = "fox";
            var at = new Vector3(c.X + r.Range(-25, 25), 0, c.Z + r.Range(-25, 25)); at.Y = G.World.GroundHeight(at.X, at.Z);
            foreach (var a in SpawnGroup(Db.Animals[sp], at, r, false, sp == "wolf" ? r.Range(2, 4) : 1))
            {
                a.State = AState.Feed; a.Feeding = c; a.StateT = 400; a.Goal = new Vector3(c.X + r.Range(-1.5f, 1.5f), c.Y, c.Z + r.Range(-1.5f, 1.5f));
                for (int i = 0; i < 6; i++) Tracks.I?.Add(at.Lerp(a.Goal, i / 6f), sp == "bear" ? TrackKind.Paw : TrackKind.Paw, a.Goal - at, sp == "bear" ? 0.32f : 0.14f, sp, false, 20);
            }
        }
    }

    // ravens circle carcasses that have lain a while: a sign you can see from far away
    readonly Dictionary<string, Node3D> _ravens = new();
    double _ravenT;
    void Ravens(Vector3 pp)
    {
        foreach (var (id, e) in _carcass)
        {
            var c = e.st; bool want = e.node != null && IsInstanceValid(e.node) && G.State.Minutes - c.Died > 45 && c.MeatLeft > 3 && GameWorld.I.Sky.Daylight > 0.3f;
            if (want && !_ravens.ContainsKey(id)) { var n = RavenFlock.Make(); AddChild(n); n.GlobalPosition = new Vector3(c.X, c.Y + 28, c.Z); _ravens[id] = n; }
            else if (!want && _ravens.TryGetValue(id, out var old)) { if (IsInstanceValid(old)) old.QueueFree(); _ravens.Remove(id); }
        }
        foreach (var k in _ravens.Keys.ToList()) if (!_carcass.ContainsKey(k)) { if (IsInstanceValid(_ravens[k])) _ravens[k].QueueFree(); _ravens.Remove(k); }
    }

    // ------------------------------------------------------------------ death & carcasses
    public void OnDeath(Animal a, object killer, HitZone zone, bool overkill)
    {
        var pos = a.GlobalPosition;
        var st = new CarcassState
        {
            Id = $"c{(long)G.State.Minutes}_{a.GetInstanceId() % 100000}", Species = a.Def.Id, Weight = MathF.Round(a.Weight, 1), X = pos.X, Y = pos.Y, Z = pos.Z, Yaw = a.Rotation.Y,
            MeatLeft = MathF.Round(a.Weight * a.Def.MeatPct * (overkill ? 0.78f : 1f) * (zone == HitZone.Body ? 0.92f : 1f), 1),
            FatLeft = a.Def.Class >= 3 ? 2 + a.Def.Class : 0, Died = G.State.Minutes, Legendary = a.Legendary, Score = a.TrophyScore, Name = a.LegendName, Player = killer is Player,
        };
        if (a.Def.Hide == null && !a.Def.Fly) st.HideTaken = true;
        st.TrophyTaken = a.Def.Trophy == null || (a.Def.Trophy.StartsWith("antlers") && !a.Male);
        a.CarcassId = st.Id;
        G.State.Carcasses.Add(st);
        _carcass[st.Id] = (st, a);
        AddCarcassInteract(a, st);
        if (killer is Player)
        {
            G.State.Kills.TryGetValue(a.Def.Id, out int k); G.State.Kills[a.Def.Id] = k + 1;
            long key = CellKey(pos.X, pos.Z);
            G.State.HuntPressure[key] = (G.State.HuntPressure.TryGetValue(key, out var pr) ? pr : 0) + 0.22f + a.Def.Class * 0.05f;
            Skills.Gain("hunting", 4 + a.Def.Class * 2);
            bool clean = zone is HitZone.Vitals or HitZone.Head or HitZone.Neck;
            GameWorld.I?.Notify(clean ? $"Clean kill: {a.Def.Name}" + (a.Legendary ? $" — {a.LegendName}!" : "") : $"{a.Def.Name} down.", false);
            if (a.Legendary) { G.State.Legends.Add(a.Def.Id); G.State.Log($"I took the legendary {a.LegendName}, a {a.Def.Name.ToLower()} of {a.Weight:0} kg.", "trophy"); }
        }
        Killed?.Invoke(a, killer);
    }

    void AddCarcassInteract(Animal a, CarcassState st)
    {
        var def = Db.Animals[st.Species];
        float size = MathF.Max(0.6f, a.Height);
        var it = Interactable.Make("carcass", $"Examine {(st.Legendary ? st.Name : def.Name)}", new Vector3(size * 1.2f, size * 0.8f, size * 1.6f), new Vector3(0, size * 0.3f, 0));
        it.Data["id"] = st.Id;
        a.AddChild(it);
    }

    void SpawnCarcass(CarcassState c)
    {
        if (!Db.Animals.TryGetValue(c.Species, out var def)) return;
        var a = Animal.Spawn(def, new Vector3(c.X, c.Y, c.Z), (uint)c.Id.GetHashCode());
        a.Weight = c.Weight; a.CarcassId = c.Id; a.Legendary = c.Legendary; a.LegendName = c.Name;
        AddChild(a);
        a.Rotation = new Vector3(0, c.Yaw, 0);
        a.PoseDead();
        _carcass[c.Id] = (c, a);
        AddCarcassInteract(a, c);
    }

    public IEnumerable<(CarcassState st, Animal node)> LoadedCarcasses => _carcass.Values;
    public CarcassState Carcass(string id) => G.State.Carcasses.FirstOrDefault(c => c.Id == id);

    public static string Medal(float score) => score >= 105 ? "Diamond" : score >= 90 ? "Gold" : score >= 75 ? "Silver" : score >= 55 ? "Bronze" : "";

    /// <summary>Record the trophy the first time the player examines their kill.</summary>
    public TrophyRecord Record(CarcassState c)
    {
        if (!c.Player) return null;
        var existing = G.State.Trophies.FirstOrDefault(t => t.Id == c.Id);
        if (existing != null) return existing;
        var def = Db.Animals[c.Species];
        var reg = G.World.RegionAt(c.X, c.Z);
        var tr = new TrophyRecord { Id = c.Id, Species = c.Species, Weight = c.Weight, Score = c.Score, Medal = Medal(c.Score), When = c.Died, Where = RegionInfo.Get(reg).Name, Legendary = c.Legendary };
        G.State.Trophies.Add(tr);
        if (tr.Medal != "" || c.Legendary) G.State.Log($"{def.Name}, {c.Weight:0} kg — {(c.Legendary ? c.Name + ", legendary" : tr.Medal + " trophy")} ({tr.Score:0.0}) in {tr.Where}.", "trophy");
        return tr;
    }

    /// <summary>Harvest actions. Returns a message; advances time via GameWorld.</summary>
    public string Harvest(CarcassState c, string what, float amount = 0)
    {
        var def = Db.Animals[c.Species];
        bool knife = Inv.HasTool("knife");
        float skill = Skills.Level("hunting");
        if (!knife && what != "meat_small") return "You need a knife.";
        switch (what)
        {
            case "meat":
                {
                    if (c.MeatLeft <= 0.05f || def.Meat == null) return "No more usable meat.";
                    float kg = MathF.Min(amount <= 0 ? c.MeatLeft : amount, c.MeatLeft);
                    float space = Inv.Capacity() * 1.25f - Inv.Carried();
                    kg = MathF.Min(kg, MathF.Max(0, space));
                    if (kg < 0.5f) return "You can't carry any more.";
                    int units = (int)MathF.Ceiling(kg / 2f);
                    float per = kg / units;
                    float age = (float)((G.State.Minutes - c.Died) / 1440.0);
                    Inv.Add(def.Meat, units, MathF.Max(0.3f, 1f - age * 0.25f), MathF.Round(per, 2));
                    c.MeatLeft = MathF.Max(0, c.MeatLeft - kg);
                    GameWorld.I.PassTime(kg * 1.4f / (1 + skill * 0.06f));
                    Skills.Gain("hunting", kg * 0.1f);
                    Audio.Play("knife_cut", -4);
                    return $"Butchered {kg:0.0} kg of {Db.Name(def.Meat).Replace(" (raw)", "").ToLower()}.";
                }
            case "hide":
                {
                    if (c.HideTaken || def.Hide == null) return "Already skinned.";
                    c.HideTaken = true;
                    float q = M.Clamp01(0.6f + skill * 0.04f + new Rng((uint)c.Id.GetHashCode()).F() * 0.25f);
                    Inv.Add(def.Hide, 1, q);
                    GameWorld.I.PassTime(15 + def.Class * 8);
                    Skills.Gain("hunting", 3);
                    Audio.Play("knife_cut", -4);
                    return $"Skinned: {Db.Name(def.Hide)} ({(q > 0.85f ? "excellent" : q > 0.7f ? "good" : "fair")} quality).";
                }
            case "trophy":
                {
                    if (c.TrophyTaken || def.Trophy == null) return "Nothing to take.";
                    c.TrophyTaken = true;
                    var tr = Record(c);
                    Inv.Add(def.Trophy, 1, 1f, 0, c.Id);
                    GameWorld.I.PassTime(20);
                    return $"Took the {Db.Name(def.Trophy).ToLower()}.";
                }
            case "fat":
                {
                    if (c.FatLeft <= 0) return "No fat left.";
                    Inv.Add("fat", c.FatLeft); var n = c.FatLeft; c.FatLeft = 0; GameWorld.I.PassTime(8);
                    return $"Rendered {n} portions of fat.";
                }
            case "feathers":
                {
                    if (c.HideTaken) return "Already plucked.";
                    c.HideTaken = true; Inv.Add("feathers", new Rng((uint)c.Id.GetHashCode()).Range(5, 15)); GameWorld.I.PassTime(6);
                    return "Plucked the feathers.";
                }
        }
        return "";
    }
}

/// <summary>A few black birds wheeling in the sky, cawing now and then.</summary>
public partial class RavenFlock : Node3D
{
    float _t, _callT = 2; Node3D[] _birds;
    public static RavenFlock Make()
    {
        var f = new RavenFlock { Name = "Ravens" };
        var k = new MeshKit(); var c = new Color("#141414");
        k.Tri(new Vector3(0, 0, 0.25f), new Vector3(-0.55f, 0.05f, -0.05f), new Vector3(0, 0, -0.15f), c);
        k.Tri(new Vector3(0, 0, 0.25f), new Vector3(0, 0, -0.15f), new Vector3(0.55f, 0.05f, -0.05f), c);
        k.Box(new Vector3(0, -0.02f, 0), new Vector3(0.1f, 0.08f, 0.45f), c);
        var mesh = k.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
        f._birds = new Node3D[4];
        for (int i = 0; i < 4; i++) { var b = new MeshInstance3D { Mesh = mesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off }; f.AddChild(b); f._birds[i] = b; }
        return f;
    }
    public override void _Process(double delta)
    {
        _t += (float)delta;
        for (int i = 0; i < _birds.Length; i++)
        {
            float a = _t * (0.35f + i * 0.05f) + i * 1.6f, r = 9 + i * 3.5f;
            _birds[i].Position = new Vector3(MathF.Cos(a) * r, MathF.Sin(_t * 0.7f + i) * 2 + i * 1.5f, MathF.Sin(a) * r);
            _birds[i].Rotation = new Vector3(0, -a, 0.35f + MathF.Sin(_t * 6 + i) * 0.15f);
        }
        _callT -= (float)delta;
        if (_callT <= 0) { _callT = 4 + (float)GD.RandRange(0, 8); Audio.Play3D("crow", GlobalPosition, 2, 0.9f + (float)GD.RandRange(0, 0.2), 700); }
    }
}

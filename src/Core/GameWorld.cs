using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// The running game: owns every in-world system, advances game time, applies seasons, ticks survival,
/// notices discoveries, dispatches interactions and handles sleeping, resting, autosaves and pausing.
/// </summary>
public partial class GameWorld : Node3D
{
    public static GameWorld I;
    public HandMap HandMap; public HandCompass HandCompass; public GrassField Grass; public SkySystem Sky; public TerrainSystem Terrain; public WaterSystem Water; public RoadSystem Roads; public StructureStreamer Structures;
    public Ballistics Ballistics; public Tracks Tracks; public Wildlife Wildlife; public People People; public Fishing Fishing; public Player Player;
    public Hud Hud; public Camping Camping; public Dog Dog; public Vehicles Vehicles; public Encounters Encounters;
    public float GameMinutesPerSecond = 0.4f;
    public float SnowCover, IceCover;
    public bool Shivering;
    public bool Paused;
    double _seasonT, _discT, _autosaveT, _ambT;
    RegionId _region = (RegionId)255;
    public bool Ready;
    readonly Dictionary<string, Node3D> _fires = new();
    float _riverNear, _lakeNear;

    public override void _Ready() { I = this; }
    public override void _ExitTree() { if (I == this) I = null; }

    public void Init(bool isNew)
    {
        var w = G.World; var st = G.State;
        Effects.Root = this;
        Sky = Add(new SkySystem { Name = "Sky" }); Sky.Init();
        Terrain = Add(new TerrainSystem { Name = "Terrain" }); Terrain.Init(w);
        Water = Add(new WaterSystem { Name = "Water" }); Water.Init(w);
        Roads = Add(new RoadSystem { Name = "Roads" }); Roads.Build(w);
        Add(new Forage { Name = "Forage" });
        Add(new Exploration { Name = "Exploration" });
        if (isNew) foreach (var s0 in w.Settlements.Take(1)) Exploration.Reveal(s0.X, s0.Z, 900);
        Grass = Add(new GrassField { Name = "Grass", Density = Settings.Quality == 0 ? 0.4f : Settings.Quality == 2 ? 1.3f : 0.85f });
        Ballistics = Add(new Ballistics { Name = "Ballistics" });
        Tracks = Add(new Tracks { Name = "Tracks" });
        Structures = Add(new StructureStreamer { Name = "Structures" });
        Wildlife = Add(new Wildlife { Name = "Wildlife" });
        People = Add(new People { Name = "People" });
        Fishing = Add(new Fishing { Name = "Fishing" });
        Camping = Add(new Camping { Name = "Camping" });
        Vehicles = Add(new Vehicles { Name = "Vehicles" });
        Encounters = Add(new Encounters { Name = "Encounters" });
        Lore.Load(w);
        Crafting.Load();
        Wildlife.Killed += Contracts.OnKill;
        People.NpcKilled += Contracts.OnNpcKilled;
        Structures.Built += (k, root, s2, p2) => Home.OnBuilt(k, root);
        MapScreen.Prepare();
        Player = Player.Create(st.Body);
        AddChild(Player);
        Player.Teleport(new Vector3(st.P.X, st.P.Y, st.P.Z), st.P.Yaw);
        Player.Toast = s => Notify(s, false);
        Player.Died += OnDied;
        Player.Hurt += (a, w2) => Hud?.Flash(a);
        Dog = Add(new Dog { Name = "Dog" });
        HandMap = new HandMap { Name = "HandMap" }; Player.Cam.AddChild(HandMap);
        HandCompass = new HandCompass { Name = "HandCompass" }; Player.Cam.AddChild(HandCompass);
        Sky.AttachPost(Player.Cam);
        Hud = new Hud { Name = "Hud" }; AddChild(Hud);
        Skills.LevelUp += (s, l) => { Notify($"{char.ToUpper(s[0]) + s[1..]} skill improved to {l}.", true); Audio.Play("level_up", -4); };
        Settings.Apply(this);
        Terrain.Focus = Player.GlobalPosition;
        ApplySeason(true);
        if (!string.IsNullOrEmpty(st.P.ActiveSlot) && st.P.ActiveSlot != "tool") Player.SelectSlot(st.P.ActiveSlot);
        Sky.Lightning += d => Audio.Thunder(d);
        Input.MouseMode = Input.MouseModeEnum.Captured;
        Ready = true;
        if (isNew)
        {
            var home = w.Settlements[0];
            st.Log($"Day 1. I arrived in {home.Name} with a rifle, a rucksack and {st.P.Money} roubles. The Association lodge is here; they say the board always has work.", "note");
            Hud.Banner(home.Name, "Southern Taiga — " + home.Blurb);
            st.VisitedTowns.Add(home.Id);
        }
    }
    T Add<T>(T n) where T : Node { AddChild(n); return n; }

    // ------------------------------------------------------------------ frame
    public override void _Process(double delta)
    {
        if (!Ready || G.State == null) return;
        float dt = (float)delta;
        var st = G.State;
        bool uiPause = Ui.IsOpen && Settings.PauseInMenus || Paused;
        Player.ControlsLocked = Ui.IsOpen || Time.GetTicksMsec() - Ui.LastClose < 250;
        if (!uiPause && !Player.Dead)
        {
            double gm = dt * GameMinutesPerSecond;
            AdvanceTime(gm, false, false);
            st.PlaySeconds += dt;
        }
        var pp = Player.GlobalPosition;
        Terrain.Focus = Player.InVehicle ? Vehicles.Current?.GlobalPosition ?? pp : pp;
        float camH = Player.Cam.GlobalPosition.Y - G.World.GroundHeight(pp.X, pp.Z);
        Sky.Tick(st, 0, Player.Cam.GlobalPosition, camH, RegionInfo.Get(G.World.RegionAt(pp.X, pp.Z)).Cold, Player.Indoors);
        _seasonT -= dt; if (_seasonT <= 0) { _seasonT = 1; ApplySeason(false); }
        _discT -= dt; if (_discT <= 0) { _discT = 0.7f; CheckDiscovery(pp); }
        _ambT -= dt; if (_ambT <= 0) { _ambT = 0.25f; UpdateAmbience(pp); }
        _autosaveT += dt;
        if (_autosaveT > Settings.AutosaveMinutes * 60 && !Ui.IsOpen && !Player.Dead && Settings.AutosaveMinutes > 0) { _autosaveT = 0; SaveSystem.Save("autosave"); Notify("Autosaved.", false); }
        // persist player transform in state continuously
        st.P.X = pp.X; st.P.Y = pp.Y; st.P.Z = pp.Z; st.P.Yaw = Player.Yaw;
        Shivering = st.P.Warmth < 28;
    }

    /// <summary>Advance the world clock: survival, weather, food spoilage, recovery of hunted areas.</summary>
    public void AdvanceTime(double gameMinutes, bool sleeping, bool resting)
    {
        var st = G.State;
        double before = st.Minutes;
        st.Minutes += gameMinutes;
        var pp = Player.GlobalPosition;
        Sky.Tick(st, gameMinutes, Player.Cam.GlobalPosition, 2, RegionInfo.Get(G.World.RegionAt(pp.X, pp.Z)).Cold, Player.Indoors);
        bool tent = Camping?.InTent(pp) ?? false;
        Survival.Tick((float)gameMinutes, new Survival.Ctx
        {
            AirTemp = Sky.Temperature, Wind = Sky.Now.Wind, Indoors = Player.Indoors, InTent = tent, NearFire = NearFire(pp, 4.5f), Swimming = Player.Swimming,
            Sleeping = sleeping, Resting = resting, Exertion = Player.Running ? 1 : Player.Speed > 0.5f ? 0.3f : 0,
        });
        float cold = Sky.Temperature < 0 ? 0.25f : Sky.Temperature < 6 ? 0.6f : 1f;
        Inv.Age(st.P.Inv, gameMinutes, cold);
        if ((int)(before / 1440) != (int)(st.Minutes / 1440)) OnNewDay((float)((st.Minutes - before) / 1440.0) + 0.0001f);
        if (st.P.Health <= 0 && !Player.Dead) Player.Damage(1, "exposure");
    }

    void OnNewDay(float days)
    {
        Wildlife.DayPassed(Math.Max(1, days));
        Trade.DailyRestock();
        Contracts.DailyRefresh();
    }

    public void PassTime(float minutes) => AdvanceTime(minutes, false, true);

    public void ApplySeason(bool force)
    {
        float yf = Sky.YearF;
        if (force) { yf = Climate.YearF(G.State.Minutes, G.State.SeasonDays); }
        float baseSnow = Climate.SnowCover(yf);
        SnowCover = M.Clamp01(MathF.Max(baseSnow, G.State.Weather.SnowAccum * 0.85f));
        IceCover = Climate.IceCover(yf);
        if (Sky.Temperature < -6 && G.State.Weather.SnowAccum > 0.2f) IceCover = MathF.Max(IceCover, 0.0f);
        var tm = Terrain.Material;
        tm.SetShaderParameter("snow_amount", SnowCover);
        tm.SetShaderParameter("grass_tint", Climate.GrassTint(yf));
        tm.SetShaderParameter("wetness", G.State.Weather.Wet * (1 - SnowCover));
        if (RoadSystem.RoadMat is { } rm) { rm.SetShaderParameter("snow_amount", SnowCover); rm.SetShaderParameter("wetness", G.State.Weather.Wet * (1 - SnowCover)); rm.SetShaderParameter("grass_tint", Climate.GrassTint(yf)); }
        tm.SetShaderParameter("snow_line", Sky.Season == Season.Summer ? 640f : Sky.Season == Season.Spring ? 480f : 420f);
        Foliage.SetSeason(SnowCover, Climate.LeafTint(yf), Climate.LeafCut(yf), 0.15f + Sky.Now.Wind * 0.9f);
        Grass?.SetSeason(SnowCover, Climate.GrassTint(yf), 0, 0.2f + Sky.Now.Wind * 0.9f);
        // leaves warm up in low sun and grey out in fog and rain, like the ground around them
        var grade = new Color(1, 1, 1).Lerp(new Color(1.08f, 1.0f, 0.82f), Sky.Golden * (1 - Sky.Now.Cloud)).Lerp(new Color(0.9f, 0.93f, 0.95f), M.Clamp01(Sky.Now.Fog + Sky.Now.Rain * 0.5f));
        float wet = G.State.Weather.Wet * (1 - SnowCover);
        NoorFlora.SetMood(grade, wet); Grass?.SetMood(grade, wet);
        Water.SetIce(IceCover);
        Water.SetSky(Sky.HorizonColor);
        Water.SetWeather(Sky.Now.Rain, Sky.WindDir * (0.15f + Sky.Now.Wind * 1.1f), SnowCover);
        Tracks.SetSnow(SnowCover);
    }

    // ------------------------------------------------------------------ discovery
    void CheckDiscovery(Vector3 p)
    {
        var w = G.World; var st = G.State;
        var reg = w.RegionAt(p.X, p.Z);
        if (reg != _region)
        {
            bool firstTime = _region != (RegionId)255;
            _region = reg;
            var ri = RegionInfo.Get(reg);
            if (firstTime) Hud.Banner(ri.Name, ri.Blurb);
            if (st.Flags.Add("region_" + reg)) { Skills.Gain("survival", 5); st.Log($"First time in {ri.Name}.", "explore"); }
        }
        foreach (var poi in w.Pois)
        {
            if (st.Discovered.Contains(poi.Id)) continue;
            float r = poi.Radius + (poi.Kind is PoiKind.SupplyCache ? 3 : poi.Landmark ? 60 : 35);
            if ((poi.X - p.X) * (poi.X - p.X) + (poi.Z - p.Z) * (poi.Z - p.Z) < r * r)
            {
                st.Discovered.Add(poi.Id); st.Known.Add(poi.Id);
                Hud.Banner(poi.Name, RegionInfo.Get(poi.Region).Name);
                Audio.Play("discovery", -4);
                Skills.Gain("tracking", 2); Skills.Gain("survival", 2);
                st.Log($"Discovered {poi.Name} ({RegionInfo.Get(poi.Region).Name}).", "explore");
                Contracts.OnVisit(poi);
            }
        }
        foreach (var s in w.Settlements)
        {
            float d = new Vector2(s.X - p.X, s.Z - p.Z).Length();
            if (d < s.Radius + 30 && st.VisitedTowns.Add(s.Id))
            {
                Hud.Banner(s.Name, s.Blurb);
                st.Log($"Reached {s.Name}.", "explore");
                Audio.Play("discovery", -4);
                SaveSystem.Save("autosave");
            }
        }
    }

    void UpdateAmbience(Vector3 p)
    {
        var a = Audio.Ambience; var w = G.World;
        if (a == null) return;
        a.Wind = Sky.Now.Wind; a.Rain = Sky.Now.Rain; a.Snow = Sky.Now.Snow * Sky.Now.Wind;
        a.Forest = Foliage.ForestDensity(w, p.X, p.Z); a.Night = Sky.Night; a.Hour = Sky.Hour;
        a.Indoors = Player.Indoors; a.Season = (int)Sky.Season; a.Listener = p;
        var town = w.NearestSettlement(p.X, p.Z, out float td);
        a.InTown = td < town.Radius + 80;
        a.NearFire = NearFire(p, 6);
        // water nearby
        float river = 0, lake = 0;
        foreach (var r in w.Rivers) foreach (var q in r.Pts) { float d = new Vector2(q.x - p.X, q.z - p.Z).Length(); if (d < 90) river = MathF.Max(river, (1 - d / 90) * MathF.Min(1, q.width / 20)); }
        foreach (var l in w.Lakes) { float rr = WorldGen.LakeR(l, p.X, p.Z); if (rr < 1.4f) lake = MathF.Max(lake, M.SmoothStep(1.4f, 1f, rr)); }
        a.River = Water.Frozen ? river * 0.15f : river; a.Lake = Water.Frozen ? 0 : lake;
        a.Danger = People?.Danger(p) ?? 0;
    }

    // ------------------------------------------------------------------ fires
    public bool NearFire(Vector3 p, float r)
    {
        foreach (var (id, n) in _fires) if (IsInstanceValid(n) && n.GlobalPosition.DistanceTo(p) < r && FireLit(id)) return true;
        return Camping?.FireNear(p, r) ?? false;
    }
    public bool FireLit(string id) => G.State.Cooldowns.TryGetValue("fire:" + id, out var until) && until > G.State.Minutes;
    public void LightFire(string id, Node3D at, float minutes)
    {
        G.State.Cooldowns["fire:" + id] = Math.Max(G.State.Minutes, G.State.Cooldowns.GetValueOrDefault("fire:" + id)) + minutes;
        if (!_fires.ContainsKey(id) || !IsInstanceValid(_fires[id])) { var fx = FireFx.Make(1f); at.AddChild(fx); _fires[id] = fx; }
    }
    public void RefreshFire(string id, Node3D at)
    {
        if (FireLit(id) && (!_fires.TryGetValue(id, out var n) || !IsInstanceValid(n))) { var fx = FireFx.Make(1f); at.AddChild(fx); _fires[id] = fx; }
    }

    /// <summary>Light or tend a fire. Uses firewood (or sticks) and a lighter or matches.</summary>
    public bool TryLight(string id, Node3D at)
    {
        if (!Inv.HasTool("lighter")) { Notify("You need matches or a lighter.", false); return false; }
        string fuel = Inv.Count("firewood") > 0 ? "firewood" : Inv.Count("sticks") >= 3 ? "sticks" : null;
        if (fuel == null) { Notify("You need firewood (or 3 kindling sticks).", false); return false; }
        Inv.Remove(fuel, fuel == "sticks" ? 3 : 1);
        var l = Inv.FindTool("lighter"); l.Cond -= Db.Item(l.Id).Wear; if (l.Cond <= 0) { G.State.P.Inv.Remove(l); Notify("Used up your matches.", false); }
        LightFire(id, at, fuel == "sticks" ? 36 : 60 * (1 + Skills.Level("survival") * 0.05f));
        Audio.Play3D("campfire_light", at.GlobalPosition, -2);
        Skills.Gain("survival", 1);
        PassTime(5);
        return true;
    }

    // ------------------------------------------------------------------ interaction
    public void Interact(Interactable it)
    {
        if (it == null || Player.Dead) return;
        var st = G.State;
        switch (it.Kind)
        {
            case "container":
                Ui.OpenContainer(it.Str("title", "Container"), Loot.Open(it.Str("id"), it.Str("loot", "cabin")));
                Audio.Play3D("door_open", it.GlobalPosition, -10, 1.3f);
                break;
            case "door":
                {
                    bool open = !it.Data.GetValueOrDefault("open", false).AsBool();
                    it.Data["open"] = open;
                    var tw = it.CreateTween();
                    float baseY = it.HasMeta("closedY") ? (float)it.GetMeta("closedY") : it.Rotation.Y;
                    if (!it.HasMeta("closedY")) it.SetMeta("closedY", baseY);
                    tw.TweenProperty(it, "rotation:y", open ? baseY + 1.75f : baseY, 0.45f).SetTrans(Tween.TransitionType.Sine);
                    Audio.Play3D(open ? "door_open" : "door_close", it.GlobalPosition, -4);
                    it.Prompt = open ? "Close door" : "Open door";
                    break;
                }
            case "bed":
                {
                    int rent = it.Int("rent");
                    if (rent > 0 && !st.Cooldowns.ContainsKey("room:" + it.Int("settlement")) || rent > 0 && st.Cooldowns["room:" + it.Int("settlement")] < st.Minutes)
                    {
                        Ui.Choice("Lodging", $"A bed for the night costs {rent} ₽. Includes a hot meal and tea.", new[] { ($"Pay {rent} ₽ and sleep", (Action)(() =>
                        {
                            if (st.P.Money < rent) { Notify("You can't afford it.", false); return; }
                            st.P.Money -= rent; st.Cooldowns["room:" + it.Int("settlement")] = st.Minutes + 20 * 60;
                            st.P.Hunger = Math.Min(100, st.P.Hunger + 35); st.P.Thirst = Math.Min(100, st.P.Thirst + 30);
                            Audio.Play("cash", -4); Ui.OpenRest(true);
                        })), ("Not now", null) });
                    }
                    else Ui.OpenRest(true);
                    break;
                }
            case "fire": case "stove":
                {
                    string id = it.Str("id", it.GetPath().ToString());
                    var at = it.FindChild("fire", true, false) as Node3D ?? it;
                    if (!FireLit(id)) { if (TryLight(id, at)) Notify("The fire catches. Warm hands, cook food, boil water.", false); }
                    else Ui.OpenCraft(it.Kind == "stove" ? "stove" : "fire", id, at);
                    break;
                }
            case "workbench": Ui.OpenCraft("workbench", null, null); break;
            case "note":
                {
                    string doc = it.Str("lore");
                    var poi = it.Data.ContainsKey("poi") ? G.World.Pois[it.Int("poi")] : null;
                    string extra = Lore.Read(doc, poi);
                    var d = Lore.Docs[doc];
                    Ui.ShowDoc(d.Title, d.Text + extra);
                    break;
                }
            case "shop": Trade.OpenShop(it.Int("settlement"), it.Str("service")); break;
            case "board": Ui.OpenBoard(it.Int("settlement")); break;
            case "radio": Radio.Use(it); break;
            case "water":
                st.P.Thirst = 100; Audio.Play("drink", -4);
                if (Inv.HasTool("canteen") && Inv.Count("water_bottle") < 3) { Inv.Add("water_bottle", 1); Notify("You drink your fill and top up your canteen.", false); }
                else Notify("Cold, clean well water.", false);
                break;
            case "property": Home.Interact(it.Str("id"), it); break;
            case "trophywall": Ui.OpenTrophies(); break;
            case "carcass":
                {
                    var c = Wildlife.Carcass(it.Str("id"));
                    if (c == null) { it.QueueFree(); break; }
                    Wildlife.Record(c);
                    Ui.OpenHarvest(c);
                    break;
                }
            case "camp": Camping.Interact(it); break;
            case "gather": Gather(it); break;
            case "npc": People.Talk(it); break;
            case "npc_dog":
                Ui.Choice(st.Dog.Name, $"{st.Dog.Name} wags her tail and looks up at you.", new (string, Action)[]
                {
                    (st.Dog.Mode == 0 ? "Stay here" : "Follow me", () => Dog.Command()),
                    ("Find the wounded animal", () => Dog.Track()),
                    ("Go home", () => Dog.SendHome()),
                    (Inv.Count("dog_food") > 0 ? "Give a biscuit" : "Scratch behind the ears", () => { if (Inv.Remove("dog_food")) st.Dog.Loyalty = MathF.Min(1, st.Dog.Loyalty + 0.1f); Audio.Play3D("dog_whine", Dog.GlobalPosition, -8, 1.3f); }),
                });
                break;
            case "vehicle": Vehicles.Enter(it.Str("id")); break;
            case "sign": Ui.ShowDoc(it.Prompt, it.Str("text")); break;
            case "ladder": if (it.Data.ContainsKey("top")) Player.Teleport((Vector3)it.Data["top"], Player.Yaw); break;
            case "homeslot": Home.UseSlot(it); break;
            default: Notify(it.Prompt, false); break;
        }
    }

    void Gather(Interactable it)
    {
        if (it.Data.ContainsKey("forage")) { Forage.Pick(it); return; }
        string item = it.Str("item"); int n = Math.Max(1, it.Int("count", 1));
        Inv.Add(item, n);
        G.State.Cooldowns["gather:" + it.Str("id")] = G.State.Minutes + 4 * 1440;
        Notify($"Picked up {Db.Name(item)} ×{n}.", false);
        Audio.Play("pickup", -6);
        it.GetParent()?.QueueFree();
    }

    /// <summary>Picking berries, gathering kindling, chopping dead wood — found by looking at plants.</summary>
    public (string prompt, Action act) PlantAction()
    {
        if (Player.LookAt != null || Player.InVehicle) return (null, null);
        var p = Player.GlobalPosition; var fwd = Player.Facing;
        foreach (var pl in Terrain.PlantsNear(p + fwd * 1.5f, 2.2f))
        {
            string key = $"plant:{(int)pl.Pos.X}:{(int)pl.Pos.Z}";
            if (G.State.Cooldowns.TryGetValue(key, out var until) && until > G.State.Minutes) continue;
            if (pl.Kind == Flora.BerryBush && Sky.Season is Season.Summer or Season.Autumn)
                return ("Pick berries", () => { int n = 2 + Skills.Level("survival") / 3; Inv.Add("berries", n); G.State.Cooldowns[key] = G.State.Minutes + 3 * 1440; PassTime(10); Notify($"Picked lingonberries ×{n}.", false); Audio.Play("pickup", -8); });
            if (pl.Kind is Flora.DeadTree or Flora.Log or Flora.Stump)
                return (Inv.HasTool("hatchet") ? "Chop firewood" : "Gather kindling", () =>
                {
                    if (Inv.HasTool("hatchet")) { Inv.Add("firewood", 2); PassTime(25); Audio.Play("chop", -2); Player.Act("AxeChop", 2.5f); Notify("Chopped 2 firewood.", false); var h = Inv.FindTool("hatchet"); h.Cond -= 0.01f; }
                    else { Inv.Add("sticks", 3); PassTime(10); Notify("Gathered kindling sticks ×3.", false); Player.Act("SearchLow", 2f); }
                    G.State.Cooldowns[key] = G.State.Minutes + 5 * 1440; Skills.Gain("survival", 0.5f);
                });
            if (pl.Kind is Flora.Spruce or Flora.Pine or Flora.Birch or Flora.Larch && Foliage.ForestDensity(G.World, p.X, p.Z) > 0.2f)
                return ("Gather kindling", () => { Inv.Add("sticks", 2); G.State.Cooldowns[key] = G.State.Minutes + 2 * 1440; PassTime(8); Notify("Gathered kindling sticks ×2.", false); Player.Act("SearchLow", 1.5f); });
        }
        // mushrooms in autumn forests (anywhere with dense forest, occasionally)
        return (null, null);
    }

    public void TryChop(Player p)
    {
        var (prompt, act) = PlantAction();
        if (prompt == "Chop firewood") act();
    }

    public void TakePhoto()
    {
        Audio.Play("camera_shutter", -2);
        var cam = Player.Cam; var fwd = -cam.GlobalBasis.Z; var cp = cam.GlobalPosition;
        string subject = null;
        foreach (var a in Wildlife.Animals)
        {
            if (!a.Alive) continue;
            var to = a.Center - cp; float d = to.Length();
            if (d < 140 && to.Normalized().Dot(fwd) > 0.985f) { subject = "animal:" + a.Def.Id; G.State.Photos.Add(Hash.Str(subject).GetHashCode()); Notify($"Photographed a {a.Def.Name.ToLower()}.", false); Skills.Gain("tracking", 2); break; }
        }
        if (subject == null)
            foreach (var poi in G.World.Pois)
            {
                if (!poi.Landmark) continue;
                var to = new Vector3(poi.X, poi.Y + 15, poi.Z) - cp; float d = to.Length();
                if (d < 3000 && to.Normalized().Dot(fwd) > 0.99f) { subject = "poi:" + poi.Id; G.State.Photos.Add(Hash.Str(subject).GetHashCode()); Notify($"Photographed {poi.Name}.", false); break; }
            }
        if (subject == null) Notify("A nice picture of… something.", false);
        else Contracts.OnPhoto(subject);
        Hud.Flash(-1);
    }

    public void OnCatch(FishDef f, float kg) => Contracts.OnCatch(f, kg);

    // ------------------------------------------------------------------ sleep & death
    public void Sleep(float hours, bool sleeping)
    {
        Ui.CloseAll();
        Hud.Fade(1f, 0.4f);
        float mins = hours * 60; float step = 10;
        var st = G.State;
        float startHp = st.P.Health;
        for (float t = 0; t < mins; t += step)
        {
            AdvanceTime(step, sleeping, !sleeping);
            if (st.P.Health < startHp - 15 || Player.Dead) { Notify("You wake with a start — something's wrong.", true); break; }
            if (sleeping && st.P.Warmth < 10) { Notify("Too cold to sleep any longer.", true); break; }
            if (People.HostileNear(Player.GlobalPosition, 60) || Wildlife.Animals.Any(a => a.Alive && a.State == AState.Charge)) { Notify("You're woken by a noise nearby!", true); break; }
        }
        ApplySeason(false);
        GetTree().CreateTimer(0.6f).Timeout += () => Hud.Fade(0f, 0.8f);
        if (sleeping) { SaveSystem.Save("autosave"); Skills.Gain("survival", hours * 0.3f); }
    }

    void OnDied(string why)
    {
        G.State.Log($"Died ({why}).", "death");
        Input.MouseMode = Input.MouseModeEnum.Visible;
        GetTree().CreateTimer(2.5f).Timeout += () => Ui.DeathScreen(why);
    }

    public void Notify(string text, bool important) => Hud?.Toast(text, important);

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && Settings.PauseOnFocusLoss && Ready && !Ui.IsOpen && !Player.Dead) Ui.OpenPause();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Ready) return;
        if (e.IsActionPressed("quicksave")) { if (Player.Dead) return; SaveSystem.Save("quicksave"); Notify("Quick saved.", false); }
        if (e.IsActionPressed("quickload")) { if (SaveSystem.Exists("quicksave")) Main.I.LoadGame("quicksave"); }
        if (Ui.IsOpen || Player.Dead) return;
        if (e.IsActionPressed("pause") && (HandMap.Up || HandCompass.Up)) { HandMap.Up = false; HandCompass.Up = false; GetViewport().SetInputAsHandled(); return; }
        if (e.IsActionPressed("map")) { GetViewport().SetInputAsHandled(); if (HandMap.Up) { HandMap.Up = false; Ui.OpenMap(); } else HandMap.Toggle(); return; }
        if (e.IsActionPressed("compass")) { HandCompass.Toggle(); return; }
        if (e.IsActionPressed("pin")) { GetViewport().SetInputAsHandled(); var pp = Player.GlobalPosition; Pins.Edit(new MapPin { X = pp.X, Z = pp.Z, Kind = "animals" }, true, null); return; }
        bool any = e.IsActionPressed("pause") || e.IsActionPressed("inventory") || e.IsActionPressed("map") || e.IsActionPressed("journal") || e.IsActionPressed("craft") || e.IsActionPressed("camp") || e.IsActionPressed("rest") || e.IsActionPressed("help");
        if (any) GetViewport().SetInputAsHandled();
        if (e.IsActionPressed("pause")) Ui.OpenPause();
        else if (e.IsActionPressed("inventory")) Ui.OpenInventory();
        else if (e.IsActionPressed("journal")) Ui.OpenJournal();
        else if (e.IsActionPressed("craft")) Ui.OpenCraft("hands", null, null);
        else if (e.IsActionPressed("camp")) Camping.OpenMenu();
        else if (e.IsActionPressed("rest")) Ui.OpenRest(false);
        else if (e.IsActionPressed("dog")) Dog.Command();
        else if (e.IsActionPressed("help")) Ui.OpenHelp();
        else if (e.IsActionPressed("hud")) Hud.Visible = !Hud.Visible;
        else if (e.IsActionPressed("interact") && Player.LookAt == null)
        {
            var (p, act) = PlantAction();
            if (act != null) act();
            else if (Player.InVehicle) Vehicles.Exit();
        }
    }
}

/// <summary>Campfire / stove flames: flickering light + ember particles.</summary>
public partial class FireFx : Node3D
{
    OmniLight3D _l; float _t;
    public static FireFx Make(float size)
    {
        var f = new FireFx { Name = "FireFx" };
        f._l = new OmniLight3D { LightColor = new Color(1f, 0.55f, 0.22f), LightEnergy = 2.2f * size, OmniRange = 9 * size, ShadowEnabled = false, Position = new Vector3(0, 0.5f, 0) };
        f.AddChild(f._l);
        var pm = new ParticleProcessMaterial { Direction = Vector3.Up, Spread = 12, InitialVelocityMin = 0.5f, InitialVelocityMax = 1.2f, Gravity = new Vector3(0, 0.6f, 0), ScaleMin = 0.5f, ScaleMax = 1f, Color = new Color(1f, 0.6f, 0.2f), EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.25f * size };
        var mat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, AlbedoTexture = StructureStreamer.SoftDot(), AlbedoColor = new Color(1, 0.7f, 0.3f) };
        f.AddChild(new GpuParticles3D { Amount = 24, Lifetime = 0.9f, ProcessMaterial = pm, DrawPass1 = new QuadMesh { Size = new Vector2(0.35f, 0.5f) * size, Material = mat }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var smoke = StructureStreamer.Smoke(0.4f); smoke.Position = new Vector3(0, 1.2f, 0); f.AddChild(smoke);
        return f;
    }
    public override void _Process(double delta)
    {
        _t += (float)delta * 9;
        _l.LightEnergy = 2.0f + MathF.Sin(_t) * 0.25f + MathF.Sin(_t * 2.3f) * 0.15f;
    }
}

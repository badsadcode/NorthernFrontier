using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Camps (tent, fire, stove, lantern, storage) that persist where you leave them; snares and foothold traps that
/// catch while you're away; portable tree stands; and items you drop on the ground.
/// </summary>
public partial class Camping : Node3D
{
    readonly Dictionary<string, Node3D> _nodes = new();
    float _scanT;

    public override void _Process(double delta)
    {
        if (Player.I == null || G.State == null) return;
        _scanT -= (float)delta; if (_scanT > 0) return; _scanT = 1;
        var p = Player.I.GlobalPosition; var st = G.State;
        var want = new HashSet<string>();
        foreach (var c in st.Camps) if (Near(p, c.X, c.Z, 350)) { want.Add("camp:" + c.Id); if (!_nodes.ContainsKey("camp:" + c.Id)) _nodes["camp:" + c.Id] = BuildCamp(c); }
        foreach (var t in st.Traps) if (Near(p, t.X, t.Z, 250)) { want.Add("trap:" + t.Id); if (!_nodes.ContainsKey("trap:" + t.Id)) _nodes["trap:" + t.Id] = BuildTrap(t); }
        foreach (var s in st.Stands) { var v = Parse(s); if (Near(p, v.X, v.Z, 400)) { want.Add("stand:" + s); if (!_nodes.ContainsKey("stand:" + s)) _nodes["stand:" + s] = BuildStand(v); } }
        foreach (var (id, items) in st.Containers) if (id.StartsWith("drop_") && items.Count > 0) { var parts = id.Split('_'); float x = float.Parse(parts[1]), z = float.Parse(parts[2]); if (Near(p, x, z, 200)) { want.Add("drop:" + id); if (!_nodes.ContainsKey("drop:" + id)) _nodes["drop:" + id] = BuildDrop(id, new Vector3(x, G.World.GroundHeight(x, z), z)); } }
        foreach (var k in _nodes.Keys.ToList()) if (!want.Contains(k)) { if (IsInstanceValid(_nodes[k])) _nodes[k].QueueFree(); _nodes.Remove(k); }
        // traps catch things while unattended
        foreach (var t in st.Traps)
        {
            if (t.Caught != null) continue;
            double hours = (st.Minutes - Math.Max(t.Placed, t.Checked)) / 60.0;
            if (hours < 4) continue;
            var r = new Rng(Hash.Str(t.Id) ^ (uint)(st.Minutes / 240));
            if (Near(p, t.X, t.Z, 60)) continue; // not while you're standing next to it
            float chance = (float)Math.Min(0.5, hours / 48.0) * (1 + Skills.Level("hunting") * 0.05f);
            if (r.Chance(chance * 0.25f))
            {
                var reg = RegionInfo.Get(G.World.RegionAt(t.X, t.Z));
                var options = t.Kind == "snare" ? new[] { "hare", "hare", "fox", "grouse" } : Wildlife.I.NearestWater(new Vector3(t.X, 0, t.Z), 80).HasValue ? new[] { "beaver", "fox", "wolf" } : new[] { "fox", "wolf", "lynx", "fox" };
                t.Caught = r.Pick(options);
                if (_nodes.TryGetValue("trap:" + t.Id, out var n)) { n.QueueFree(); _nodes.Remove("trap:" + t.Id); }
            }
        }
    }
    static bool Near(Vector3 p, float x, float z, float r) => (p.X - x) * (p.X - x) + (p.Z - z) * (p.Z - z) < r * r;
    static Vector3 Parse(string s) { var a = s.Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); return new Vector3(a[0], a[1], a[2]); }

    CampState NearestCamp(Vector3 p, float r) => G.State.Camps.FirstOrDefault(c => Near(p, c.X, c.Z, r));
    CampState GetOrMakeCamp(Vector3 p)
    {
        var c = NearestCamp(p, 18);
        if (c != null) return c;
        var reg = RegionInfo.Get(G.World.RegionAt(p.X, p.Z));
        c = new CampState { Id = $"camp{(long)G.State.Minutes}", X = p.X, Y = p.Y, Z = p.Z, Name = $"Camp in {reg.Name} (day {G.State.Day})" };
        G.State.Camps.Add(c);
        return c;
    }
    void Rebuild(CampState c) { if (_nodes.TryGetValue("camp:" + c.Id, out var n)) { n.QueueFree(); _nodes.Remove("camp:" + c.Id); } _scanT = 0; }

    Node3D BuildCamp(CampState c)
    {
        var root = new Node3D { Name = "Camp_" + c.Id }; AddChild(root);
        root.GlobalPosition = new Vector3(c.X, G.World.GroundHeight(c.X, c.Z), c.Z);
        Vector3 At(float x, float z) { var p = new Vector3(c.X + x, 0, c.Z + z); p.Y = G.World.GroundHeight(p.X, p.Z); return p - root.GlobalPosition; }
        if (c.Fire)
        {
            var f = Props.Make("campfire", 1); f.Position = At(0, 0); root.AddChild(f);
            var it = Interactable.Make("fire", "Campfire", new Vector3(1.2f, 0.6f, 1.2f), At(0, 0) + new Vector3(0, 0.3f, 0)); it.Data["id"] = c.Id + "_fire";
            var mark = new Marker3D { Name = "fire" }; it.AddChild(mark);
            root.AddChild(it);
            GameWorld.I.RefreshFire(c.Id + "_fire", it);
        }
        if (c.Tent) { var t = Props.Make("tent", 2); t.Position = At(3.2f, 1.5f); t.Rotation = new Vector3(0, c.Yaw, 0); root.AddChild(t); var it = Interactable.Make("camp", "Tent: sleep / camp", new Vector3(2, 1.2f, 2), At(3.2f, 1.5f) + new Vector3(0, 0.6f, 0)); it.Data["id"] = c.Id; root.AddChild(it); }
        if (c.Stove) { var t = Props.Make("stove_camp", 3); t.Position = At(-1.6f, 1.2f); root.AddChild(t); var it = Interactable.Make("stove", "Camp stove", new Vector3(0.6f, 0.5f, 0.6f), At(-1.6f, 1.2f) + new Vector3(0, 0.25f, 0)); it.Data["id"] = c.Id + "_stove"; it.AddChild(new Marker3D { Name = "fire" }); root.AddChild(it); GameWorld.I.RefreshFire(c.Id + "_stove", it); }
        if (c.Lantern) { var t = Props.Make("lantern", 4); t.Position = At(1.5f, -1.4f); root.AddChild(t); root.AddChild(new OmniLight3D { Position = At(1.5f, -1.4f) + new Vector3(0, 0.5f, 0), LightColor = new Color(1, 0.75f, 0.45f), LightEnergy = 1.4f, OmniRange = 8 }); }
        if (c.Storage) { var t = Props.Make("crate", 5); t.Position = At(-2.5f, -1); root.AddChild(t); var it = Interactable.Make("container", "Camp storage", new Vector3(1, 0.8f, 0.8f), At(-2.5f, -1) + new Vector3(0, 0.4f, 0)); it.Data["id"] = "camp_" + c.Id; it.Data["title"] = "Camp storage"; it.Data["loot"] = "none"; root.AddChild(it); if (!G.State.Containers.ContainsKey("camp_" + c.Id)) { G.State.Containers["camp_" + c.Id] = c.Items; G.State.Looted["camp_" + c.Id] = 1e12; } }
        return root;
    }

    Node3D BuildTrap(TrapState t)
    {
        var root = new Node3D(); AddChild(root);
        root.GlobalPosition = new Vector3(t.X, G.World.GroundHeight(t.X, t.Z), t.Z);
        var k = new MeshKit();
        if (t.Kind == "snare") { k.Cylinder(Vector3.Zero, 0.5f, 0.02f, 0.015f, 4, new Color("#5a4a3a")); k.Pipe(new Vector3(0, 0.4f, 0), new Vector3(0.3f, 0.05f, 0), 0.004f, 0.004f, 3, new Color("#a0a0a0")); }
        else { k.Cylinder(Vector3.Zero, 0.05f, 0.22f, 0.22f, 8, new Color("#3a3a3a")); k.Box(new Vector3(0, 0.05f, 0), new Vector3(0.3f, 0.04f, 0.06f), new Color("#555")); }
        root.AddChild(new MeshInstance3D { Mesh = k.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true }) });
        if (t.Caught != null && Db.Animals.TryGetValue(t.Caught, out var def))
        {
            var a = Animal.Spawn(def, root.GlobalPosition, Hash.Str(t.Id));
            root.AddChild(a); a.Position = new Vector3(0.4f, 0, 0); a.PoseDead();
        }
        var it = Interactable.Make("camp", t.Caught != null ? $"Check {t.Kind}: {Db.Animals[t.Caught].Name} caught!" : $"Check {t.Kind} (empty)", new Vector3(0.8f, 0.5f, 0.8f), new Vector3(0, 0.25f, 0));
        it.Data["trap"] = t.Id; root.AddChild(it);
        return root;
    }

    Node3D BuildStand(Vector3 p)
    {
        var root = new Node3D(); AddChild(root); root.GlobalPosition = p;
        var k = new MeshKit(); var wood = new Color("#6a523a");
        float h = 3.4f;
        foreach (var (x, z) in new[] { (-0.7f, -0.7f), (0.7f, -0.7f), (-0.7f, 0.7f), (0.7f, 0.7f) }) k.Pipe(new Vector3(x * 1.3f, -0.5f, z * 1.3f), new Vector3(x, h, z), 0.06f, 0.05f, 5, wood);
        k.Box(new Vector3(0, h, 0), new Vector3(1.8f, 0.1f, 1.8f), wood);
        k.Box(new Vector3(0, h + 0.5f, -0.85f), new Vector3(1.8f, 0.08f, 0.08f), wood);
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(1.8f, 0.1f, 1.8f) }, Position = new Vector3(0, h, 0) });
        // a steep stair of steps up the back
        for (int i = 0; i < 10; i++)
        {
            float y = 0.32f * (i + 1), z = 1.9f - i * 0.12f;
            k.Box(new Vector3(0, y, z), new Vector3(0.7f, 0.06f, 0.3f), wood);
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.7f, 0.1f, 0.35f) }, Position = new Vector3(0, y, z) });
        }
        root.AddChild(new MeshInstance3D { Mesh = k.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true }) });
        root.AddChild(body);
        return root;
    }

    Node3D BuildDrop(string id, Vector3 p)
    {
        var it = Interactable.Make("container", "Your dropped items", new Vector3(0.6f, 0.4f, 0.6f), Vector3.Zero);
        it.Data["id"] = id; it.Data["title"] = "Dropped items"; it.Data["loot"] = "none";
        it.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.22f, Height = 0.32f, Material = new StandardMaterial3D { AlbedoColor = new Color("#6a5a3a") } } });
        AddChild(it); it.GlobalPosition = p + new Vector3(0, 0.15f, 0);
        G.State.Looted[id] = 1e12;
        return it;
    }
    public void SpawnDrop(string id, Vector3 p) { _scanT = 0; }

    public bool FireNear(Vector3 p, float r)
    {
        foreach (var c in G.State.Camps) if ((c.Fire && GameWorld.I.FireLit(c.Id + "_fire") || c.Stove && GameWorld.I.FireLit(c.Id + "_stove")) && Near(p, c.X, c.Z, r + 1)) return true;
        return false;
    }
    public bool InTent(Vector3 p) => G.State.Camps.Any(c => c.Tent && Near(p, c.X + 3.2f, c.Z + 1.5f, 2.8f));

    // ------------------------------------------------------------------ actions
    public void Place(ItemStack s)
    {
        var P = Player.I; var p = P.GlobalPosition + P.Facing * 2f; p.Y = G.World.GroundHeight(p.X, p.Z);
        var d = Db.Item(s.Id);
        if (P.Indoors && d.Tool is "tent" or "stand") { GameWorld.I.Notify("Not indoors.", false); return; }
        if (G.World.GroundNormalY(p.X, p.Z) < 0.8f && d.Tool is "tent" or "stand") { GameWorld.I.Notify("The ground here is too steep.", false); return; }
        if (G.World.WaterDepth(p.X, p.Z) > 0.1f) { GameWorld.I.Notify("Not in the water.", false); return; }
        switch (d.Tool)
        {
            case "tent": { var c = GetOrMakeCamp(P.GlobalPosition); if (c.Tent) { GameWorld.I.Notify("This camp already has a tent.", false); return; } c.Tent = true; c.Yaw = P.Yaw; Consume(s); GameWorld.I.PassTime(20); Rebuild(c); GameWorld.I.Notify("Tent pitched. This camp will be here when you come back.", false); G.State.Log($"Made camp: {c.Name}.", "camp"); break; }
            case "stove": { var c = GetOrMakeCamp(P.GlobalPosition); c.Stove = true; Consume(s); Rebuild(c); break; }
            case "lantern": { var c = GetOrMakeCamp(P.GlobalPosition); c.Lantern = true; Consume(s); Rebuild(c); break; }
            case "crate": { var c = GetOrMakeCamp(P.GlobalPosition); c.Storage = true; Consume(s); Rebuild(c); break; }
            case "stand": G.State.Stands.Add(string.Join(",", new[] { p.X, p.Y, p.Z, P.Yaw }.Select(x => x.ToString(CultureInfo.InvariantCulture)))); Consume(s); GameWorld.I.PassTime(30); _scanT = 0; GameWorld.I.Notify("Tree stand set up. Climb the steps at the back.", false); break;
            case "snare": case "trap": G.State.Traps.Add(new TrapState { Id = $"trap{(long)G.State.Minutes}_{G.State.Traps.Count}", Kind = d.Tool == "snare" ? "snare" : "foothold trap", X = p.X, Y = p.Y, Z = p.Z, Placed = G.State.Minutes }); Consume(s); GameWorld.I.PassTime(10); _scanT = 0; GameWorld.I.Notify("Set. Check back in a day or so.", false); break;
        }
    }
    static void Consume(ItemStack s) { s.Count--; if (s.Count <= 0) G.State.P.Inv.Remove(s); }

    public void Interact(Interactable it)
    {
        var st = G.State;
        if (it.Data.ContainsKey("trap"))
        {
            var t = st.Traps.FirstOrDefault(x => x.Id == it.Str("trap")); if (t == null) return;
            if (t.Caught != null)
            {
                var def = Db.Animals[t.Caught];
                var r = new Rng(Hash.Str(t.Id));
                float w = r.Range(def.WMin, def.WMax);
                if (def.Hide != null) Inv.Add(def.Hide, 1, r.Range(0.7f, 1f));
                if (def.Meat != null) Inv.Add(def.Meat, 1, 1, MathF.Round(w * def.MeatPct, 1));
                if (def.Fly) Inv.Add("feathers", 6);
                st.Kills.TryGetValue(def.Id, out int k); st.Kills[def.Id] = k + 1;
                Skills.Gain("hunting", 4);
                GameWorld.I.Notify($"Took a {def.Name.ToLower()} from the {t.Kind}. Reset it for another catch.", false);
                Contracts.OnSpecies(def.Id);
                t.Caught = null; t.Checked = st.Minutes;
            }
            else Ui.Choice(t.Kind, "Nothing yet. Leave it set, or pick it up?", new (string, Action)[] { ("Leave it", null), ("Pick it up", () => { st.Traps.Remove(t); Inv.Add(t.Kind == "snare" ? "snare" : "trap_foothold"); _scanT = 0; }) });
            if (_nodes.TryGetValue("trap:" + t.Id, out var n)) { n.QueueFree(); _nodes.Remove("trap:" + t.Id); }
            _scanT = 0;
            return;
        }
        var c = st.Camps.FirstOrDefault(x => x.Id == it.Str("id")); if (c == null) return;
        Ui.Choice(c.Name, "Your tent. Sleep here, or pack the camp up and take everything with you.", new (string, Action)[]
        {
            ("Sleep", () => Ui.OpenRest(true)),
            ("Pack up camp", () => PackUp(c)),
            ("Close", null),
        });
    }

    void PackUp(CampState c)
    {
        if (c.Tent) Inv.Add("tent"); if (c.Stove) Inv.Add("stove"); if (c.Lantern) Inv.Add("lantern"); if (c.Storage) Inv.Add("storage_box");
        foreach (var it in c.Items) Inv.AddTo(G.State.P.Inv, it);
        G.State.Containers.Remove("camp_" + c.Id);
        G.State.Camps.Remove(c); Rebuild(c);
        GameWorld.I.PassTime(15);
        GameWorld.I.Notify("Camp packed up.", false);
    }

    public void OpenMenu()
    {
        var P = Player.I; var st = G.State;
        var (s, v) = Ui.Panel("Camp", new Vector2(560, 470));
        s.ToggleAction = "camp";
        var near = NearestCamp(P.GlobalPosition, 18);
        v.AddChild(Ui.L(near != null ? $"You're at {near.Name}." : "Choose a sheltered spot. A camp stays where you make it.", 16, null, true));
        void B(string t, bool ok, Action a) { var b = Ui.Btn(t, () => { Ui.Close(s); a(); }); b.Disabled = !ok; b.CustomMinimumSize = new Vector2(0, 38); v.AddChild(b); }
        bool fuel = Inv.Count("firewood") > 0 || Inv.Count("sticks") >= 3;
        B("Build a campfire here (firewood or 3 sticks + matches)", fuel && Inv.HasTool("lighter") && !P.Indoors && !P.Swimming, () =>
        {
            var c = GetOrMakeCamp(P.GlobalPosition + P.Facing * 1.5f);
            if (!c.Fire) { c.Fire = true; c.X = P.GlobalPosition.X + P.Facing.X * 1.5f; c.Z = P.GlobalPosition.Z + P.Facing.Z * 1.5f; Rebuild(c); }
            GetTree().CreateTimer(1.2).Timeout += () => { if (_nodes.TryGetValue("camp:" + c.Id, out var n)) { var it = n.GetChildren().OfType<Interactable>().FirstOrDefault(i => i.Kind == "fire"); if (it != null) GameWorld.I.TryLight(c.Id + "_fire", it); } };
        });
        B("Pitch tent", Inv.HasTool("tent"), () => Place(Inv.FindTool("tent")));
        B("Set up camp stove", Inv.HasTool("stove"), () => Place(Inv.FindTool("stove")));
        B("Gather kindling (15 min)", Foliage.ForestDensity(G.World, P.GlobalPosition.X, P.GlobalPosition.Z) > 0.1f, () => { int n = new Rng((uint)st.Minutes).Range(2, 5); Inv.Add("sticks", n); GameWorld.I.PassTime(15); GameWorld.I.Notify($"Gathered {n} kindling sticks.", false); P.Act("SearchLow", 2); });
        B("Collect river/lake water", Wildlife.I.NearestWater(P.GlobalPosition, 12).HasValue, () => { Inv.Add("dirty_water", 2); GameWorld.I.Notify("Filled two bottles with untreated water. Boil it at a fire.", false); });
        B("Rest / wait", true, () => Ui.OpenRest(false));
        Ui.Push(s);
    }
}

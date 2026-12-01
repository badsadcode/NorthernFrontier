using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Homes: buy a house in a settlement, or claim and restore a derelict homestead or hunting cabin. Improve it with
/// upgrades (storage, workbench, stove, generator and lights, trophy wall, kennel, garage, radio…). Optional.
/// </summary>
public static class Home
{
    public record Upgrade(string Id, string Name, int Money, (string id, int n)[] Mats, string Prop, string Kind, string Desc, string Needs = null);
    public static readonly Upgrade[] Upgrades =
    {
        new("bed", "Proper bed", 2000, new[] { ("cloth", 2) }, "bedroll", "bed", "Sleep well at home."),
        new("storage", "Storage shelves", 0, new[] { ("planks", 4), ("nails", 1) }, "shelves", "container", "A big chest for everything you own."),
        new("stove", "Cooking stove", 6000, new (string, int)[0], "wood_stove", "stove", "Cook, boil water, warm the house."),
        new("fireplace", "Stone fireplace", 4500, new[] { ("planks", 2) }, "fireplace", "fire", "The best spot in the north on a winter night."),
        new("workbench", "Workbench", 0, new[] { ("planks", 6), ("nails", 2), ("tools_old", 1) }, "workbench", "workbench", "Tan leather, reload ammo, repair, mount trophies."),
        new("weapon_rack", "Weapon rack", 0, new[] { ("planks", 3), ("nails", 1) }, "weapon_rack", "container", "Store and show off your rifles."),
        new("trophy_wall", "Trophy wall", 0, new[] { ("planks", 2) }, "trophy_board", "trophywall", "Hang your trophy mounts and display your best hunts."),
        new("smokehouse", "Smokehouse", 0, new[] { ("planks", 6), ("nails", 2) }, "smokehouse", "fire", "Smoke meat and fish for the winter."),
        new("generator", "Diesel generator", 12000, new[] { ("petrol", 1) }, "generator", "generator", "Power for lights and the radio."),
        new("lights", "Electric lighting", 3000, new[] { ("copper_wire", 2) }, "lamp_post", "lights", "Warm light in every window.", "generator"),
        new("water", "Water pump", 5000, new[] { ("mech_parts", 1) }, "water_tank", "water", "Clean water without walking to the river."),
        new("radio", "Radio set", 0, new[] { ("radio", 1), ("electronics", 2) }, "radio_set", "radio", "Weather reports and distress calls at home.", "generator"),
        new("kennel", "Dog kennel", 0, new[] { ("planks", 4), ("nails", 1) }, "kennel", "kennel", "A warm place for a hunting dog."),
        new("garage", "Garage", 8000, new[] { ("planks", 12), ("nails", 4) }, "garage", "garage", "Shelter and storage for a vehicle."),
    };

    record Prop(string Id, string Name, int Price, int Stages, int Settlement, int Poi);
    static IEnumerable<Prop> AllProps()
    {
        var w = G.World;
        yield return new("kedrovka_house", "House in Kedrovka", 45000, 0, 0, -1);
        yield return new("ozyorsk_dacha", "Lakeside dacha, Ozyorsk", 80000, 0, 2, -1);
        yield return new("pereval_hut", "Stone hut, Perevalnoye", 30000, 0, 5, -1);
        foreach (var p in w.Pois)
        {
            if (p.Kind == PoiKind.Homestead) yield return new($"homestead_{p.Id}", p.Name, 0, 3, -1, p.Id);
            if (p.Kind == PoiKind.HuntingCabin && p.Id % 3 == 0) yield return new($"cabin_{p.Id}", p.Name, 0, 1, -1, p.Id);
        }
    }
    static Prop Find(string id) => AllProps().FirstOrDefault(p => p.Id == id);
    public static Vector3? Position(string id)
    {
        var p = Find(id); if (p == null) return null;
        if (p.Poi >= 0) { var q = G.World.Pois[p.Poi]; return new Vector3(q.X, q.Y, q.Z); }
        var s = G.World.Settlements[p.Settlement]; return new Vector3(s.X, s.Y, s.Z);
    }
    public static PropertyState State(string id) { if (!G.State.Props.TryGetValue(id, out var s)) G.State.Props[id] = s = new PropertyState { Id = id }; return s; }
    public static int UpgradeCount() => G.State.Props.Values.Where(p => p.Owned).Select(p => p.Upgrades.Count).DefaultIfEmpty(0).Max();

    public static void Interact(string id, Interactable it)
    {
        var p = Find(id); if (p == null) return;
        var ps = State(id); var st = G.State;
        if (!ps.Owned)
        {
            if (p.Price > 0) { Ui.Choice(p.Name, $"This house is for sale through the land office: {Ui.Money(p.Price)}.", new (string, Action)[] { ("Buy it", () => Buy(p)), ("Not now", null) }); return; }
            int stage = ps.Repair;
            var mats = new[] { ("planks", 6), ("nails", 2) };
            bool have = mats.All(m => Inv.Count(m.Item1) >= m.Item2) && Inv.HasTool("hatchet");
            Ui.Choice(p.Name, $"Nobody has lived here for years. You could claim it — {(p.Stages - stage)} round(s) of repairs left (each: planks ×6, nails ×2, a hatchet and most of a day's work).",
                new (string, Action)[] { (have ? "Repair (8 hours)" : "Need planks ×6, nails ×2 and a hatchet", () => { if (!have) return; foreach (var (m, n) in mats) Inv.Remove(m, n); GameWorld.I.Sleep(8, false); ps.Repair++; Skills.Gain("crafting", 15); if (ps.Repair >= p.Stages) { ps.Owned = true; G.State.HomeId = id; G.State.Log($"Restored {p.Name}. It's mine now.", "home"); GameWorld.I.Notify($"{p.Name} is yours.", true); } else GameWorld.I.Notify("Repairs progressing.", false); }), ("Later", null) });
            return;
        }
        OpenHomeMenu(id);
    }

    static void Buy(Prop p)
    {
        var st = G.State;
        if (st.P.Money < p.Price) { GameWorld.I.Notify("You can't afford it yet.", false); return; }
        st.P.Money -= p.Price; var ps = State(p.Id); ps.Owned = true; st.HomeId = p.Id;
        st.Log($"Bought {p.Name}.", "home"); GameWorld.I.Notify($"You own {p.Name}!", true); Audio.Play("cash");
        RefreshBuilt();
    }

    public static void OpenRealty(int sid)
    {
        var (s, v) = Ui.Panel("Land office", new Vector2(760, 560));
        var st = G.State;
        v.AddChild(Ui.L("\"Houses come up for sale when people move south. Derelict places out in the woods — those are free to whoever fixes them up.\"", 16, null, true));
        foreach (var p in AllProps().Where(p => p.Price > 0))
        {
            var ps = State(p.Id); var pp = p;
            v.AddChild(Ui.Row(Ui.L($"{p.Name} — {(ps.Owned ? "yours" : Ui.Money(p.Price))}", 17), Ui.Spacer(), ps.Owned ? Ui.L("Owned", 16, Ui.Good) : Ui.Btn("Buy", () => { Buy(pp); Ui.Close(s); }, 100)));
        }
        v.AddChild(new HSeparator());
        var derelict = AllProps().Where(p => p.Price == 0).ToList();
        v.AddChild(Ui.L($"Derelict properties in the territory: {derelict.Count}. Marking them on your map.", 15, Ui.Faded, true));
        foreach (var p in derelict) if (p.Poi >= 0) st.Known.Add(p.Poi);
        if (!string.IsNullOrEmpty(st.HomeId)) v.AddChild(Ui.L($"Your home: {Find(st.HomeId)?.Name}. Set another owned place as home by visiting it.", 15, Ui.Faded, true));
        Ui.Push(s);
    }

    public static void OpenHomeMenu(string id)
    {
        var p = Find(id); var ps = State(id); var st = G.State;
        st.HomeId = id;
        var (s, v) = Ui.Panel(p.Name + " (home)", new Vector2(820, 680));
        v.AddChild(Ui.L("Improvements appear in and around the house. Materials come from scavenging, shops and the workbench.", 15, Ui.Faded, true));
        var list = new VBoxContainer(); v.AddChild(Ui.Scroll(list, 470));
        foreach (var u in Upgrades)
        {
            bool has = ps.Upgrades.Contains(u.Id);
            bool need = u.Needs == null || ps.Upgrades.Contains(u.Needs);
            bool can = !has && need && st.P.Money >= u.Money && u.Mats.All(m => Inv.Count(m.id) >= m.n);
            var row = new HBoxContainer();
            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            info.AddChild(Ui.L(u.Name + (has ? " ✓" : ""), 17, has ? Ui.Good : Ui.Ink));
            string cost = string.Join(", ", u.Mats.Select(m => $"{Db.Name(m.id)} {Inv.Count(m.id)}/{m.n}").Prepend(u.Money > 0 ? Ui.Money(u.Money) : null).Where(x => x != null));
            info.AddChild(Ui.L(u.Desc + (has ? "" : $"  —  {cost}{(need ? "" : $" (needs {Upgrades.First(x => x.Id == u.Needs).Name.ToLower()})")}"), 14, Ui.Faded, true));
            row.AddChild(info);
            var uu = u;
            if (!has) { var b = Ui.Btn("Build", () => { st.P.Money -= uu.Money; foreach (var m in uu.Mats) Inv.Remove(m.id, m.n); ps.Upgrades.Add(uu.Id); GameWorld.I.PassTime(uu.Money > 0 ? 60 : 180); Audio.Play("hammer"); Skills.Gain("crafting", 6); st.Log($"Home: added {uu.Name.ToLower()}.", "home"); Ui.Close(s); RefreshBuilt(); OpenHomeMenu(id); }, 90); b.Disabled = !can; row.AddChild(b); }
            list.AddChild(row);
        }
        v.AddChild(Ui.Row(Ui.Btn("Sleep", () => { Ui.Close(s); Ui.OpenRest(true); }, 120), Ui.Btn("Storage", () => { Ui.Close(s); Ui.OpenContainer("Home storage", ps.Storage); }, 120), Ui.Btn("Trophies", () => { Ui.Close(s); Ui.OpenJournal(2); }, 120), Ui.Spacer(), Ui.Btn("Close", () => Ui.Close(s), 100)));
        Ui.Push(s);
    }

    static void RefreshBuilt()
    {
        foreach (var (key, node) in GameWorld.I.Structures.All) OnBuilt(key, node);
    }

    /// <summary>Spawns upgrade props at the builder's home_slot_* markers in an owned property.</summary>
    public static void OnBuilt(string key, Node3D root)
    {
        foreach (var it in root.FindChildren("*", "StaticBody3D", true, false).OfType<Interactable>())
        {
            if (it.Kind != "property") continue;
            string id = it.Str("id"); var ps = State(id);
            it.Prompt = ps.Owned ? "Home" : Find(id)?.Price > 0 ? $"For sale ({Ui.Money(Find(id).Price)})" : "Derelict — claim and restore";
            if (!ps.Owned) continue;
            var house = it.GetParent() as Node3D ?? root;
            foreach (var m in root.FindChildren("home_slot_*", "Marker3D", true, false).Cast<Marker3D>())
            {
                string slot = m.Name.ToString()["home_slot_".Length..];
                if (m.GetNodeOrNull("Up") != null) continue;
                var u = Upgrades.FirstOrDefault(x => x.Id == slot);
                if (slot == "storage") u = Upgrades.First(x => x.Id == "storage");
                if (u == null || !ps.Upgrades.Contains(u.Id)) continue;
                var holder = new Node3D { Name = "Up" }; m.AddChild(holder);
                if (u.Kind != "lights") { var pr = Props.Make(u.Prop, Hash.Str(id + slot)); holder.AddChild(pr); }
                Interactable ui = null;
                switch (u.Kind)
                {
                    case "container": ui = Interactable.Make("container", u.Name, new Vector3(1.2f, 1.2f, 0.8f), new Vector3(0, 0.6f, 0)); ui.Data["id"] = $"home_{id}_{u.Id}"; ui.Data["title"] = u.Name; ui.Data["loot"] = "none"; G.State.Looted[$"home_{id}_{u.Id}"] = 1e12; if (!G.State.Containers.ContainsKey($"home_{id}_{u.Id}")) G.State.Containers[$"home_{id}_{u.Id}"] = u.Id == "storage" ? ps.Storage : new(); break;
                    case "stove": case "fire": ui = Interactable.Make(u.Kind, u.Name, new Vector3(1, 1, 1), new Vector3(0, 0.5f, 0)); ui.Data["id"] = $"home_{id}_{u.Id}"; ui.AddChild(new Marker3D { Name = "fire", Position = new Vector3(0, 0.3f, 0) }); GameWorld.I.RefreshFire($"home_{id}_{u.Id}", ui); break;
                    case "workbench": ui = Interactable.Make("workbench", "Workbench", new Vector3(1.6f, 1, 0.8f), new Vector3(0, 0.5f, 0)); break;
                    case "trophywall": ui = Interactable.Make("trophywall", "Trophy wall", new Vector3(2, 1.5f, 0.3f), new Vector3(0, 1.2f, 0)); break;
                    case "bed": ui = Interactable.Make("bed", "Sleep", new Vector3(1, 0.6f, 2), new Vector3(0, 0.3f, 0)); break;
                    case "water": ui = Interactable.Make("water", "Water pump", new Vector3(0.8f, 1.2f, 0.8f), new Vector3(0, 0.6f, 0)); break;
                    case "radio": ui = Interactable.Make("radio", "Radio set", new Vector3(0.6f, 0.5f, 0.5f), new Vector3(0, 0.8f, 0)); break;
                    case "generator": holder.AddChild(new Node3D()); var snd = Audio.PlayLoop("generator_loop", holder, -14); break;
                    case "lights":
                        foreach (var off in new[] { new Vector3(0, 2.2f, 0), new Vector3(3, 2.2f, 0), new Vector3(-3, 2.2f, 0) }) { var l = new OmniLight3D { LightColor = new Color(1, 0.85f, 0.6f), LightEnergy = 1.5f, OmniRange = 7, Position = off }; holder.AddChild(l); l.AddToGroup("night_light"); }
                        break;
                    case "kennel": ui = Interactable.Make("homeslot", "Kennel", new Vector3(1, 1, 1), new Vector3(0, 0.5f, 0)); ui.Data["slot"] = "kennel"; break;
                    case "garage": ui = Interactable.Make("homeslot", "Garage", new Vector3(2, 2, 2), new Vector3(0, 1, 0)); ui.Data["slot"] = "garage"; break;
                }
                if (ui != null) holder.AddChild(ui);
                // trophy mounts on the wall
                if (u.Kind == "trophywall")
                {
                    int k = 0;
                    foreach (var t in G.State.P.Inv.Concat(ps.Storage).Where(x => x.Id == "trophy_mount").Take(6))
                    {
                        var plaque = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 0.6f, 0.06f), Material = new StandardMaterial3D { AlbedoColor = new Color("#5a3a22") } }, Position = new Vector3(-1.2f + (k % 3) * 1.2f, 1.6f - (k / 3) * 0.8f, 0.1f) };
                        holder.AddChild(plaque); k++;
                    }
                }
            }
        }
    }

    public static void UseSlot(Interactable it)
    {
        switch (it.Str("slot"))
        {
            case "kennel": if (G.State.Dog.Adopted) GameWorld.I.Dog.SendHome(); else GameWorld.I.Notify("An empty kennel. A hunting dog would love it.", false); break;
            case "garage": GameWorld.I.Notify("Park a vehicle here to keep it safe. Its storage is always available.", false); break;
        }
    }
}

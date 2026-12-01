using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

public static partial class Ui
{
    static readonly string[] CatOrder = { "weapon", "ammo", "clothing", "tool", "food", "drink", "meat", "fish", "medical", "hide", "trophy", "material", "fuel", "bait", "valuable", "document", "quest" };
    static string CatName(string c) => c switch { "weapon" => "Weapons", "ammo" => "Ammunition", "clothing" => "Clothing", "tool" => "Tools", "food" => "Food", "drink" => "Drink", "meat" => "Meat", "fish" => "Fish", "medical" => "Medical", "hide" => "Hides & furs", "trophy" => "Trophies", "material" => "Materials", "fuel" => "Fuel", "bait" => "Bait", "valuable" => "Valuables", "document" => "Documents", _ => "Other" };

    // ------------------------------------------------------------------ inventory
    public static void OpenInventory()
    {
        var (s, v) = Panel("Inventory", new Vector2(1180, 720));
        s.ToggleAction = "inventory";
        var P = G.State.P;
        var cols = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; cols.AddThemeConstantOverride("separation", 14); v.AddChild(cols);
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(300, 0) }; cols.AddChild(left);
        var mid = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; cols.AddChild(mid);
        var right = new VBoxContainer { CustomMinimumSize = new Vector2(340, 0) }; cols.AddChild(right);
        var footer = new HBoxContainer(); v.AddChild(footer);
        ItemStack sel = null; string selSlot = null;
        Action refresh = null;
        void Select(ItemStack it, string slot) { sel = it; selSlot = slot; refresh(); }
        refresh = () =>
        {
            foreach (var c in left.GetChildren()) c.QueueFree();
            foreach (var c in mid.GetChildren()) c.QueueFree();
            foreach (var c in right.GetChildren()) c.QueueFree();
            foreach (var c in footer.GetChildren()) c.QueueFree();
            left.AddChild(L("Equipment", 20, Rust));
            foreach (var slot in Inv.ClothSlots.Concat(Inv.WeaponSlots))
            {
                var e = Inv.Equipped(slot);
                string label = $"{char.ToUpper(slot[0]) + slot[1..]}: " + (e == null ? "—" : Inv.Describe(e));
                var b = Btn(label, () => { if (e != null) Select(e, slot); });
                b.Alignment = HorizontalAlignment.Left; b.ClipText = true; b.CustomMinimumSize = new Vector2(290, 30);
                if (e != null && e == sel) b.AddThemeColorOverride("font_color", Rust);
                left.AddChild(b);
            }
            left.AddChild(new HSeparator());
            left.AddChild(L($"Warmth {Inv.Warmth():0} · Camo {Inv.Camo() * 100:0}% · Armor {Inv.Armor() * 100:0}%", 15, Faded, true));
            var st = G.State; var p = st.P;
            left.AddChild(L($"Health {p.Health:0}  Hunger {p.Hunger:0}  Thirst {p.Thirst:0}", 15, Faded));
            left.AddChild(L($"Energy {p.Energy:0}  Warmth {p.Warmth:0}  Feels {Survival.FeelsLike:0}°", 15, Faded));
            // item list grouped by category
            var list = new VBoxContainer();
            foreach (var cat in CatOrder.Concat(new[] { "misc" }))
            {
                var items = P.Inv.Where(i => (Db.Item(i.Id)?.Cat ?? "misc") == cat || cat == "misc" && !CatOrder.Contains(Db.Item(i.Id)?.Cat ?? "misc")).ToList();
                if (items.Count == 0) continue;
                list.AddChild(L(CatName(cat), 16, Olive));
                foreach (var it in items)
                {
                    var d = Db.Item(it.Id);
                    string cond = d?.Spoil > 0 ? $"  {(it.Cond > 0.6f ? "fresh" : it.Cond > 0.3f ? "ageing" : "spoiling")}" : d?.Cat is "weapon" or "clothing" or "tool" ? $"  {it.Cond * 100:0}%" : "";
                    var b = Btn($"{Inv.Describe(it)}{cond}   {Inv.StackWeight(it):0.0} kg", () => Select(it, null));
                    b.Alignment = HorizontalAlignment.Left; b.CustomMinimumSize = new Vector2(0, 28);
                    if (it == sel) b.AddThemeColorOverride("font_color", Rust);
                    list.AddChild(b);
                }
            }
            if (P.Inv.Count == 0) list.AddChild(L("Your pack is empty.", 16, Faded));
            mid.AddChild(Scroll(list, 560));
            // details
            if (sel != null)
            {
                var d = Db.Item(sel.Id);
                right.AddChild(L(Inv.Describe(sel), 21, Rust, true));
                right.AddChild(L(CatName(d?.Cat ?? ""), 15, Faded));
                right.AddChild(L(d?.Desc ?? "", 16, null, true));
                var w = d?.Weapon;
                var info = new List<string>();
                if (w != null) info.Add($"Calibre: {string.Join(", ", w.Ammo.Select(Db.Name))}\nCapacity {w.Mag} · {w.Action} action · zoom {w.Zoom:0.#}×\nLoaded: {sel.Ammo} × {Db.Name(sel.AmmoType)}");
                if (d?.Cat == "clothing") info.Add($"Warmth {d.Warmth} · camo {d.Camo * 100:0}% · armor {d.Armor * 100:0}%{(d.Carry > 0 ? $" · carry +{d.Carry} kg" : "")}");
                if (d?.Food != 0 || d?.Water != 0) info.Add($"Food {d.Food:0} · water {d.Water:0}{(d.Warm > 0 ? $" · warmth +{d.Warm}" : "")}");
                info.Add($"Weight {Inv.UnitWeight(sel):0.00} kg · value ~{Ui.Money(Inv.Value(sel))}" + (sel.Count > 1 ? " each" : ""));
                right.AddChild(L(string.Join("\n", info), 15, Faded, true));
                right.AddChild(new HSeparator());
                var acts = new VBoxContainer(); right.AddChild(acts);
                void A(string t, Action a) { var b = Btn(t, () => { a(); refresh(); }); b.CustomMinimumSize = new Vector2(0, 34); acts.AddChild(b); }
                if (selSlot != null) A("Unequip", () => { Inv.Unequip(selSlot); Player.I.RefreshHeld(); sel = null; });
                else
                {
                    if (Inv.SlotFor(sel) != null)
                    {
                        if (w != null && w.Kind != "pistol") { A("Equip as primary", () => { Inv.Equip(sel, "primary"); }); A("Equip as secondary", () => { Inv.Equip(sel, "secondary"); }); }
                        else A("Equip", () => { var slot = Inv.SlotFor(sel); Inv.Equip(sel); if (Player.I.HeldId == sel.Id) Player.I.RefreshHeld(); });
                    }
                    if (d?.Cat is "food" or "drink" or "meat" or "fish" && sel.Id != "dog_food" && (d.Food > 0 || d.Water > 0)) A(d.Cat == "drink" ? "Drink" : "Eat", () => { GameWorld.I.Notify(Survival.Consume(sel), false); Player.I.Act(d.Cat == "drink" ? "Drink" : "Eat", 2); if (sel.Count <= 0) sel = null; });
                    if (d?.Cat == "medical") A("Use", () => { GameWorld.I.Notify(Survival.Treat(sel), false); Player.I.Act("BandageArm", 2.5f); if (sel.Count <= 0) sel = null; });
                    if (sel.Id == "scent_cover") A("Apply", () => { Player.I.ScentUntil = (float)G.State.Minutes + 60; sel.Count--; if (sel.Count <= 0) { P.Inv.Remove(sel); sel = null; } GameWorld.I.Notify("You smell like a pine tree. Animals won't scent you for an hour.", false); });
                    if (sel.Id == "batteries") A("Change flashlight batteries", () => { G.State.Flags.Remove("torch_dead"); sel.Count--; if (sel.Count <= 0) { P.Inv.Remove(sel); sel = null; } });
                    if (d?.Tool is "binoculars" or "rangefinder" or "camera" or "rod" or "caller") A("Hold in hands", () => { Player.I.SelectTool(sel.Id); });
                    if (d?.Tool is "tent" or "stove" or "lantern" or "crate" or "stand" or "snare" or "trap") A("Set up here", () => { GameWorld.I.Camping.Place(sel); sel = null; Close(s); });
                    if (sel.Id == "survey_map") A("Read", () =>
                    {
                        var pp = Player.I.GlobalPosition; var reg = G.World.RegionAt(pp.X, pp.Z);
                        Exploration.RevealRegion(reg);
                        int n = 0; foreach (var poi in G.World.Pois.Where(x => x.Region == reg && (x.Landmark || x.Kind is PoiKind.AbandonedVillage or PoiKind.Mine or PoiKind.RailwayStation))) if (G.State.Known.Add(poi.Id)) n++;
                        sel.Count--; if (sel.Count <= 0) { P.Inv.Remove(sel); sel = null; }
                        ShowDoc("Regional survey map", $"A faded 1970s survey sheet of {RegionInfo.Get(reg).Name}. You copy it onto your own map.\n\nRegion revealed; {n} landmarks and old sites marked.");
                    });
                    if (sel?.Id == "cache_map") A("Read", () => { var poi = G.World.Pois.Where(pp => pp.Kind == PoiKind.SupplyCache && !G.State.Known.Contains(pp.Id)).OrderBy(pp => Hash.U(pp.Id, 3)).FirstOrDefault(); if (poi != null) { G.State.Known.Add(poi.Id); ShowDoc("Hand-drawn map", $"Crude pencil marks, a river, a ridge and an X.\n\nMarked on your map: {poi.Name} in {RegionInfo.Get(poi.Region).Name}."); } else ShowDoc("Hand-drawn map", "You already know every spot it shows."); sel.Count--; if (sel.Count <= 0) { P.Inv.Remove(sel); sel = null; } });
                    if (w != null && sel.Ammo > 0) A("Unload", () => { Inv.Add(sel.AmmoType, sel.Ammo); sel.Ammo = 0; });
                    A("Drop", () => { DropItem(sel); sel = null; });
                }
            }
            else right.AddChild(L("Select an item.", 16, Faded));
            footer.AddChild(L($"Carrying {Inv.Carried():0.0} / {Inv.Capacity():0} kg", 17, Inv.LoadFactor() > 1 ? Bad : Ink));
            footer.AddChild(Bar(M.Clamp01(Inv.LoadFactor()), Inv.LoadFactor() > 1 ? Bad : Olive, 200));
            footer.AddChild(Spacer());
            footer.AddChild(L($"Money: {Money(P.Money)}", 18, Rust));
        };
        refresh();
        Push(s);
    }

    static void DropItem(ItemStack s)
    {
        var P = G.State.P; P.Inv.Remove(s);
        // dropped items go into a little ground cache that persists
        var pos = Player.I.GlobalPosition + Player.I.Facing * 0.8f;
        string id = $"drop_{(int)pos.X}_{(int)pos.Z}";
        if (!G.State.Containers.TryGetValue(id, out var l)) G.State.Containers[id] = l = new();
        Inv.AddTo(l, s);
        GameWorld.I.Camping.SpawnDrop(id, pos);
    }

    // ------------------------------------------------------------------ container transfer
    public static void OpenContainer(string title, List<ItemStack> items, Action onClose = null)
    {
        var (s, v) = Panel(title, new Vector2(1040, 640));
        var P = G.State.P;
        var cols = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; cols.AddThemeConstantOverride("separation", 16); v.AddChild(cols);
        var a = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; var b = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        cols.AddChild(a); cols.AddChild(new VSeparator()); cols.AddChild(b);
        var footer = new HBoxContainer(); v.AddChild(footer);
        Action refresh = null;
        refresh = () =>
        {
            foreach (var c in a.GetChildren()) c.QueueFree(); foreach (var c in b.GetChildren()) c.QueueFree(); foreach (var c in footer.GetChildren()) c.QueueFree();
            a.AddChild(L(title, 19, Rust));
            var la = new VBoxContainer();
            foreach (var it in items.ToList()) { var x = it; var bt = Btn($"{Inv.Describe(it)}  ({Inv.StackWeight(it):0.0} kg)", () => { items.Remove(x); Inv.AddTo(P.Inv, x); Audio.Play("pickup", -8); refresh(); }); bt.Alignment = HorizontalAlignment.Left; la.AddChild(bt); }
            if (items.Count == 0) la.AddChild(L("Empty.", 16, Faded));
            a.AddChild(Scroll(la, 470));
            b.AddChild(L("Your pack", 19, Rust));
            var lb = new VBoxContainer();
            foreach (var it in P.Inv.ToList()) { var x = it; var bt = Btn($"{Inv.Describe(it)}  ({Inv.StackWeight(it):0.0} kg)", () => { P.Inv.Remove(x); Inv.AddTo(items, x); refresh(); }); bt.Alignment = HorizontalAlignment.Left; lb.AddChild(bt); }
            b.AddChild(Scroll(lb, 470));
            footer.AddChild(Btn("Take all", () => { foreach (var it in items.ToList()) { items.Remove(it); Inv.AddTo(P.Inv, it); } Audio.Play("pickup", -6); refresh(); }, 140));
            footer.AddChild(Spacer());
            footer.AddChild(L($"Carrying {Inv.Carried():0.0} / {Inv.Capacity():0} kg", 17, Inv.LoadFactor() > 1 ? Bad : Ink));
            footer.AddChild(Btn("Close", () => Close(s), 120));
        };
        refresh();
        s.TreeExiting += () => onClose?.Invoke();
        Push(s);
    }

    // ------------------------------------------------------------------ harvest
    public static void OpenHarvest(CarcassState c)
    {
        var def = Db.Animals[c.Species];
        var (s, v) = Panel(c.Legendary ? $"{c.Name} — {def.Name}" : def.Name, new Vector2(620, 520));
        Action refresh = null;
        var body = new VBoxContainer(); v.AddChild(body);
        refresh = () =>
        {
            foreach (var ch in body.GetChildren()) ch.QueueFree();
            float hours = (float)((G.State.Minutes - c.Died) / 60);
            body.AddChild(L($"Weight {c.Weight:0.0} kg · {(hours < 1 ? "just killed" : $"dead about {hours:0} h")}{(c.Player ? "" : " · killed by predators")}", 16, Faded));
            if (c.Player && def.Trophy != null)
            {
                string medal = Wildlife.Medal(c.Score);
                body.AddChild(L($"Trophy score {c.Score:0.0}{(medal != "" ? $" — {medal}" : "")}", 18, medal == "" ? Ink : Rust));
            }
            body.AddChild(new HSeparator());
            if (def.Meat != null)
            {
                body.AddChild(L($"Usable meat: {c.MeatLeft:0.0} kg", 17));
                var row = Row();
                foreach (float kg in new[] { 2f, 5f, 10f, 0f })
                    if (c.MeatLeft > 0.05f && (kg == 0 || kg < c.MeatLeft)) row.AddChild(Btn(kg == 0 ? "All I can carry" : $"Take {kg:0} kg", () => { GameWorld.I.Notify(GameWorld.I.Wildlife.Harvest(c, "meat", kg), false); refresh(); }));
                body.AddChild(row);
            }
            if (def.Hide != null) body.AddChild(Btn(c.HideTaken ? "Skinned" : $"Skin: {Db.Name(def.Hide)}", () => { GameWorld.I.Notify(GameWorld.I.Wildlife.Harvest(c, "hide"), false); refresh(); }));
            if (def.Fly) body.AddChild(Btn(c.HideTaken ? "Plucked" : "Pluck feathers", () => { GameWorld.I.Notify(GameWorld.I.Wildlife.Harvest(c, "feathers"), false); refresh(); }));
            if (def.Trophy != null && !c.TrophyTaken) body.AddChild(Btn($"Take trophy: {Db.Name(def.Trophy)}", () => { GameWorld.I.Notify(GameWorld.I.Wildlife.Harvest(c, "trophy"), false); refresh(); }));
            if (c.FatLeft > 0) body.AddChild(Btn($"Render fat ({c.FatLeft})", () => { GameWorld.I.Notify(GameWorld.I.Wildlife.Harvest(c, "fat"), false); refresh(); }));
            if (!Inv.HasTool("knife")) body.AddChild(L("You need a knife to field dress game.", 16, Bad));
            body.AddChild(L($"Carrying {Inv.Carried():0.0} / {Inv.Capacity():0} kg. Big animals take more than one trip — the carcass stays here for a few days.", 15, Faded, true));
        };
        refresh();
        v.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        v.AddChild(Row(Spacer(), Btn("Done", () => Close(s), 120)));
        Player.I.Act("SearchLow", 2);
        Push(s);
    }

    // ------------------------------------------------------------------ crafting
    public static void OpenCraft(string station, string fireId, Node3D fireAt)
    {
        string title = station switch { "fire" => "Campfire", "stove" => "Stove", "workbench" => "Workbench", "camp" => "Camp", _ => "Crafting" };
        var (s, v) = Panel(title, new Vector2(900, 660));
        s.ToggleAction = station == "hands" ? "craft" : null;
        var list = new VBoxContainer();
        var sc = Scroll(list, 480); v.AddChild(sc);
        var foot = new HBoxContainer(); v.AddChild(foot);
        Action refresh = null;
        refresh = () =>
        {
            foreach (var c in list.GetChildren()) c.QueueFree(); foreach (var c in foot.GetChildren()) c.QueueFree();
            if (fireId != null)
            {
                double left = G.State.Cooldowns.GetValueOrDefault("fire:" + fireId) - G.State.Minutes;
                foot.AddChild(L(left > 0 ? $"The fire will burn for {left / 60:0.0} more hours." : "The fire is out.", 16, Faded));
                foot.AddChild(Btn("Add firewood", () => { if (Inv.Remove("firewood")) { GameWorld.I.LightFire(fireId, fireAt, 60); refresh(); } else GameWorld.I.Notify("No firewood.", false); }));
                foot.AddChild(Btn("Sit and warm up (1 h)", () => { Close(s); Player.I.Act("SitGround", 3); GameWorld.I.Sleep(1, false); }));
            }
            foot.AddChild(Spacer());
            foot.AddChild(Btn("Close", () => Close(s), 110));
            var opts = Crafting.Options(station == "hands" ? "hands" : station);
            if (station == "hands") opts = opts.Where(o => o.Group is "Make" or "Repair").ToList();
            string group = null;
            foreach (var o in opts.OrderBy(o => o.Group))
            {
                if (o.Group != group) { group = o.Group; list.AddChild(L(group, 17, Olive)); }
                var row = new HBoxContainer();
                var lab = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                lab.AddChild(L(o.Label, 17, o.Can ? Ink : Faded)); lab.AddChild(L(o.Detail, 14, Faded, true));
                row.AddChild(lab);
                var oo = o;
                var b = Btn("Do it", () => { oo.Do(); refresh(); }, 100); b.Disabled = !o.Can; row.AddChild(b);
                list.AddChild(row);
            }
            if (opts.Count == 0) list.AddChild(L(station is "fire" or "stove" ? "Nothing to cook. Raw meat, fish, dirty water, kasha and pelmeni can be cooked here." : "Nothing you can make here right now.", 16, Faded, true));
        };
        refresh();
        Push(s);
    }
}

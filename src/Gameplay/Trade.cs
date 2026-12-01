using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Shops: each settlement service sells its own goods and buys what it cares about. Prices vary by settlement
/// (remote places pay more for supplies, the trading post pays best for furs), by reputation and by your trading skill.
/// Stock restocks a little every day.
/// </summary>
public static class Trade
{
    static readonly Dictionary<string, string[]> Sells = new()
    {
        ["general"] = new[] { "survey_map", "canned_meat", "canned_fish", "bread", "crackers", "kasha", "tea", "coffee", "salo", "condensed_milk", "water_bottle", "kvass", "chocolate", "matches", "lighter", "map_territory", "compass", "flashlight", "batteries", "bandage", "firewood", "kerosene", "cookpot", "canteen", "rope", "cloth", "cap_wool", "shirt_flannel", "sweater_wool", "gloves_work", "trousers_work", "boots_rubber", "backpack_small", "rucksack", "sewing_kit", "vodka", "dog_food", "planks", "nails", "pelmeni" },
        ["hunting"] = new[] { "ammo_22lr", "ammo_762x54r", "ammo_308", "ammo_12_bird", "ammo_12_buck", "ammo_12_slug", "arrow", "bolt", "knife", "hatchet", "binoculars", "rangefinder", "caller_deer", "caller_predator", "caller_duck", "caller_boar", "scent_cover", "hood_camo", "jacket_camo", "trousers_camo", "ghillie", "pack_hunting", "pack_frame", "snare", "trap_foothold", "tree_stand", "tent", "bedroll", "toz17", "izh43", "mosin", "recurve", "longbow", "gloves_shooting", "camera", "dog_whistle" },
        ["gunsmith"] = new[] { "toz17", "mosin", "mosin_pu", "sporter", "magnum", "lever", "sks", "vepr", "izh43", "izh27", "pump", "saiga", "makarov", "tokarev", "nagant", "bigbore", "flaregun", "compound", "crossbow", "ammo_22lr", "ammo_762x54r", "ammo_762x39", "ammo_308", "ammo_300wm", "ammo_9x18", "ammo_762x25", "ammo_762x38r", "ammo_357", "ammo_12_buck", "ammo_12_slug", "ammo_12_bird", "ammo_flare", "gun_kit", "brass", "powder", "primers", "lead" },
        ["butcher"] = new[] { "salo", "meat_venison_smoked", "meat_boar_smoked", "fish_smoked", "fat", "knife" },
        ["tavern"] = new[] { "berry_jam", "tea_hot", "coffee_hot", "kasha_cooked", "pelmeni_cooked", "bread", "vodka", "kvass", "cognac", "fish_cooked" },
        ["doctor"] = new[] { "bandage", "antiseptic", "painkillers", "antibiotics", "splint", "medkit" },
        ["mechanic"] = new[] { "petrol", "mech_parts", "spark_plugs", "car_battery", "toolbox", "copper_wire", "batteries", "radio", "stove", "lantern", "kerosene", "storage_box" },
        ["fishing"] = new[] { "rod_basic", "rod_good", "ice_auger", "bait_worms", "lure_spinner", "lure_fly", "boots_rubber", "fish_smoked" },
    };
    static readonly Dictionary<string, string[]> Buys = new()
    {
        ["general"] = new[] { "food", "drink", "valuable", "material", "fuel", "tool", "clothing", "fish", "meat", "hide" },
        ["hunting"] = new[] { "hide", "trophy", "ammo", "weapon", "tool", "clothing" },
        ["gunsmith"] = new[] { "weapon", "ammo", "material" },
        ["butcher"] = new[] { "meat", "fish", "hide", "food" },
        ["tavern"] = new[] { "fish", "meat", "food", "drink", "valuable" },
        ["doctor"] = new[] { "medical" },
        ["forage"] = new string[0],
        ["mechanic"] = new[] { "material", "fuel", "tool", "valuable" },
        ["fishing"] = new[] { "fish", "bait", "tool" },
    };

    static string Key(int s, string svc) => $"s{s}_{svc}";

    public static MerchantState Merchant(int sid, string svc)
    {
        var st = G.State; string k = Key(sid, svc);
        if (!st.Merchants.TryGetValue(k, out var m)) { m = new MerchantState { Id = k }; Restock(m, sid, svc, 1f); st.Merchants[k] = m; }
        return m;
    }

    static void Restock(MerchantState m, int sid, string svc, float amount)
    {
        if (!Sells.TryGetValue(svc, out var list)) return;
        var r = new Rng(Hash.Str(m.Id) ^ (uint)(G.State.Minutes / 1440));
        var town = G.World.Settlements[sid];
        foreach (var id in list)
        {
            var d = Db.Item(id); if (d == null) continue;
            bool rare = d.Value > 15000 || id is "mosin_pu" or "svd" or "magnum" or "rangefinder";
            if (rare && !r.Chance(town.Kind is SettlementKind.LakeTown or SettlementKind.RailwayTown ? 0.6f : 0.25f) && amount >= 1) continue;
            int want = d.Cat == "ammo" ? r.Range(20, 80) : d.Stack > 1 ? r.Range(2, 8) : 1;
            int have = Inv.CountIn(m.Stock, id);
            if (have >= want) continue;
            int add = (int)MathF.Ceiling((want - have) * amount);
            for (int i = 0; i < add && (d.Stack > 1 || i == 0); i++)
            {
                var s = new ItemStack(id, d.Stack > 1 ? add : 1) { Cond = d.Cat is "weapon" ? r.Range(0.7f, 1f) : 1f, Made = G.State.Minutes };
                if (d.Variable) s.Weight = r.Range(0.6f, 1.4f);
                if (Db.Weapons.TryGetValue(id, out var w)) s.AmmoType = w.Ammo.FirstOrDefault();
                Inv.AddTo(m.Stock, s);
                if (d.Stack > 1) break;
            }
        }
        m.Restocked = G.State.Minutes;
    }

    public static void DailyRestock()
    {
        foreach (var (k, m) in G.State.Merchants)
        {
            var parts = k[1..].Split('_', 2); if (parts.Length < 2 || !int.TryParse(parts[0], out int sid)) continue;
            Restock(m, sid, parts[1], 0.35f);
            // stale food leaves the shelves
            m.Stock.RemoveAll(s => Db.Item(s.Id)?.Spoil > 0 && s.Cond < 0.4f);
        }
    }

    /// <summary>Settlement demand multipliers for selling.</summary>
    static float Demand(Settlement s, ItemDef d)
    {
        float m = 1f;
        bool remote = s.Kind is SettlementKind.TradingPost or SettlementKind.HighlandVillage or SettlementKind.MiningSettlement;
        if (remote && d.Cat is "food" or "drink" or "medical" or "ammo" or "fuel") m *= 1.3f;
        if (s.Kind == SettlementKind.TradingPost && d.Cat == "hide") m *= 1.35f;
        if (s.Kind is SettlementKind.HuntingVillage && d.Cat is "meat" or "trophy") m *= 1.2f;
        if (s.Kind is SettlementKind.LakeTown or SettlementKind.FishingVillage && d.Cat == "fish") m *= 1.15f;
        if (s.Kind is SettlementKind.LoggingCamp or SettlementKind.MiningSettlement && d.Cat is "meat") m *= 1.3f;
        if (s.Kind is SettlementKind.RailwayTown && d.Cat is "valuable" or "material") m *= 1.25f;
        if (d.Id is "porcini" or "cloudberries" or "pine_nuts" or "berry_jam" && s.Kind is SettlementKind.LakeTown or SettlementKind.RailwayTown) m *= 1.35f;
        return m;
    }

    public static int BuyPrice(ItemStack s, Settlement town) => Math.Max(1, (int)(Inv.Value(s) * 1.3f * Factions.PriceMul(town.Faction) * (1f - Skills.Level("trading") * 0.02f)));
    public static int SellPrice(ItemStack s, Settlement town, string svc)
    {
        var d = Db.Item(s.Id); if (d == null) return 0;
        if (!Buys.TryGetValue(svc, out var cats) || !cats.Contains(d.Cat)) return 0;
        float mult = 0.5f * Demand(town, d) * (2f - Factions.PriceMul(town.Faction)) * (1f + Skills.Level("trading") * 0.025f);
        if (svc == "butcher" && d.Cat is "meat" or "hide") mult *= 1.25f;
        if (svc == "hunting" && d.Cat is "trophy" or "hide") mult *= 1.15f;
        if (svc == "fishing" && d.Cat is "fish") mult *= 1.2f;
        return Math.Max(1, (int)(Inv.Value(s) * mult));
    }
    public static bool WillBuy(string svc, ItemStack s) => Buys.TryGetValue(svc, out var c) && c.Contains(Db.Item(s.Id)?.Cat ?? "");

    public static void OpenShop(int sid, string svc)
    {
        float h = G.State.HourF;
        if (svc is not ("tavern" or "lodging" or "doctor") && (h < 6.5f || h > 21.5f)) { GameWorld.I.Notify("Closed for the night. Come back after dawn.", false); return; }
        if (svc == "realty") { Home.OpenRealty(sid); return; }
        if (svc == "mechanic") { Ui.OpenTrade(sid, svc, extra: true); return; }
        Ui.OpenTrade(sid, svc);
    }
}

public static partial class Ui
{
    public static void OpenTrade(int sid, string svc, bool extra = false)
    {
        var town = G.World.Settlements[sid];
        var m = Trade.Merchant(sid, svc);
        var (s, v) = Panel($"{People.ServiceName(svc)} — {town.Name}", new Vector2(1160, 720));
        var P = G.State.P;
        var cols = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; cols.AddThemeConstantOverride("separation", 16); v.AddChild(cols);
        var a = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; var b = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        cols.AddChild(a); cols.AddChild(new VSeparator()); cols.AddChild(b);
        var foot = new HBoxContainer(); v.AddChild(foot);
        Action refresh = null;
        refresh = () =>
        {
            foreach (var c in a.GetChildren()) c.QueueFree(); foreach (var c in b.GetChildren()) c.QueueFree(); foreach (var c in foot.GetChildren()) c.QueueFree();
            a.AddChild(L("For sale", 19, Rust));
            var la = new VBoxContainer();
            foreach (var it in m.Stock.OrderBy(x => Db.Item(x.Id)?.Cat).ThenBy(x => Db.Name(x.Id)).ToList())
            {
                var x = it; int price = Trade.BuyPrice(it, town);
                var d = Db.Item(it.Id);
                int unit = price;
                var row = new HBoxContainer();
                var bt = Btn($"{Db.Name(it.Id)}{(d.Variable ? $" {Inv.UnitWeight(it):0.0} kg" : "")}{(it.Count > 1 ? $" ({it.Count})" : "")}", () => { }); bt.Alignment = HorizontalAlignment.Left; bt.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; bt.TooltipText = d.Desc;
                row.AddChild(bt);
                row.AddChild(L(Money(unit), 16, P.Money >= unit ? Ink : Bad));
                int n = d.Cat == "ammo" ? Math.Min(10, it.Count) : 1;
                var buy = Btn(n > 1 ? $"Buy {n}" : "Buy", () =>
                {
                    int cost = unit * n;
                    if (P.Money < cost) { Audio.Play("ui_error", -6); GameWorld.I.Notify("Not enough money.", false); return; }
                    P.Money -= cost; var bought = x.Clone(); bought.Count = n; x.Count -= n; if (x.Count <= 0) m.Stock.Remove(x);
                    Inv.AddTo(P.Inv, bought); Audio.Play("cash", -6); Skills.Gain("trading", cost / 400f); refresh();
                }, 80);
                row.AddChild(buy);
                la.AddChild(row);
            }
            if (m.Stock.Count == 0) la.AddChild(L("Sold out. Come back tomorrow.", 16, Faded));
            a.AddChild(Scroll(la, 500));
            b.AddChild(L("Your goods", 19, Rust));
            var lb = new VBoxContainer();
            foreach (var it in P.Inv.ToList())
            {
                int price = Trade.SellPrice(it, town, svc);
                if (price <= 0) continue;
                var x = it; var d = Db.Item(it.Id);
                var row = new HBoxContainer();
                var lab = Btn(Inv.Describe(it) + (it.Cond < 0.95f && d.Cat is "weapon" or "clothing" or "tool" ? $" ({it.Cond * 100:0}%)" : ""), () => { }); lab.Alignment = HorizontalAlignment.Left; lab.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                row.AddChild(lab);
                row.AddChild(L(Money(price), 16));
                row.AddChild(Btn("Sell", () => { P.Money += price; x.Count--; if (x.Count <= 0) P.Inv.Remove(x); var sold = x.Clone(); sold.Count = 1; if (Db.Item(sold.Id).Cat != "quest") Inv.AddTo(m.Stock, sold); Audio.Play("cash", -6); Skills.Gain("trading", price / 300f); G.State.AddRep(town.Faction, price / 4000f); G.State.Stat("earned", price); refresh(); }, 70));
                if (it.Count > 1) row.AddChild(Btn("All", () => { int tot = price * x.Count; P.Money += tot; P.Inv.Remove(x); Audio.Play("cash", -6); Skills.Gain("trading", tot / 300f); G.State.AddRep(town.Faction, tot / 4000f); G.State.Stat("earned", tot); refresh(); }, 60));
                lb.AddChild(row);
            }
            if (lb.GetChildCount() == 0) lb.AddChild(L("Nothing they want to buy.", 16, Faded));
            b.AddChild(Scroll(lb, 500));
            foot.AddChild(L($"Your money: {Money(P.Money)}", 18, Rust));
            foot.AddChild(L($"   ·   {Factions.Get(town.Faction).Name}: {Factions.Standing(G.State.RepOf(town.Faction))}", 15, Faded));
            foot.AddChild(Spacer());
            if (svc == "doctor")
            {
                int cost = (int)(((100 - P.Health) * 12 + P.Injury * 900 + P.Bleeding * 300) * (G.State.Flags.Contains("irina_discount") ? 0.5f : 1f));
                foot.AddChild(Btn(cost > 0 ? $"Treatment ({Money(cost)})" : "You're healthy", () => { if (cost <= 0 || P.Money < cost) return; P.Money -= cost; P.Health = 100; P.Injury = 0; P.Bleeding = 0; GameWorld.I.PassTime(60); Audio.Play("cash", -6); GameWorld.I.Notify("The doctor patches you up.", false); refresh(); }, 200));
            }
            if (svc == "tavern") foot.AddChild(Btn("Listen to gossip", () => { var n = People.I.Npcs.FirstOrDefault(x => x.Settlement == sid) ?? People.I.Npcs.FirstOrDefault(); ShowDoc("Tavern talk", n != null ? People.I.Rumour(n) : "Nobody's talking tonight."); }, 180));
            if (extra) foot.AddChild(Btn("Vehicles for sale", () => Vehicles.OpenDealer(sid), 180));
            if (svc == "hunting" && town.Kind == SettlementKind.HuntingVillage && !G.State.Dog.Adopted)
                foot.AddChild(Btn("Adopt a Laika puppy (2 500 ₽)", () => { if (P.Money < 2500) { GameWorld.I.Notify("Not enough money.", false); return; } P.Money -= 2500; Dog.Adopt(new[] { "Laika", "Belka", "Strelka", "Naida", "Zhuchka" }[new Random().Next(5)]); GameWorld.I.Notify($"Meet {G.State.Dog.Name}! Press {Controls.KeyName("dog")} to make her follow or stay.", true); refresh(); }, 240));
            foot.AddChild(Btn("Done", () => Close(s), 100));
        };
        refresh();
        Push(s);
    }
}

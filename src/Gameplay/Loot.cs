using System;
using System.Collections.Generic;

namespace NF;

/// <summary>Loot tables for containers. Containers restock after a while so the world never runs dry.</summary>
public static class Loot
{
    public const double RestockMinutes = 6 * 1440;
    static readonly Dictionary<string, (string id, float w, int min, int max)[]> Tables = new()
    {
        ["cabin"] = new[] { ("canned_meat", 3f, 1, 2), ("crackers", 3f, 1, 3), ("tea", 3f, 1, 3), ("matches", 3f, 1, 1), ("firewood", 4f, 1, 3), ("bandage", 2f, 1, 2), ("kerosene", 1.5f, 1, 1), ("ammo_762x54r", 1.5f, 3, 8), ("ammo_12_buck", 1.5f, 2, 6), ("bait_worms", 1f, 3, 8), ("sweater_wool", 0.5f, 1, 1), ("cap_wool", 0.6f, 1, 1), ("vodka", 1f, 1, 1), ("candle", 0f, 0, 0), ("rope", 1f, 1, 1), ("sewing_kit", 0.6f, 1, 1), ("salo", 1f, 1, 1), ("lighter", 0.5f, 1, 1), ("kasha", 1.5f, 1, 2), ("batteries", 1f, 1, 3) },
        ["kitchen"] = new[] { ("canned_meat", 3f, 1, 3), ("canned_fish", 3f, 1, 3), ("kasha", 3f, 1, 2), ("tea", 3f, 1, 2), ("coffee", 1.5f, 1, 2), ("condensed_milk", 2f, 1, 2), ("honey", 0.5f, 1, 1), ("salo", 1.5f, 1, 1), ("pelmeni", 1f, 1, 2), ("water_bottle", 2f, 1, 2), ("matches", 2f, 1, 1), ("cookpot", 0.6f, 1, 1), ("silver_spoon", 0.3f, 1, 1), ("samovar", 0.15f, 1, 1) },
        ["hunting"] = new[] { ("ammo_762x54r", 3f, 4, 12), ("ammo_12_buck", 3f, 3, 10), ("ammo_12_slug", 2f, 2, 6), ("ammo_22lr", 2.5f, 10, 40), ("ammo_308", 1f, 3, 8), ("arrow", 1f, 2, 6), ("knife", 0.8f, 1, 1), ("caller_deer", 0.6f, 1, 1), ("caller_predator", 0.4f, 1, 1), ("snare", 1.5f, 1, 3), ("binoculars", 0.4f, 1, 1), ("scent_cover", 1f, 1, 2), ("hood_camo", 0.4f, 1, 1), ("gun_kit", 0.6f, 1, 1), ("fur_hare", 1f, 1, 2), ("toz17", 0.15f, 1, 1), ("izh43", 0.12f, 1, 1) },
        ["military"] = new[] { ("ammo_762x39", 3f, 10, 30), ("ammo_762x54r", 2.5f, 10, 25), ("ammo_9x18", 2f, 8, 24), ("canned_meat", 2f, 1, 4), ("helmet_old", 0.6f, 1, 1), ("boots_army", 0.5f, 1, 1), ("medkit", 0.6f, 1, 1), ("bandage", 2f, 2, 4), ("ammo_flare", 1f, 1, 3), ("flaregun", 0.3f, 1, 1), ("makarov", 0.3f, 1, 1), ("sks", 0.15f, 1, 1), ("ak", 0.06f, 1, 1), ("vest_plate", 0.08f, 1, 1), ("radio", 0.3f, 1, 1), ("electronics", 1f, 1, 2), ("medal", 0.6f, 1, 1), ("petrol", 0.6f, 1, 1) },
        ["industrial"] = new[] { ("scrap_metal", 4f, 1, 4), ("mech_parts", 2.5f, 1, 2), ("copper_wire", 2f, 1, 3), ("tools_old", 1.2f, 1, 1), ("nails", 2f, 1, 3), ("spark_plugs", 1f, 1, 2), ("car_battery", 0.4f, 1, 1), ("kerosene", 1f, 1, 2), ("petrol", 1f, 1, 1), ("toolbox", 0.2f, 1, 1), ("gloves_work", 1f, 1, 1), ("jacket_canvas", 0.4f, 1, 1), ("batteries", 1f, 1, 4), ("rope", 1f, 1, 2), ("planks", 1.5f, 1, 2) },
        ["medical"] = new[] { ("bandage", 4f, 2, 5), ("antiseptic", 3f, 1, 2), ("painkillers", 3f, 1, 3), ("antibiotics", 1.5f, 1, 2), ("splint", 1f, 1, 1), ("medkit", 0.6f, 1, 1) },
        ["bandit"] = new[] { ("ammo_762x39", 3f, 6, 20), ("ammo_12_buck", 2f, 4, 10), ("ammo_9x18", 2f, 6, 16), ("vodka", 2f, 1, 2), ("canned_meat", 2f, 1, 3), ("cognac", 0.5f, 1, 1), ("gold_ring", 0.5f, 1, 1), ("watch_old", 0.6f, 1, 1), ("coins_old", 0.6f, 1, 1), ("medkit", 0.3f, 1, 1), ("cache_map", 0.6f, 1, 1), ("sawnoff", 0.1f, 1, 1), ("makarov", 0.15f, 1, 1), ("electronics", 0.8f, 1, 2), ("fur_fox", 0.5f, 1, 1), ("icon", 0.15f, 1, 1) },
        ["cache"] = new[] { ("ammo_762x54r", 2f, 10, 20), ("ammo_308", 1.5f, 6, 12), ("canned_meat", 2f, 2, 4), ("medkit", 1f, 1, 1), ("gold_ring", 0.8f, 1, 2), ("coins_old", 1f, 1, 2), ("cognac", 1f, 1, 1), ("watch_old", 1f, 1, 1), ("icon", 0.3f, 1, 1), ("binoculars", 0.4f, 1, 1), ("mittens_fur", 0.5f, 1, 1), ("powder", 1f, 1, 2), ("primers", 1f, 20, 40), ("mosin", 0.2f, 1, 1), ("bigbore", 0.12f, 1, 1) },
        ["office"] = new[] { ("electronics", 1f, 1, 1), ("batteries", 2f, 1, 4), ("coffee", 2f, 1, 2), ("tea", 2f, 1, 2), ("medal", 0.6f, 1, 1), ("vinyl", 0.6f, 1, 1), ("camera_zenit", 0.2f, 1, 1), ("map_territory", 0.4f, 1, 1), ("chocolate", 1f, 1, 2), ("copper_wire", 1f, 1, 1) },
        ["rail"] = new[] { ("scrap_metal", 3f, 1, 3), ("mech_parts", 2f, 1, 2), ("coal", 0f, 0, 0), ("canned_meat", 1.5f, 1, 2), ("vodka", 1f, 1, 1), ("kerosene", 1.5f, 1, 2), ("lantern", 0.5f, 1, 1), ("gloves_work", 1f, 1, 1), ("telogreika", 0.3f, 1, 1), ("tools_old", 1f, 1, 1), ("samovar", 0.2f, 1, 1) },
        ["fishing"] = new[] { ("bait_worms", 3f, 5, 15), ("lure_spinner", 2f, 1, 2), ("lure_fly", 2f, 2, 6), ("rod_basic", 0.4f, 1, 1), ("boots_rubber", 0.5f, 1, 1), ("fish_smoked", 1.5f, 1, 2), ("rope", 1f, 1, 1), ("vodka", 1f, 1, 1), ("kerosene", 1f, 1, 1), ("ice_auger", 0.15f, 1, 1) },
        ["valuables"] = new[] { ("watch_old", 2f, 1, 1), ("gold_ring", 1.5f, 1, 1), ("coins_old", 2f, 1, 3), ("silver_spoon", 2f, 1, 3), ("icon", 0.8f, 1, 1), ("medal", 1.5f, 1, 2), ("vinyl", 1f, 1, 2), ("camera_zenit", 0.5f, 1, 1), ("cognac", 1f, 1, 1) },
        ["research"] = new[] { ("electronics", 3f, 1, 3), ("batteries", 2f, 2, 6), ("medkit", 0.8f, 1, 1), ("antibiotics", 1f, 1, 2), ("parka", 0.3f, 1, 1), ("valenki", 0.4f, 1, 1), ("radio", 0.5f, 1, 1), ("rangefinder", 0.15f, 1, 1), ("chocolate", 2f, 1, 3), ("coffee", 2f, 1, 3), ("camera", 0.3f, 1, 1) },
        ["mine"] = new[] { ("scrap_metal", 3f, 1, 3), ("tools_old", 1.5f, 1, 1), ("kerosene", 2f, 1, 2), ("lantern", 1f, 1, 1), ("rope", 1.5f, 1, 2), ("mech_parts", 1.5f, 1, 2), ("copper_wire", 1.5f, 1, 2), ("powder", 0.6f, 1, 1), ("helmet_old", 0.3f, 1, 1), ("gold_ring", 0.1f, 1, 1) },
    };

    public static List<ItemStack> Roll(string table, uint seed, float richness = 1f)
    {
        var r = new Rng(seed);
        var list = new List<ItemStack>();
        if (!Tables.TryGetValue(table ?? "", out var t)) t = Tables["cabin"];
        int picks = r.Range(1, 4) + (r.Chance(0.3f * richness) ? 1 : 0);
        if (r.Chance(0.12f)) picks = 0; // some cupboards are just empty
        var weighted = new List<((string, int, int), float)>();
        foreach (var (id, w, min, max) in t) if (w > 0 && Db.Item(id) != null) weighted.Add(((id, min, max), w));
        for (int i = 0; i < picks && weighted.Count > 0; i++)
        {
            var (id, min, max) = r.Weighted(weighted);
            var d = Db.Item(id);
            var s = new ItemStack(id, r.Range(min, max + 1)) { Cond = d.Cat is "weapon" or "clothing" or "tool" ? r.Range(0.35f, 0.95f) : 1f, Made = G.State.Minutes - r.Range(0, 1440 * 2) };
            if (d.Spoil > 0 && d.Spoil < 20) s.Cond = r.Range(0.4f, 0.9f);
            if (d.Weapon != null) { s.Ammo = 0; s.AmmoType = d.Weapon.Ammo.Length > 0 ? d.Weapon.Ammo[0] : null; }
            Inv.AddTo(list, s);
        }
        return list;
    }

    /// <summary>Get the live contents of a container, restocking it if it's been a while.</summary>
    public static List<ItemStack> Open(string id, string table)
    {
        var st = G.State;
        bool known = st.Containers.TryGetValue(id, out var list);
        bool restock = !known || st.Looted.TryGetValue(id, out var t) && st.Minutes - t > RestockMinutes && list.Count == 0;
        if (restock)
        {
            uint seed = Hash.Str(id) ^ (uint)(st.Minutes / RestockMinutes);
            list = Roll(table, seed);
            st.Containers[id] = list;
            st.Looted[id] = st.Minutes;
        }
        return list;
    }
}

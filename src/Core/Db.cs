using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace NF;

public class ItemDef
{
    public string Id, Name, Cat, Desc; public float Weight; public int Value, Stack = 1;
    public float Food, Water, Warm, Energy, Spoil; public bool Raw, Variable, Booze, Cure;
    public string CookTo, SmokeTo;
    public string Slot; public float Warmth, Camo, Armor, Noise, Carry;
    public string Tool; public float Wear, Power; public int Uses; public string Calls;
    public float Heal; public bool StopBleed; public float CureAmt;
    public float Burn; public string Bait;
    public WeaponDef Weapon => Db.Weapons.TryGetValue(Id, out var w) ? w : null;
}
public class WeaponDef
{
    public string Id, Name, Model, Kind, Action, Desc; public string[] Ammo; public int Mag, Hands = 2;
    public float Damage, Velocity, Spread, Recoil, Rpm, Reload, Weight, Zoom = 1, Noise; public int Value;
    public bool IsBow => Kind == "bow"; public bool IsMelee => Kind == "melee";
}
public class AmmoDef { public float Energy; public int Class; public int Pellets = 1; public float Spread; public bool Flare; }
public class AnimalDef
{
    public string Id, Name, Model, Role, Temper, Meat, Hide, Trophy, Active, Habitat, Track, Legend;
    public int Class, GroupMin, GroupMax; public float Hp, Walk, Run, Sight, Hear, Smell, WMin, WMax, MeatPct, Attack, Pace = 1;
    public string[] Prey; public bool Swim, Fly;
}
public class FishDef { public string Id, Name, Item, Water, Hours; public float WMin, WMax, Fight; public string[] Baits; public bool Rare; }

/// <summary>Static game data loaded from res://data/*.json.</summary>
public static class Db
{
    public static Dictionary<string, ItemDef> Items = new();
    public static Dictionary<string, WeaponDef> Weapons = new();
    public static Dictionary<string, AmmoDef> Ammo = new();
    public static Dictionary<string, AnimalDef> Animals = new();
    public static Dictionary<string, FishDef> Fish = new();
    static bool _loaded;

    static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    static T Load<T>(string path)
    {
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
        if (f == null) { GD.PushError($"[Db] missing {path}"); return default; }
        return JsonSerializer.Deserialize<T>(f.GetAsText(), Opt);
    }

    public static void Load()
    {
        if (_loaded) return; _loaded = true;
        foreach (var i in Load<List<ItemDef>>("res://data/items.json")) Items[i.Id] = i;
        foreach (var w in Load<List<WeaponDef>>("res://data/weapons.json")) Weapons[w.Id] = w;
        Ammo = Load<Dictionary<string, AmmoDef>>("res://data/ammo.json");
        foreach (var a in Load<List<AnimalDef>>("res://data/animals.json")) Animals[a.Id] = a;
        foreach (var f in Load<List<FishDef>>("res://data/fish.json")) Fish[f.Id] = f;
        // weapons are also items
        foreach (var w in Weapons.Values)
        {
            if (w.IsMelee) continue;
            Items[w.Id] = new ItemDef { Id = w.Id, Name = w.Name, Cat = "weapon", Desc = w.Desc, Weight = w.Weight, Value = w.Value, Stack = 1 };
        }
        // the items json uses "Cure" both as bool (hides) and float (medical): normalise
        GD.Print($"[Db] {Items.Count} items, {Weapons.Count} weapons, {Animals.Count} animals, {Fish.Count} fish");
    }

    public static ItemDef Item(string id) => id != null && Items.TryGetValue(id, out var d) ? d : null;
    public static string Name(string id) => Item(id)?.Name ?? id;
}

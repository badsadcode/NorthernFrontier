using System;
using System.Collections.Generic;

namespace NF;

/// <summary>One item (or stack) in an inventory or container.</summary>
public class ItemStack
{
    public string Id;
    public int Count = 1;
    public float Cond = 1f;          // 0..1 condition (wear, freshness for food)
    public int Ammo;                 // loaded rounds for weapons
    public string AmmoType;          // loaded ammo id for weapons
    public float Weight;             // for variable items (meat cuts, fish): kg per unit (0 = item default)
    public string Note;              // trophy details, letter id, map reveal, etc.
    public double Made;              // game minute created (spoilage)
    public List<string> Mods;        // weapon attachments
    public ItemStack() { }
    public ItemStack(string id, int count = 1) { Id = id; Count = count; }
    public ItemStack Clone() { var s = (ItemStack)MemberwiseClone(); if (Mods != null) s.Mods = new List<string>(Mods); return s; }
}

public class CarcassState
{
    public string Id, Species; public float Weight, X, Y, Z, Yaw; public float MeatLeft; public bool HideTaken, TrophyTaken; public int FatLeft;
    public double Died; public bool Legendary; public float Score; public string Name; public bool Player = true;
}

public class TrapState { public string Id, Kind; public float X, Y, Z; public double Placed, Checked; public string Caught; }

public class MapPin { public float X, Z; public string Kind = "note", Text = ""; public int Day; }

public class CampState
{
    public string Id; public float X, Y, Z, Yaw;
    public bool Tent, Fire, Stove, Lantern, Storage, Bedroll;
    public double FireUntil;          // game minute the campfire burns out
    public List<ItemStack> Items = new();
    public string Name = "Camp";
}

public class PropertyState
{
    public string Id;                 // property id from data
    public bool Owned;
    public int Repair;                // 0..3 restoration stage for derelict cabins
    public HashSet<string> Upgrades = new();
    public List<ItemStack> Storage = new();
    public List<string> Trophies = new();   // trophy record ids on display
    public List<string> Exhibits = new();   // collectibles on display
    public double FireUntil;
}

public class ContractState
{
    public string Id; public string Type; public string Title; public string Desc;
    public int Giver;                 // settlement id
    public string Faction;
    public int Reward; public float Rep;
    public string TargetItem; public int TargetCount; public float MinWeight; public string Species;
    public int TargetSettlement = -1; public int TargetPoi = -1;
    public float TX, TZ;              // target location
    public int Progress;
    public double Deadline;           // game minute
    public bool Accepted, Done, Failed;
    public string Npc;                // spawned target npc id
    public List<int> Pois;            // survey lists
}

public class TrophyRecord
{
    public string Id; public string Species; public float Weight; public float Score; public string Medal;
    public double When; public string Where; public bool Legendary;
}

public class MerchantState
{
    public string Id; public List<ItemStack> Stock = new(); public double Restocked; public int Money;
}

public class VehicleState
{
    public string Id; public string Type; public float X, Y, Z, Yaw; public float Fuel = 0.6f, Cond = 0.7f; public bool Owned;
    public List<ItemStack> Storage = new();
}

public class DogState
{
    public bool Adopted; public string Name = "Laika"; public int Mode; // 0 follow, 1 stay, 2 at home
    public float X, Y, Z; public float Health = 1f; public float Loyalty = 0.5f;
}

public class JournalEntry { public double When; public string Text; public string Kind; }

public class WeatherState
{
    public int Kind, Next; public float Blend = 1f; public double Until; public float SnowAccum; public float Wet;
}

public class PlayerState
{
    public float X, Y, Z, Yaw;
    public float Health = 100, Hunger = 85, Thirst = 85, Energy = 90, Warmth = 80;
    public float Bleeding, Injury; // injury slows and drains health until treated
    public int Money = 1200;
    public Dictionary<string, float> Skills = new();
    public Dictionary<string, ItemStack> Equip = new();   // slot -> item
    public List<ItemStack> Inv = new();
    public string ActiveSlot = "";                        // weapon slot in hand
    public float Distance;                                // km walked
}

public class GameState
{
    public int Version = 1;
    public string SlotName = "";
    public string CharName = "Hunter";
    public string Body = "";                 // character glb
    public string Background = "hunter";
    public DateTime Saved;
    public double PlaySeconds;

    // difficulty: 0 relaxed, 1 normal, 2 harsh
    public int DiffSurvival = 1, DiffHostiles = 1, DiffAnimals = 1;
    public int SeasonDays = 7;

    public double Minutes = 7 * 60 + 30;     // game time since day 1 00:00 (starts in summer)
    public WeatherState Weather = new();
    public PlayerState P = new();

    public Dictionary<string, List<ItemStack>> Containers = new();
    public Dictionary<string, double> Looted = new();      // container id -> game minute looted
    public HashSet<int> Discovered = new();                // POI ids visited
    public HashSet<int> Known = new();                     // POI ids marked on the map (maps, rumours)
    public HashSet<int> VisitedTowns = new();
    public List<CampState> Camps = new();
    public List<TrapState> Traps = new();
    public List<string> Stands = new();                    // "x,y,z,yaw" of placed tree stands
    public Dictionary<string, PropertyState> Props = new();
    public string HomeId = "";
    public List<ContractState> Contracts = new();
    public Dictionary<int, double> BoardRefresh = new();
    public int ContractsDone;
    public Dictionary<string, float> Rep = new();
    public Dictionary<string, MerchantState> Merchants = new();
    public List<TrophyRecord> Trophies = new();
    public Dictionary<string, int> Kills = new();
    public Dictionary<string, int> Catches = new();
    public Dictionary<long, float> HuntPressure = new();   // wildlife cell -> pressure (decays)
    public HashSet<string> Legends = new();                // legendary animals taken
    public List<JournalEntry> Journal = new();
    public HashSet<string> Lore = new();                   // documents read
    public Dictionary<string, int> Mystery = new();        // mystery id -> stage
    public HashSet<string> Flags = new();
    public HashSet<string> DeadNpcs = new();
    public Dictionary<string, double> Cooldowns = new();
    public DogState Dog = new();
    public List<CarcassState> Carcasses = new();
    public List<VehicleState> Vehicles = new();
    public Dictionary<string, int> Stats = new();
    public HashSet<int> Photos = new();
    public List<MapPin> Pins = new();
    public byte[] Explored = new byte[128 * 128 / 8];      // fog of war: 128 m cells you've seen
    public List<float> Trail = new();                      // breadcrumbs: x, z, day (triplets)
    public Dictionary<string, float> Friends = new();      // regular id -> friendship
    public Dictionary<string, int> Story = new();          // regular id -> story stage
    public Dictionary<string, double> LastTalk = new();    // regular id -> game minute                    // POIs / species photographed (hashes)

    public int Day => (int)(Minutes / 1440) + 1;
    public float HourF => (float)(Minutes % 1440 / 60.0);

    public void Log(string text, string kind = "note")
    {
        Journal.Add(new JournalEntry { When = Minutes, Text = text, Kind = kind });
        if (Journal.Count > 400) Journal.RemoveAt(0);
    }
    public void Stat(string k, int add = 1) { Stats.TryGetValue(k, out int v); Stats[k] = v + add; }
    public float RepOf(string f) => Rep.TryGetValue(f, out var v) ? v : 0;
    public void AddRep(string f, float d) { Rep[f] = Math.Clamp(RepOf(f) + d, -100, 100); }
}

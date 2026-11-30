using System;
using System.Collections.Generic;

namespace NF;

public enum RegionId { SouthernTaiga, WhitewaterValley, LakeSeverny, IronRidge, NorthernTundra, ForgottenDistrict, BlackPine, EasternHighlands }

/// <summary>Static description of a region: terrain character, vegetation, wildlife and danger.</summary>
public class RegionInfo
{
    public RegionId Id; public string Name; public string Blurb;
    public float Base, Hills, Mountains, Rough;
    public float TreeDensity;           // 0..1
    public float Spruce, Pine, Birch, Larch, Dead; // species weights
    public float BushDensity, GrassDensity;
    public float Cold;                  // extra cold, °C
    public float Bandits;               // 0..1
    public float Wildlife;              // density multiplier
    public string[] Animals;            // species ids with weights encoded "id:w"

    public static readonly RegionInfo[] All =
    {
        new() { Id = RegionId.SouthernTaiga, Name = "Southern Taiga", Blurb = "Dense conifer forest, logging roads and hunting cabins.", Base = 70, Hills = 38, Mountains = 30, Rough = 0.5f,
            TreeDensity = 0.85f, Spruce = 5, Pine = 3, Birch = 2, Larch = 0.5f, Dead = 0.3f, BushDensity = 0.7f, GrassDensity = 0.7f, Cold = 0, Bandits = 0.1f, Wildlife = 1.1f,
            Animals = new[] { "roedeer:5", "reddeer:3", "moose:2", "boar:3", "hare:5", "fox:2", "wolf:1", "bear:1", "grouse:4", "capercaillie:1" } },
        new() { Id = RegionId.WhitewaterValley, Name = "Whitewater Valley", Blurb = "Rivers, fishing villages, wetlands and wooden bridges.", Base = 40, Hills = 28, Mountains = 70, Rough = 0.4f,
            TreeDensity = 0.55f, Spruce = 3, Pine = 1, Birch = 4, Larch = 1, Dead = 0.4f, BushDensity = 0.9f, GrassDensity = 1f, Cold = 0, Bandits = 0.05f, Wildlife = 1f,
            Animals = new[] { "beaver:4", "duck:6", "goose:3", "moose:3", "roedeer:3", "fox:2", "hare:3", "bear:1" } },
        new() { Id = RegionId.LakeSeverny, Name = "Lake Severny", Blurb = "A great cold lake ringed by forests and settlements.", Base = 48, Hills = 22, Mountains = 18, Rough = 0.35f,
            TreeDensity = 0.6f, Spruce = 4, Pine = 4, Birch = 3, Larch = 1, Dead = 0.2f, BushDensity = 0.6f, GrassDensity = 0.8f, Cold = 0.5f, Bandits = 0.08f, Wildlife = 1f,
            Animals = new[] { "duck:5", "goose:5", "reddeer:3", "moose:2", "beaver:2", "fox:2", "hare:3", "wolf:1", "grouse:2" } },
        new() { Id = RegionId.IronRidge, Name = "Iron Ridge", Blurb = "Mountains, abandoned mines and rocky slopes.", Base = 170, Hills = 50, Mountains = 430, Rough = 1f,
            TreeDensity = 0.35f, Spruce = 3, Pine = 3, Birch = 0.5f, Larch = 3, Dead = 1f, BushDensity = 0.35f, GrassDensity = 0.4f, Cold = 3, Bandits = 0.25f, Wildlife = 0.8f,
            Animals = new[] { "bear:2", "wolf:2", "lynx:2", "reindeer:2", "roedeer:1", "hare:3", "capercaillie:2" } },
        new() { Id = RegionId.NorthernTundra, Name = "Northern Tundra", Blurb = "Open plains, permafrost, sparse trees and severe weather.", Base = 90, Hills = 20, Mountains = 28, Rough = 0.3f,
            TreeDensity = 0.08f, Spruce = 1, Pine = 0, Birch = 1, Larch = 4, Dead = 2, BushDensity = 0.5f, GrassDensity = 0.9f, Cold = 8, Bandits = 0.05f, Wildlife = 0.9f,
            Animals = new[] { "reindeer:8", "wolf:3", "fox:3", "hare:4", "goose:3", "bear:0.5" } },
        new() { Id = RegionId.ForgottenDistrict, Name = "Forgotten District", Blurb = "Abandoned Soviet towns and rusting industry.", Base = 78, Hills = 16, Mountains = 12, Rough = 0.25f,
            TreeDensity = 0.3f, Spruce = 2, Pine = 1, Birch = 5, Larch = 1, Dead = 1f, BushDensity = 0.8f, GrassDensity = 1f, Cold = 2, Bandits = 0.55f, Wildlife = 0.6f,
            Animals = new[] { "wolf:3", "fox:3", "boar:2", "hare:3", "roedeer:2" } },
        new() { Id = RegionId.BlackPine, Name = "Black Pine Territory", Blurb = "Remote dark forests where the Jackals roam.", Base = 100, Hills = 62, Mountains = 95, Rough = 0.7f,
            TreeDensity = 0.95f, Spruce = 2, Pine = 6, Birch = 0.6f, Larch = 1, Dead = 0.6f, BushDensity = 0.6f, GrassDensity = 0.5f, Cold = 0.5f, Bandits = 0.8f, Wildlife = 1f,
            Animals = new[] { "boar:4", "bear:2", "wolf:2", "lynx:1", "reddeer:3", "roedeer:2", "grouse:3", "capercaillie:2" } },
        new() { Id = RegionId.EasternHighlands, Name = "Eastern Highlands", Blurb = "Mountain passes, lonely weather stations and high valleys.", Base = 240, Hills = 70, Mountains = 470, Rough = 0.9f,
            TreeDensity = 0.3f, Spruce = 2, Pine = 1, Birch = 1, Larch = 4, Dead = 1f, BushDensity = 0.3f, GrassDensity = 0.6f, Cold = 5, Bandits = 0.2f, Wildlife = 0.85f,
            Animals = new[] { "reindeer:4", "moose:2", "bear:2", "wolf:2", "lynx:2", "hare:3", "capercaillie:2" } },
    };
    public static RegionInfo Get(RegionId id) => All[(int)id];
}

public enum SettlementKind { HuntingVillage, FishingVillage, LakeTown, MiningSettlement, TradingPost, HighlandVillage, LoggingCamp, RailwayTown }

public class Settlement
{
    public int Id; public string Name; public SettlementKind Kind; public RegionId Region;
    public float X, Z, Y; public float Radius; public float Rot;
    public string Faction; public string Blurb;
    public List<string> Services = new();
    public int Population;
}

public enum PoiKind
{
    HuntingCabin, AbandonedVillage, LoggingCamp, ObservationTower, RailwayStation, RailwayTunnel, AbandonedTrain, Mine,
    MilitaryBase, Bunker, WeatherStation, RadioTower, FirewatchTower, Factory, FuelDepot, FishingHut, TrapperCamp, Cave,
    MountainShelter, BanditHideout, HuntingStand, SupplyCache, WreckedVehicle, ResearchStation, Cemetery, Homestead, Ruin, Landmark
}

public class Poi
{
    public int Id; public PoiKind Kind; public string Name;
    public float X, Z, Y, Rot; public uint Seed; public RegionId Region;
    public float Radius = 25; public bool Landmark; public bool Bandits; public bool Hidden; // hidden: not on map until revealed
    public string Note; // lore hook
}

public class Lake { public string Name; public float X, Z, Rx, Rz, Ang, Level; public uint Seed; public bool Main; }

public class River
{
    public string Name; public List<(float x, float z, float level, float width)> Pts = new();
    public float W0, W1;
}

public enum RoadKind { Road, Track, Rail }
public class Road
{
    public RoadKind Kind; public float Width;
    public List<(float x, float y, float z)> Pts = new();
    public List<bool> Bridge = new(); // per point: deck over water
    public int A = -1, B = -1; // settlement ids (or -1)
}

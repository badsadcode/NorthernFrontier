using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Repeatable contracts posted on settlement boards. Each is assembled from a type, a place, an animal or item,
/// a person and a reason, so the same type rarely reads the same twice. All optional.
/// </summary>
public static class Contracts
{
    public static readonly string[] Types = { "forage", "meat", "trophy", "predator", "missing", "courier", "medical", "salvage", "bounty", "escort", "fishing", "survey", "radio", "supply", "photo", "rescue", "clearing" };
    static Rng R(string salt) => new((uint)(G.State.Minutes * 31) ^ Hash.Str(salt));
    static int _serial;

    public static void DailyRefresh()
    {
        var st = G.State;
        st.Contracts.RemoveAll(c => !c.Accepted && st.Minutes - c.Deadline > 0);
        foreach (var c in st.Contracts.Where(c => c.Accepted && !c.Done && !c.Failed && c.Deadline < st.Minutes))
        {
            c.Failed = true; st.AddRep(c.Faction, -3); GameWorld.I?.Notify($"Contract expired: {c.Title}", true); st.Log($"Failed contract: {c.Title}.", "contract");
        }
        st.Contracts.RemoveAll(c => (c.Done || c.Failed) && st.Minutes - c.Deadline > 3 * 1440);
    }

    public static List<ContractState> BoardFor(int sid)
    {
        var st = G.State;
        if (!st.BoardRefresh.TryGetValue(sid, out var t) || st.Minutes - t > 2.5 * 1440)
        {
            st.Contracts.RemoveAll(c => c.Giver == sid && !c.Accepted);
            var r = R("board" + sid);
            int n = r.Range(3, 6);
            for (int i = 0; i < n; i++) { var c = Make(sid, r); if (c != null) st.Contracts.Add(c); }
            st.BoardRefresh[sid] = st.Minutes;
        }
        return st.Contracts.Where(c => c.Giver == sid && !c.Done && !c.Failed || c.Accepted && !c.Done && !c.Failed && (c.TargetSettlement == sid || c.Giver == sid)).Distinct().ToList();
    }

    static ContractState Make(int sid, Rng r)
    {
        var w = G.World; var town = w.Settlements[sid]; var st = G.State;
        var types = new List<(string, float)> { ("meat", 3), ("trophy", 1.5f), ("predator", 2), ("missing", 1), ("courier", 2), ("medical", 1.2f), ("salvage", 1.2f), ("bounty", 1.2f), ("escort", 0.8f), ("fishing", 2), ("survey", 1.2f), ("radio", 0.8f), ("supply", 1), ("photo", 1), ("rescue", 0.8f), ("clearing", 0.9f), ("forage", 1.2f) };
        if (town.Kind is SettlementKind.FishingVillage or SettlementKind.LakeTown) types.Add(("fishing", 3));
        if (town.Kind is SettlementKind.HuntingVillage or SettlementKind.TradingPost) { types.Add(("meat", 2)); types.Add(("trophy", 2)); types.Add(("predator", 1.5f)); }
        string type = r.Weighted(types);
        var c = new ContractState { Id = $"k{(long)st.Minutes}_{_serial++}", Type = type, Giver = sid, Faction = town.Faction, Deadline = st.Minutes + r.Range(2, 5) * 1440, Rep = 3 };
        string who = Factions.Name(r);
        var near = w.Pois.Where(p => { float d = new Vector2(p.X - town.X, p.Z - town.Z).Length(); return d > 900 && d < 4500; }).ToList();
        var others = w.Settlements.Where(s => s.Id != sid).ToList();
        int hunt = Skills.Level("hunting");
        switch (type)
        {
            case "meat":
                {
                    var meats = new[] { ("meat_venison", "venison", "deer"), ("meat_moose", "moose meat", "moose"), ("meat_boar", "boar meat", "boar"), ("meat_reindeer", "reindeer meat", "reindeer"), ("meat_fowl", "duck or goose", "fowl") };
                    var (id, name, an) = r.Pick(meats);
                    int kg = r.Range(6, 22) * (an == "moose" ? 2 : 1); if (an == "fowl") kg = r.Range(3, 7);
                    string why = r.Pick(new[] { $"{who}'s daughter is getting married and the whole village is invited", "the school kitchen is running low before winter", "the logging crew eats more than a bear", $"{who} broke a leg and can't hunt this season", "the smokehouse has room and the winter is long" });
                    c.Title = $"Meat delivery: {kg} kg of {name}"; c.Desc = $"Bring {kg} kg of fresh {name} to {town.Name} — {why}."; c.TargetItem = id; c.TargetCount = kg;
                    c.Reward = (int)(Db.Item(id).Value * kg * 1.6f); c.Faction = town.Faction;
                    break;
                }
            case "trophy":
                {
                    var sp = r.Pick(new[] { "reddeer", "moose", "roedeer", "boar", "reindeer", "bear" });
                    var def = Db.Animals[sp]; float min = hunt > 4 && r.Chance(0.5f) ? 75 : 55;
                    c.Title = $"Trophy hunt: {def.Name}"; c.Species = sp; c.MinWeight = min; c.TargetItem = def.Trophy; c.TargetCount = 1;
                    c.Desc = $"A collector in {r.Pick(others).Name} wants a {def.Name.ToLower()} trophy scoring at least {min} ({Wildlife.Medal(min)}). Bring the {Db.Name(def.Trophy).ToLower()} — fresh, from your own hunt.";
                    c.Reward = (int)(Db.Item(def.Trophy).Value * (min > 70 ? 3.5f : 2.2f)); c.Faction = "hunters"; c.Rep = 5;
                    break;
                }
            case "predator":
                {
                    var sp = r.Pick(new[] { "wolf", "wolf", "bear", "lynx", "fox" });
                    var def = Db.Animals[sp]; int n = sp == "wolf" ? r.Range(2, 5) : sp == "fox" ? r.Range(2, 4) : 1;
                    string why = sp switch { "wolf" => "Wolves have been taking reindeer and a dog went missing last week", "bear" => "A bear keeps breaking into the smokehouses", "lynx" => "A lynx is killing the chickens", _ => "Foxes are in the henhouses again" };
                    c.Title = $"Predator control: {n} {(n > 1 ? def.Name.ToLower() + (sp == "wolf" ? "es" : "s") : def.Name.ToLower())}"; c.Species = sp; c.TargetCount = n;
                    if (sp == "wolf") c.Title = $"Predator control: {n} wolves";
                    c.Desc = $"{why}. Take {n} {def.Name.ToLower()}{(n > 1 ? "s" : "")} anywhere in the territory and report back.";
                    c.Reward = (int)(n * def.Class * 1100 * (sp == "bear" ? 1.6f : 1)); c.Faction = "hunters"; c.Rep = 4;
                    break;
                }
            case "missing":
            case "rescue":
                {
                    if (near.Count == 0) return null;
                    var p = r.Pick(near);
                    float ang = r.Range(0, MathF.Tau);
                    c.TX = p.X + MathF.Cos(ang) * 140; c.TZ = p.Z + MathF.Sin(ang) * 140; c.TargetCount = 1;
                    if (type == "missing")
                    {
                        c.Title = $"Missing hunter near {p.Name}"; c.Desc = $"{who} went hunting near {p.Name} three days ago and hasn't come back. His wife is beside herself. Find him. The area is marked on your map.";
                        c.Reward = r.Range(2500, 4500); c.Faction = "hunters";
                    }
                    else
                    {
                        c.Title = $"Search and rescue: stranded traveller"; c.Desc = $"A radio call: a traveller is stuck near {p.Name}, hurt and out of supplies. Take bandages or medicine and get them on their feet.";
                        c.Reward = r.Range(2000, 3500); c.Faction = "coop";
                    }
                    c.Npc = Factions.Name(r);
                    break;
                }
            case "courier":
            case "medical":
                {
                    var dest = type == "medical" ? others.OrderByDescending(s => s.Kind is SettlementKind.TradingPost or SettlementKind.HighlandVillage ? 1 : 0).ThenBy(_ => r.F()).First() : r.Pick(others);
                    float km = new Vector2(dest.X - town.X, dest.Z - town.Z).Length() / 1000;
                    c.TargetSettlement = dest.Id; c.TX = dest.X; c.TZ = dest.Z; c.TargetItem = type == "medical" ? "medicine_crate" : "package"; c.TargetCount = 1;
                    c.Title = type == "medical" ? $"Medical delivery to {dest.Name}" : $"Courier: parcel to {dest.Name}";
                    c.Desc = type == "medical" ? $"{dest.Name}'s doctor is out of insulin and antibiotics. Carry this crate there quickly. ({km:0.0} km)" : $"{r.Pick(new[] { "Letters and a birthday parcel", "Spare parts in an oily box", "Cooperative paperwork", "Something heavy that clinks" })} for {Factions.Name(r)} in {dest.Name}. ({km:0.0} km)";
                    c.Reward = (int)(400 + km * (type == "medical" ? 380 : 230)); c.Deadline = st.Minutes + (type == "medical" ? 1.5 : 3) * 1440;
                    break;
                }
            case "salvage":
            case "supply":
                {
                    var cand = w.Pois.Where(p => (type == "salvage" ? p.Kind is PoiKind.Factory or PoiKind.Mine or PoiKind.MilitaryBase or PoiKind.FuelDepot or PoiKind.RailwayStation or PoiKind.ResearchStation : p.Kind is PoiKind.WreckedVehicle or PoiKind.BanditHideout or PoiKind.AbandonedTrain) && new Vector2(p.X - town.X, p.Z - town.Z).Length() < 6000).ToList();
                    if (cand.Count == 0) return null;
                    var p = r.Pick(cand);
                    c.TargetPoi = p.Id; c.TX = p.X; c.TZ = p.Z; c.TargetItem = type == "salvage" ? "salvage_crate" : "cargo_box"; c.TargetCount = 1;
                    c.Title = type == "salvage" ? $"Salvage: {p.Name}" : $"Recover stolen cargo"; c.Faction = type == "salvage" ? "timber" : "traders";
                    c.Desc = type == "salvage" ? $"The Company wants a crate of equipment recovered from {p.Name}. Don't ask what's in it." : $"A trader's cargo went missing on the road. Last seen at {p.Name}. Bring it back.";
                    c.Reward = r.Range(2200, 4200); st.Known.Add(p.Id);
                    break;
                }
            case "bounty":
                {
                    var hide = w.Pois.Where(p => p.Kind == PoiKind.BanditHideout || p.Bandits).OrderBy(p => new Vector2(p.X - town.X, p.Z - town.Z).Length()).Skip(r.Int(3)).FirstOrDefault();
                    float ang = r.Range(0, MathF.Tau);
                    if (hide == null) return null;
                    c.TX = hide.X + MathF.Cos(ang) * 250; c.TZ = hide.Z + MathF.Sin(ang) * 250; c.TargetCount = 1;
                    c.Npc = Factions.Name(r, true);
                    c.Title = $"Bounty: {c.Npc}"; c.Faction = "militia"; c.Rep = 6;
                    c.Desc = $"{c.Npc} robbed two traders on the {town.Name} road and shot a militiaman. Last seen with his gang near {hide.Name}. Dead or alive — the militia isn't fussy.";
                    c.Reward = r.Range(5000, 9000);
                    break;
                }
            case "escort":
                {
                    var dest = r.Pick(others.Where(s => w.Roads.Any(rd => rd.Kind == RoadKind.Road && (rd.A == sid && rd.B == s.Id || rd.B == sid && rd.A == s.Id))).DefaultIfEmpty(others[0]).ToList());
                    if (!w.Roads.Any(rd => rd.Kind == RoadKind.Road && (rd.A == sid && rd.B == dest.Id || rd.B == sid && rd.A == dest.Id))) return null;
                    c.TargetSettlement = dest.Id; c.TX = dest.X; c.TZ = dest.Z; c.TargetCount = 1; c.Npc = Factions.Name(r); c.Faction = "traders";
                    c.Title = $"Caravan escort to {dest.Name}"; c.Desc = $"{c.Npc}, a Free Trader, is walking a load of goods to {dest.Name} and doesn't trust the road. Walk with them and keep them alive.";
                    c.Reward = r.Range(3000, 5500);
                    break;
                }
            case "fishing":
                {
                    var f = r.Pick(Db.Fish.Values.Where(x => !x.Rare).ToList());
                    int kg = (int)MathF.Max(2, MathF.Round(f.WMax * r.Range(1.2f, 3f)));
                    c.Title = $"Fishing order: {kg} kg of {f.Name.ToLower()}"; c.TargetItem = f.Item; c.TargetCount = kg; c.Faction = "coop";
                    c.Desc = $"{r.Pick(new[] { "The tavern wants it for the weekend", "The smokehouse is empty", "Grandmother Zina's famous fish pie needs filling" })}. Bring {kg} kg of fresh {f.Name.ToLower()} ({(f.Water == "river" ? "rivers" : f.Water == "cold" ? "cold northern lakes" : "lakes")}).";
                    c.Reward = (int)(Db.Item(f.Item).Value * kg * 1.7f);
                    break;
                }
            case "survey":
                {
                    var pick = near.Where(p => !st.Discovered.Contains(p.Id)).OrderBy(_ => r.F()).Take(3).ToList();
                    if (pick.Count < 2) return null;
                    c.Pois = pick.Select(p => p.Id).ToList(); c.TargetCount = pick.Count; c.Faction = "coop";
                    foreach (var p in pick) st.Known.Add(p.Id);
                    c.Title = "Survey expedition"; c.Desc = $"The Cooperative is mapping what's left out there. Visit {string.Join(", ", pick.Select(p => p.Name))} and report what you find.";
                    c.Reward = 900 * pick.Count + r.Range(0, 800); var p0 = pick[0]; c.TX = p0.X; c.TZ = p0.Z;
                    break;
                }
            case "radio":
                {
                    var p = w.Pois.Where(x => x.Kind is PoiKind.RadioTower or PoiKind.WeatherStation).OrderBy(x => new Vector2(x.X - town.X, x.Z - town.Z).Length()).FirstOrDefault();
                    if (p == null) return null;
                    c.TargetPoi = p.Id; c.TX = p.X; c.TZ = p.Z; c.TargetItem = "radio_part"; c.TargetCount = 1; c.Faction = "coop"; st.Known.Add(p.Id);
                    c.Title = $"Radio repair: {p.Name}"; c.Desc = $"{town.Name} lost contact with the outside world when the transmitter at {p.Name} failed. Take this part there and fit it.";
                    c.Reward = r.Range(2500, 4000);
                    break;
                }
            case "photo":
                {
                    if (r.Chance(0.5f))
                    {
                        var sp = r.Pick(Db.Animals.Values.ToList());
                        c.Species = "animal:" + sp.Id; c.Title = $"Photograph a {sp.Name.ToLower()}"; c.Desc = $"A naturalist writing a book about northern wildlife wants a good photograph of a living {sp.Name.ToLower()}. Use a camera.";
                    }
                    else
                    {
                        var p = r.Pick(w.Pois.Where(x => x.Landmark).ToList());
                        c.Species = "poi:" + p.Id; c.TX = p.X; c.TZ = p.Z; st.Known.Add(p.Id); c.Title = $"Photograph {p.Name}"; c.Desc = $"The regional museum wants a photo of {p.Name} for an exhibition about the old territory. Any distance is fine, as long as it's in the picture.";
                    }
                    c.TargetCount = 1; c.Reward = r.Range(1200, 2400); c.Faction = "coop";
                    break;
                }
            case "forage":
                {
                    var (item, n, why) = r.Pick(new[] { ("porcini", r.Range(6, 14), "the tavern's famous mushroom pie"), ("cloudberries", r.Range(8, 16), "cloudberry jam for the winter fair"), ("pine_nuts", r.Range(5, 10), "the school's New Year presents"), ("herbs", r.Range(6, 12), "the doctor's winter remedies"), ("cranberries", r.Range(10, 20), "a barrel of mors for the festival"), ("blueberries", r.Range(10, 18), "Grandmother Zina's pies") });
                    c.Title = $"Forage order: {Db.Name(item).ToLower()} ×{n}"; c.TargetItem = item; c.TargetCount = n; c.Faction = "coop";
                    c.Desc = $"Wanted: {n} portions of {Db.Name(item).ToLower()} for {why}. They only grow in season — check your journal's foraging notes.";
                    c.Reward = (int)(Db.Item(item).Value * n * 1.8f) + 300; c.Deadline = st.Minutes + r.Range(3, 6) * 1440;
                    break;
                }
            case "clearing":
                {
                    var roads = w.Roads.Where(x => x.Kind == RoadKind.Road && (x.A == sid || x.B == sid)).ToList();
                    if (roads.Count == 0) return null;
                    var rd = r.Pick(roads); var pt = rd.Pts[rd.Pts.Count / 2 + r.Range(-20, 20)];
                    c.TX = pt.x; c.TZ = pt.z; c.TargetCount = 1; c.Faction = "militia"; c.Rep = 6;
                    c.Title = "Clear a road checkpoint"; c.Desc = $"Jackals have set up a 'toll' on the road out of {town.Name}. Traders are turning back. Deal with it.";
                    c.Reward = r.Range(4000, 7000);
                    break;
                }
        }
        c.Reward = (int)(c.Reward * (1f + st.RepOf(c.Faction) * 0.003f));
        return c;
    }

    public static string ProgressText(ContractState c)
    {
        return c.Type switch
        {
            "meat" or "fishing" => $"Have {DeliverableKg(c):0.0} / {c.TargetCount} kg",
            "forage" => $"Have {Inv.Count(c.TargetItem)} / {c.TargetCount}",
            "predator" => $"{c.Progress} / {c.TargetCount} taken",
            "survey" => $"{c.Progress} / {c.TargetCount} places visited",
            "courier" or "medical" => c.Progress > 0 ? "Delivered" : $"Deliver to {G.World.Settlements[c.TargetSettlement].Name}",
            _ => c.Progress >= c.TargetCount ? "Done — return for payment" : "In progress",
        };
    }

    static float DeliverableKg(ContractState c) => G.State.P.Inv.Where(s => s.Id == c.TargetItem && s.Cond > 0.45f).Sum(s => Inv.UnitWeight(s) * s.Count);

    public static bool CanTurnIn(ContractState c, int sid)
    {
        if (c.Giver != sid && !(c.Type is "courier" or "medical" && c.TargetSettlement == sid)) return false;
        return c.Type switch
        {
            "meat" or "fishing" => DeliverableKg(c) >= c.TargetCount - 0.01f,
            "trophy" => TrophyOk(c) != null,
            "forage" => Inv.Count(c.TargetItem) >= c.TargetCount,
            "salvage" or "supply" => Inv.Count(c.TargetItem) > 0,
            "courier" or "medical" => c.TargetSettlement == sid && Inv.Count(c.TargetItem) > 0,
            _ => c.Progress >= c.TargetCount,
        };
    }
    static ItemStack TrophyOk(ContractState c) => G.State.P.Inv.FirstOrDefault(s => s.Id == c.TargetItem && G.State.Trophies.Any(t => t.Id == s.Note && t.Score >= c.MinWeight));

    public static void Accept(ContractState c)
    {
        c.Accepted = true;
        if (c.Type is "courier" or "medical" or "radio") Inv.Add(c.TargetItem);
        if (c.Type == "escort") SpawnEscort(c);
        G.State.Log($"Accepted: {c.Title}.", "contract");
        Audio.Play("journal", -6);
    }

    public static void TurnIn(ContractState c)
    {
        var st = G.State;
        switch (c.Type)
        {
            case "meat": case "fishing":
                {
                    float need = c.TargetCount;
                    foreach (var s in st.P.Inv.Where(s => s.Id == c.TargetItem && s.Cond > 0.45f).ToList())
                    {
                        while (s.Count > 0 && need > 0.01f) { s.Count--; need -= Inv.UnitWeight(s); }
                        if (s.Count <= 0) st.P.Inv.Remove(s);
                        if (need <= 0.01f) break;
                    }
                    break;
                }
            case "trophy": { var t = TrophyOk(c); if (t != null) st.P.Inv.Remove(t); break; }
            case "forage": Inv.Remove(c.TargetItem, c.TargetCount); break;
            case "salvage": case "supply": case "courier": case "medical": Inv.Remove(c.TargetItem); break;
        }
        c.Done = true; st.ContractsDone++;
        st.P.Money += c.Reward; st.AddRep(c.Faction, c.Rep);
        st.Log($"Completed: {c.Title} (+{Ui.Money(c.Reward)}).", "contract");
        GameWorld.I.Notify($"Contract complete: +{Ui.Money(c.Reward)}", true);
        Audio.Play("cash", -2);
        Skills.Gain("trading", 4);
    }

    // ------------------------------------------------------------------ hooks
    public static void OnKill(Animal a, object killer) { if (killer is Player) OnSpecies(a.Def.Id); }
    public static void OnSpecies(string species)
    {
        foreach (var c in G.State.Contracts.Where(c => c.Accepted && !c.Done && !c.Failed && c.Type == "predator" && c.Species == species))
        {
            c.Progress++;
            GameWorld.I.Notify($"{c.Title}: {c.Progress}/{c.TargetCount}", false);
        }
    }
    public static void OnCatch(FishDef f, float kg) { }
    public static void OnVisit(Poi p)
    {
        foreach (var c in G.State.Contracts.Where(c => c.Accepted && !c.Done && !c.Failed))
        {
            if (c.Type == "survey" && c.Pois != null && c.Pois.Contains(p.Id)) { c.Progress++; GameWorld.I.Notify($"Survey: {c.Progress}/{c.TargetCount}", false); var next = c.Pois.Select(i => G.World.Pois[i]).FirstOrDefault(x => !G.State.Discovered.Contains(x.Id)); if (next != null) { c.TX = next.X; c.TZ = next.Z; } }
        }
    }
    public static void OnPhoto(string subject)
    {
        foreach (var c in G.State.Contracts.Where(c => c.Accepted && !c.Done && c.Type == "photo" && c.Species == subject)) { c.Progress = 1; GameWorld.I.Notify("That's the photo they wanted.", true); }
    }
    public static void OnNpcKilled(Npc n, object killer)
    {
        foreach (var c in G.State.Contracts.Where(c => c.Accepted && !c.Done && !c.Failed))
        {
            if (c.Type == "bounty" && n.Contract == c.Id && n.Named) { c.Progress = 1; GameWorld.I.Notify($"{c.Npc} is dead. Return to collect the bounty.", true); }
            if (c.Type == "clearing" && n.Contract == c.Id && !People.I.Npcs.Any(o => o.Contract == c.Id && o.Alive && o.Hostile)) { c.Progress = 1; GameWorld.I.Notify("The road is clear.", true); }
            if (c.Type == "escort" && n.Contract == c.Id && n.Role == "trader") { c.Failed = true; GameWorld.I.Notify("The trader you were escorting is dead.", true); G.State.AddRep(c.Faction, -6); }
        }
    }
    public static void OnArrive(Npc n)
    {
        var c = G.State.Contracts.FirstOrDefault(x => x.Id == n.Contract);
        if (c == null || c.Type != "escort" || c.Done) return;
        c.Progress = 1;
        GameWorld.I.Notify($"{n.NpcName} made it to {G.World.Settlements[c.TargetSettlement].Name}. \"Spasibo!\"", true);
        c.Giver = c.TargetSettlement; // pay at arrival
    }

    static readonly HashSet<string> _spawned = new();
    /// <summary>Spawns contract people when the player gets near their location.</summary>
    public static void Tick()
    {
        var p = Player.I?.GlobalPosition ?? Vector3.Zero; var st = G.State; var w = G.World;
        foreach (var c in st.Contracts.Where(c => c.Accepted && !c.Done && !c.Failed))
        {
            float d = new Vector2(c.TX - p.X, c.TZ - p.Z).Length();
            string key = c.Id;
            if (_spawned.Contains(key) && People.I.Npcs.Any(n => n.Contract == c.Id)) continue;
            if (_spawned.Contains(key) && c.Progress >= c.TargetCount) continue;
            var r = new Rng(Hash.Str(c.Id));
            if (c.Type is "salvage" or "supply" && d < 40 && Inv.Count(c.TargetItem) == 0 && c.Progress == 0)
            {
                if (c.Type == "supply" && People.I.HostileNear(p, 60)) continue;
                Inv.Add(c.TargetItem); c.Progress = 1; GameWorld.I.Notify($"Found the {Db.Name(c.TargetItem).ToLower()}.", true); Audio.Play("pickup");
                c.TX = w.Settlements[c.Giver].X; c.TZ = w.Settlements[c.Giver].Z;
            }
            if (d > 500) continue;
            var pos = new Vector3(c.TX, w.GroundHeight(c.TX, c.TZ), c.TZ);
            switch (c.Type)
            {
                case "missing": case "rescue":
                    if (c.Progress > 0) break;
                    {
                        var n = People.I.Spawn("ct_" + c.Id, c.Type == "missing" ? "hunters" : "wanderers", "lost", pos, r.Next(), c.Type == "missing" ? "hunters" : "villagers", "");
                        n.NpcName = c.Npc; n.Contract = c.Id; n.State = NState.Wounded; n.Talk.Prompt = $"Help {c.Npc}";
                        if (c.Type == "missing" && r.Chance(0.25f)) { n.Die(null); n.Talk.Prompt = $"Search {c.Npc}'s body"; c.Progress = 1; }
                        // a predator nearby makes it interesting
                        if (r.Chance(0.4f)) Wildlife.I.SpawnGroup(Db.Animals[r.Chance(0.5f) ? "wolf" : "bear"], pos + new Vector3(60, 0, 40), r, false, 0);
                    }
                    break;
                case "bounty":
                    {
                        int k = r.Range(2, 4);
                        for (int i = 0; i <= k; i++)
                        {
                            var n = People.I.Spawn($"ct_{c.Id}_{i}", "jackals", "bandit", pos + new Vector3(i * 2, 0, i), r.Next());
                            n.Contract = c.Id; n.State = NState.Sit; n.StateT = 600;
                            if (i == 0) { n.NpcName = c.Npc; n.Named = true; n.Hp = n.MaxHp = 180; }
                        }
                    }
                    break;
                case "clearing":
                    {
                        int k = r.Range(3, 5);
                        for (int i = 0; i < k; i++) { var n = People.I.Spawn($"ct_{c.Id}_{i}", "jackals", "bandit", pos + new Vector3(r.Range(-6, 6), 0, r.Range(-6, 6)), r.Next()); n.Contract = c.Id; n.Home = pos; }
                    }
                    break;
                default: continue;
            }
            _spawned.Add(key);
        }
    }

    static void SpawnEscort(ContractState c)
    {
        var w = G.World; var town = w.Settlements[c.Giver]; var dest = w.Settlements[c.TargetSettlement];
        var road = w.Roads.FirstOrDefault(rd => rd.Kind == RoadKind.Road && (rd.A == town.Id && rd.B == dest.Id || rd.B == town.Id && rd.A == dest.Id));
        if (road == null) return;
        var pts = road.Pts.Select(p => new Vector3(p.x, 0, p.z)).ToList();
        if (road.A != town.Id) pts.Reverse();
        var route = pts.Where((p, i) => i % 3 == 0).ToList(); route.Add(new Vector3(dest.X, 0, dest.Z));
        var start = Player.I.GlobalPosition + Player.I.Facing * 3; start.Y = w.GroundHeight(start.X, start.Z);
        var rng = new Rng(Hash.Str(c.Id));
        var t = People.I.Spawn("esc_" + c.Id, "traders", "trader", start, rng.Next(), "villagers", "");
        t.NpcName = c.Npc; t.Contract = c.Id; t.Route = route; t.State = NState.Travel; t.Talk.Prompt = $"{c.Npc} (escort)";
        // nearest route point first
        int best = 0; float bd = 1e9f; for (int i = 0; i < route.Count; i++) { float d = route[i].DistanceTo(new Vector3(start.X, 0, start.Z)); if (d < bd) { bd = d; best = i; } }
        t.Route = route.Skip(best).ToList();
        // an ambush along the way
        var mid = t.Route[t.Route.Count / 2]; mid.Y = w.GroundHeight(mid.X, mid.Z);
        c.TX = mid.X; c.TZ = mid.Z; c.Species = "ambush";
        G.State.Cooldowns["ambush:" + c.Id] = 1;
    }

    public static void TickEscort()
    {
        foreach (var c in G.State.Contracts.Where(c => c.Accepted && !c.Done && !c.Failed && c.Type == "escort" && c.Species == "ambush"))
        {
            var t = People.I.Npcs.FirstOrDefault(n => n.Contract == c.Id && n.Role == "trader");
            if (t == null) continue;
            var amb = new Vector3(c.TX, 0, c.TZ);
            if (new Vector2(t.GlobalPosition.X - amb.X, t.GlobalPosition.Z - amb.Z).Length() < 120)
            {
                c.Species = "ambushed";
                var r = new Rng(Hash.Str(c.Id) + 5);
                var p = amb + new Vector3(40, 0, 25); p.Y = G.World.GroundHeight(p.X, p.Z);
                for (int i = 0; i < r.Range(2, 4); i++) { var n = People.I.Spawn($"amb_{c.Id}_{i}", "jackals", "bandit", p + new Vector3(i * 3, 0, i), r.Next()); n.Contract = c.Id; }
                GameWorld.I.Notify("Ambush!", true);
                c.TX = G.World.Settlements[c.TargetSettlement].X; c.TZ = G.World.Settlements[c.TargetSettlement].Z;
            }
        }
    }
}

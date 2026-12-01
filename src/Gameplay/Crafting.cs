using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace NF;

public class Recipe { public string Id, Name, Station, Out, Skill = "crafting", Tool, Desc; public List<Ingredient> In = new(); public int N = 1; public float Minutes = 30; }
public class Ingredient { public string Id; public int N = 1; }

/// <summary>
/// Crafting at stations: hands (anywhere), fire/stove (cooking, boiling, smoking, brewing), workbench (leather,
/// clothing, ammunition, gear). Generic actions are derived from item data: anything with CookTo can be cooked,
/// SmokeTo smoked, raw hides cured. Repairs use kits on equipment.
/// </summary>
public static class Crafting
{
    public static List<Recipe> Recipes;
    public static void Load()
    {
        if (Recipes != null) return;
        using var f = FileAccess.Open("res://data/recipes.json", FileAccess.ModeFlags.Read);
        Recipes = JsonSerializer.Deserialize<List<Recipe>>(f.GetAsText(), new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true });
    }

    public class Option { public string Label, Detail; public bool Can; public Action Do; public string Group; }

    static bool StationOk(string recipeStation, string station) => recipeStation == "hands" || recipeStation == station || recipeStation == "fire" && station == "stove";

    public static List<Option> Options(string station)
    {
        Load();
        var list = new List<Option>();
        var P = G.State.P;
        bool cooking = station is "fire" or "stove";
        bool pot = Inv.HasTool("cookpot") || station == "stove";
        if (cooking)
        {
            foreach (var s in P.Inv.ToList())
            {
                var d = Db.Item(s.Id); if (d == null) continue;
                if (d.CookTo != null)
                {
                    bool needPot = d.Cat == "drink" || s.Id is "kasha" or "pelmeni" or "tea" or "coffee";
                    if (s.Id is "tea" or "coffee") continue; // brewed by recipes
                    var stack = s;
                    float mins = d.Variable ? 12 + Inv.UnitWeight(s) * 10 : 15;
                    list.Add(new Option
                    {
                        Group = "Cook", Label = (d.Id == "dirty_water" ? "Boil " : "Cook ") + Inv.Describe(s), Detail = $"{mins:0} min{(needPot && !pot ? " · needs a cooking pot" : "")}", Can = !needPot || pot,
                        Do = () =>
                        {
                            int n = stack.Count; float w = stack.Weight;
                            P.Inv.Remove(stack);
                            Inv.Add(d.CookTo, n, 1f, w);
                            GameWorld.I.PassTime(mins * MathF.Min(n, 4) * (1 - Skills.Level("survival") * 0.04f));
                            Skills.Gain("survival", n * 0.5f);
                            Audio.Play("cook_sizzle", -4);
                        }
                    });
                }
                if (d.SmokeTo != null)
                {
                    var stack = s;
                    list.Add(new Option
                    {
                        Group = "Smoke", Label = "Smoke " + Inv.Describe(s), Detail = "4 hours over a low fire. Keeps for weeks.", Can = true,
                        Do = () => { int n = stack.Count; float w = stack.Weight; P.Inv.Remove(stack); Inv.Add(d.SmokeTo, n, 1f, w * 0.6f); GameWorld.I.PassTime(240); Skills.Gain("crafting", n); }
                    });
                }
            }
        }
        if (station is "workbench" or "camp" or "fire")
        {
            foreach (var s in P.Inv.Where(x => Db.Item(x.Id)?.Cat == "hide" && x.Note != "cured").ToList())
            {
                var stack = s;
                list.Add(new Option { Group = "Cure", Label = "Cure " + Inv.Describe(s), Detail = "Scrape and dry: 3 hours. Cured hides sell for much more.", Can = Inv.HasTool("knife"), Do = () => { stack.Note = "cured"; GameWorld.I.PassTime(180 * (1 - Skills.Level("crafting") * 0.05f)); Skills.Gain("crafting", 3); } });
            }
        }
        if (station is "workbench")
        {
            foreach (var s in P.Inv.Where(x => Db.Item(x.Id)?.Cat == "trophy" && x.Id != "trophy_mount").ToList())
            {
                var stack = s;
                list.Add(new Option { Group = "Taxidermy", Label = "Mount " + Db.Name(s.Id), Detail = "Prepare a trophy mount for your wall (planks ×1, 2 hours).", Can = Inv.Count("planks") >= 1, Do = () => { Inv.Remove("planks"); P.Inv.Remove(stack); Inv.Add("trophy_mount", 1, 1, 0, stack.Note ?? stack.Id); GameWorld.I.PassTime(120); Skills.Gain("crafting", 5); } });
            }
        }
        foreach (var r in Recipes.Where(r => StationOk(r.Station, station)))
        {
            bool can = r.In.All(i => Inv.Count(i.Id) >= i.N) && (r.Tool == null || Inv.HasTool(r.Tool)) && (r.Station != "fire" || pot);
            var rr = r;
            list.Add(new Option
            {
                Group = r.Station == "hands" ? "Make" : r.Station == "fire" ? "Brew" : "Workbench",
                Label = r.Name, Detail = string.Join(", ", r.In.Select(i => $"{Db.Name(i.Id)} {Inv.Count(i.Id)}/{i.N}")) + (r.Tool != null ? $" · needs {Db.Name(r.Tool).ToLower()}" : "") + $" · {r.Minutes:0} min",
                Can = can,
                Do = () =>
                {
                    foreach (var i in rr.In) Inv.Remove(i.Id, i.N);
                    Inv.Add(rr.Out, rr.N);
                    GameWorld.I.PassTime(rr.Minutes * (1 - Skills.Level("crafting") * 0.05f));
                    Skills.Gain(rr.Skill ?? "crafting", 2 + rr.Minutes / 30);
                    Audio.Play("craft", -4);
                }
            });
        }
        // repairs anywhere with the right kit (better at a workbench)
        foreach (var (kit, cats) in new[] { ("gunkit", new[] { "weapon" }), ("sewing", new[] { "clothing" }), ("toolbox", new[] { "tool" }) })
        {
            var k = Inv.FindTool(kit); if (k == null) continue;
            foreach (var s in P.Inv.Concat(P.Equip.Values.Where(e => e != null)).Where(x => cats.Contains(Db.Item(x.Id)?.Cat) && x.Cond < 0.95f && Db.Item(x.Id)?.Tool != kit).ToList())
            {
                var stack = s; var kitStack = k;
                list.Add(new Option
                {
                    Group = "Repair", Label = $"Repair {Db.Name(s.Id)} ({s.Cond * 100:0}%)", Detail = $"Uses your {Db.Name(k.Id).ToLower()}", Can = true,
                    Do = () =>
                    {
                        float gain = (station == "workbench" ? 0.5f : 0.3f) + Skills.Level("crafting") * 0.03f;
                        stack.Cond = MathF.Min(1, stack.Cond + gain);
                        var kd = Db.Item(kitStack.Id); kitStack.Cond -= 1f / MathF.Max(1, kd.Uses);
                        if (kitStack.Cond <= 0.01f) { P.Inv.Remove(kitStack); GameWorld.I.Notify($"Your {kd.Name.ToLower()} is used up.", false); }
                        GameWorld.I.PassTime(station == "workbench" ? 40 : 60);
                        Skills.Gain("crafting", 2);
                    }
                });
            }
        }
        return list;
    }
}

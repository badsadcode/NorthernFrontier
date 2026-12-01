using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Named regulars: a handful of people who live somewhere specific, remember you, comment on what you've been
/// up to, and have small personal stories that unfold as you get to know them. Friendship grows by visiting
/// (once a day counts), helping, and finishing their requests.
/// </summary>
public static class Regulars
{
    public class Step { public float Friend; public string Ask; public Func<bool> Ready; public Action Take; public string Done; }
    public class Regular
    {
        public string Id, Name, Faction, Service, Role, Folder, Title; public int Settlement; public uint Seed;
        public string Intro; public Func<string> Chat; public Step[] Steps;
    }
    static GameState S => G.State;
    static int KillsOf(string sp) => S.Kills.GetValueOrDefault(sp);
    static float Best(string sp) => S.Trophies.Where(t => t.Species == sp).Select(t => t.Score).DefaultIfEmpty(0).Max();
    static int Base(string k) => S.Story.GetValueOrDefault("base:" + k);
    static void SetBase(string k, int v) => S.Story["base:" + k] = v;
    static ItemStack FindItem(Func<ItemStack, bool> f) => S.P.Inv.FirstOrDefault(f);

    public static readonly Regular[] All =
    {
        new()
        {
            Id = "zina", Name = "Zinaida Petrovna", Title = "Baba Zina, the shopkeeper", Settlement = 0, Service = "general", Faction = "coop", Role = "trader", Folder = "villagers", Seed = 101,
            Intro = "\"Zinaida Petrovna. Everyone calls me Baba Zina. Look at you — thin as a rake. Eat something before you go into that forest.\"",
            Chat = () =>
            {
                var p = S.P;
                if (p.Warmth < 40) { p.Warmth = MathF.Min(100, p.Warmth + 30); return "\"You're frozen, child! Sit by the stove a minute. There. Better?\" (You warm up.)"; }
                if (p.Hunger < 40) { Inv.Add("bread"); return "\"When did you last eat? Here, take bread. Don't argue with me.\" (Received rye bread.)"; }
                var last = S.Trophies.LastOrDefault(t => !t.Species.StartsWith("fish_"));
                if (last != null && S.Minutes - last.When < 3 * 1440) return $"\"I heard about your {Db.Animals.GetValueOrDefault(last.Species)?.Name.ToLower()}. The whole street smelled of it. Bring me a little of the meat next time, eh?\"";
                if (!string.IsNullOrEmpty(S.HomeId)) return "\"So you have your own place now. Curtains! Every home needs curtains. Men never think of curtains.\"";
                return new Rng((uint)S.Day).Pick(new[] { "\"My knees say snow is coming. My knees are never wrong. The radio is wrong all the time.\"", "\"Matvei was here again, telling everyone about the stag he almost shot in 1987.\"", "\"Prices? Don't talk to me about prices. Talk to the people in Ozyorsk.\"" });
            },
            Steps = new Step[]
            {
                new() { Friend = 2, Ask = "\"My knees ache in the cold. Matvei swears by animal fat rubbed in at night. Bring me three portions?\"", Ready = () => Inv.Count("fat") >= 3,
                        Take = () => { Inv.Remove("fat", 3); Inv.Add("meat_venison_smoked", 3, 1, 0.6f); S.AddRep("coop", 4); }, Done = "\"Ah! Already they feel younger. Take some smoked venison — I insist.\"" },
                new() { Friend = 4, Ask = "\"Bring me a jar of honey for my tea, and I'll tell you about my Kostya's rifle.\"", Ready = () => Inv.Count("honey") >= 1,
                        Take = () => { Inv.Remove("honey"); var s = new ItemStack("lever") { Cond = 0.85f, AmmoType = "ammo_357" }; Inv.AddTo(S.P.Inv, s); Inv.Add("ammo_357", 16); },
                        Done = "\"Kostya hunted with this for thirty years. It's been under my bed since he passed. A rifle should hunt, not sleep. Take it — and bring it home safe.\" (Received Kostya's lever-action rifle.)" },
                new() { Friend = 6, Ask = "\"Sit, have tea with an old woman. I'll tell you where the old people hid things when the soldiers came.\"", Ready = () => true,
                        Take = () => { foreach (var p in G.World.Pois.Where(x => x.Kind == PoiKind.SupplyCache).OrderBy(x => (x.X - 5200) * (x.X - 5200) + (x.Z - 13600) * (x.Z - 13600)).Take(2)) S.Known.Add(p.Id); GameWorld.I.PassTime(60); },
                        Done = "\"…and my father buried the church silver under a flat stone by the river. Nobody ever went back for it. Go and see — it's marked on your map now.\"" },
            },
        },
        new()
        {
            Id = "matvei", Name = "Matvei Gromov", Title = "the old hunter", Settlement = 0, Faction = "hunters", Role = "villager", Folder = "hunters", Seed = 202,
            Intro = "\"Gromov. Matvei. Fifty winters in this forest. Sit down, young one. Do you know which way the wind is blowing right now? No? Then you're not a hunter yet.\"",
            Chat = () =>
            {
                var missing = Db.Animals.Values.Where(a => !a.Fly && !S.Kills.ContainsKey(a.Id)).Select(a => a.Name.ToLower()).ToList();
                if (S.Kills.Count == 0) return "\"Nothing yet? Good. Rushing makes bad hunters. Walk slow, stop often, and look at the ground.\"";
                if (missing.Count > 0) return $"\"No {missing[new Rng((uint)S.Day).Int(missing.Count)]} in your book yet. Patience. Learn where it eats, where it drinks, where it sleeps.\"";
                return "\"You've taken one of everything. I didn't do that until I was forty. Don't let it go to your head.\"";
            },
            Steps = new Step[]
            {
                new() { Friend = 1, Ask = "\"Show me you can read the forest. Bring me the antlers of a roe buck.\"", Ready = () => Inv.Count("antlers_roe") > 0,
                        Take = () => { Inv.Remove("antlers_roe"); Inv.Add("caller_predator"); Skills.Gain("hunting", 25); S.AddRep("hunters", 5); },
                        Done = "\"Hm. Not bad, not bad. Here — my predator call. Squeal like a hurt hare and every fox for a kilometre comes running.\"" },
                new() { Friend = 3, Ask = "\"I've chased the Royal Stag for twenty years. My legs are done. Photograph a red deer for me — any red deer — so I can remember what they look like up close. And listen: the Stag comes to the lakes at first light, into the wind.\"",
                        Ready = () => S.Photos.Contains(Hash.Str("animal:reddeer").GetHashCode()),
                        Take = () => { S.Flags.Add("legend_hint_reddeer"); Skills.Gain("tracking", 30); Inv.Add("caller_deer", 1, 1f); },
                        Done = "\"Look at him… Thank you. Take my grunt call — it's lucky. And go find the Stag before someone else does.\"" },
                new() { Friend = 5, Ask = "\"Take the Royal Stag. Then come and tell me everything.\"", Ready = () => S.Legends.Contains("reddeer"),
                        Take = () => { var s = new ItemStack("sporter") { Cond = 0.9f, AmmoType = "ammo_308" }; Inv.AddTo(S.P.Inv, s); Inv.Add("ammo_308", 20); S.AddRep("hunters", 15); S.Log("Told Matvei about the Royal Stag. He cried, then pretended he didn't.", "story"); },
                        Done = "\"…twenty points. I knew it. I knew it!\" He fetches an oiled rifle from under the bed. \"This was for the Stag. Now it's for you.\"" },
            },
        },
        new()
        {
            Id = "arkady", Name = "Arkady \"the Fox\" Volkov", Title = "rival hunter", Settlement = 0, Faction = "wanderers", Role = "hunter", Folder = "hunters", Seed = 303,
            Intro = "\"Arkady Volkov. You've heard of me. Everyone has. The best trophies in this territory are mine — ask anyone. Well, ask me.\"",
            Chat = () =>
            {
                float mine = 88, yours = Best("reddeer");
                if (yours > mine) return $"\"Your red deer — {yours:0.0}? Fine. Fine! Beginner's luck. Next season I'll take a bigger one.\"";
                return yours > 0 ? $"\"A red deer of {yours:0.0}? Mine scored 88. But don't feel bad. Nobody can beat the Fox.\"" : "\"No red deer yet? Come back when you have a trophy worth talking about.\"";
            },
            Steps = new Step[]
            {
                new() { Friend = 0, Ask = "\"Beat my red deer — score 88 — and I'll buy you the most expensive bottle in Kedrovka. Which will never happen.\"", Ready = () => Best("reddeer") > 88,
                        Take = () => { Inv.Add("cognac"); S.AddRep("hunters", 6); }, Done = "\"…I don't want to talk about it. Here. Armenian cognac. Five stars. Drink it somewhere I can't see you.\"" },
                new() { Friend = 2, Ask = "\"Wolves are following my trapline and stealing from my sets. Take three wolves and I'll owe you. Not that I need help. I'm just busy.\"",
                        Ready = () => KillsOf("wolf") >= Base("arkady_wolves") + 3, Take = () => { S.AddRep("hunters", 6); Inv.Add("trap_foothold", 2); },
                        Done = "\"Three wolves. All right. Maybe you're not completely useless. Take two of my traps. Good steel.\"" },
                new() { Friend = 4, Ask = "\"Between us… I'm getting old for this. Here's my map. Every trapline and cabin I know. Don't tell anyone where you got it.\"", Ready = () => true,
                        Take = () => { foreach (var p in G.World.Pois.Where(x => x.Kind is PoiKind.TrapperCamp or PoiKind.HuntingCabin or PoiKind.HuntingStand)) S.Known.Add(p.Id); },
                        Done = "(Arkady's trapper camps, cabins and hunting stands are now on your map.)" },
            },
        },
        new()
        {
            Id = "irina", Name = "Dr. Irina Sokolova", Title = "the Ozyorsk doctor", Settlement = 2, Service = "doctor", Faction = "coop", Role = "trader", Folder = "villagers", Seed = 404,
            Intro = "\"Sokolova. I'm the doctor for half the territory, which means I'm tired all of the time. Sit. Where does it hurt? Everyone always says 'nowhere'.\"",
            Chat = () =>
            {
                var p = S.P;
                if (p.Bleeding > 0) return "\"You're bleeding on my floor. Sit down this instant.\"";
                if (p.Injury > 0.3f) return "\"That leg needs rest, not another twenty kilometres. You won't listen, of course.\"";
                return new Rng((uint)S.Day).Pick(new[] { "\"Half my patients are hunters who thought frostbite happens to other people.\"", "\"Boil your water. I am tired of explaining this.\"", "\"The Vostok crew used to come in every spring. Then they stopped coming.\"" });
            },
            Steps = new Step[]
            {
                new() { Friend = 2, Ask = "\"The children in Polyarny have coughs every winter. Lingonberries help more than you'd think. Bring me five handfuls.\"", Ready = () => Inv.Count("berries") >= 5,
                        Take = () => { Inv.Remove("berries", 5); Inv.Add("medkit"); S.AddRep("coop", 5); S.Flags.Add("irina_discount"); }, Done = "\"Wonderful. Take a medical kit — and from now on, my treatment costs you half.\"" },
                new() { Friend = 4, Ask = "\"You go everywhere. Will you look for the Vostok crew? Arkhipova was my friend at university.\"", Ready = () => true,
                        Take = () => { foreach (var p in G.World.Pois.Where(x => x.Kind is PoiKind.RadioTower or PoiKind.WeatherStation).Take(3)) S.Known.Add(p.Id); },
                        Done = "\"They had a radio mast and a station up in the highlands. I've marked what I remember. If you find anything… tell me. Even if it's bad.\"" },
            },
        },
        new()
        {
            Id = "kolya", Name = "Kolya", Title = "a boy who wants to fish", Settlement = 1, Faction = "coop", Role = "villager", Folder = "villagers", Seed = 505,
            Intro = "\"Are you a real hunter? Have you seen a bear? Have you seen a taimen? My papa says taimen aren't real. I'm Kolya.\"",
            Chat = () => S.Catches.Count > 0 ? $"\"How many fish have you caught? {S.Catches.Values.Sum()}? Wow. I've caught two. One was a boot.\"" : "\"Do you fish? You should fish. Grayling like flies, pike like spinners, everything likes worms.\"",
            Steps = new Step[]
            {
                new() { Friend = 1, Ask = "\"Papa says I'm too young for a proper rod. Could you get me one? A telescopic one? Please?\"", Ready = () => Inv.Count("rod_basic") > 0,
                        Take = () => { Inv.Remove("rod_basic"); Inv.Add("lure_spinner", 3); Inv.Add("lure_fly", 6); }, Done = "\"A real rod! You can have my lures — I made them myself. Well, Grandpa helped.\"" },
                new() { Friend = 3, Ask = "\"Show Papa a pike bigger than four kilos. Then he has to believe me about the big fish!\"", Ready = () => FindItem(s => s.Id == "fish_pike" && Inv.UnitWeight(s) >= 4) != null,
                        Take = () => { var f = FindItem(s => s.Id == "fish_pike" && Inv.UnitWeight(s) >= 4); f.Count--; if (f.Count <= 0) S.P.Inv.Remove(f); Inv.Add("ice_auger", 1, 0.9f); Skills.Gain("fishing", 30); },
                        Done = "\"PAPA! PAPA! LOOK!\" …His father shakes your hand for a long time and gives you his old ice auger. \"For winter. The boy will be talking about this for a year.\"" },
            },
        },
        new()
        {
            Id = "lebedev", Name = "Sergeant Lebedev", Title = "militia, Razyezd 47", Settlement = 7, Faction = "militia", Role = "guard", Folder = "militia", Seed = 606,
            Intro = "\"Sergeant Lebedev, Frontier Militia. If you read something about me falling asleep on duty, that was a bear. I was checking the perimeter for bears.\"",
            Chat = () => S.Stats.GetValueOrDefault("bandits") > 0 ? $"\"You've put down {S.Stats["bandits"]} Jackals. The boys are calling you 'the Problem'. It's a compliment.\"" : "\"Quiet on the line today. I like quiet. Quiet is when nobody shoots me.\"",
            Steps = new Step[]
            {
                new() { Friend = 1, Ask = "\"The Jackals are bleeding the traders dry. Put five of them out of business and the militia will remember it.\"",
                        Ready = () => S.Stats.GetValueOrDefault("bandits") >= Base("lebedev_bandits") + 5, Take = () => { Inv.Add("ammo_762x39", 40); S.AddRep("militia", 10); S.P.Money += 2000; },
                        Done = "\"Five! Here — ammunition from the armoury and a bounty from the Cooperative. Don't spend it all on vodka. Spend some on boots.\"" },
                new() { Friend = 3, Ask = "\"I'll share our intelligence. Every Jackal hideout we know of. Officially I never gave you this.\"", Ready = () => true,
                        Take = () => { foreach (var p in G.World.Pois.Where(x => x.Bandits)) S.Known.Add(p.Id); }, Done = "(Every known Jackal hideout is now marked on your map.)" },
            },
        },
    };

    public static Regular Of(Npc n) => n.Id.StartsWith("reg_") ? All.FirstOrDefault(r => "reg_" + r.Id == n.Id) : null;
    public static float Friendship(string id) => S.Friends.GetValueOrDefault(id);
    public static int Stage(string id) => S.Story.GetValueOrDefault(id);

    /// <summary>Turn the settlement's spawned residents into its regulars (and add any that are missing).</summary>
    public static void Populate(Settlement s, Node3D root, List<Npc> spawned, People pm, string key)
    {
        foreach (var r in All.Where(x => x.Settlement == s.Id))
        {
            Npc n = r.Service != null ? spawned.FirstOrDefault(x => x.Service == r.Service && !x.Id.StartsWith("reg_")) : null;
            if (n == null)
            {
                var m = root.FindChildren("*", "Marker3D", true, false).Cast<Marker3D>().Where(x => x.IsInGroup("npc_spawn") && (string)x.GetMeta("role", "villager") == "villager").Skip((int)(r.Seed % 5)).FirstOrDefault()
                        ?? root.FindChildren("*", "Marker3D", true, false).Cast<Marker3D>().FirstOrDefault(x => x.IsInGroup("npc_spawn"));
                if (m == null) continue;
                n = pm.Spawn("reg_" + r.Id, r.Faction, r.Role, m.GlobalPosition, r.Seed, r.Folder, r.Role is "hunter" ? "mosin" : r.Role == "guard" ? "ak" : "", key);
                n.Settlement = s.Id;
            }
            n.Id = "reg_" + r.Id; n.Name = n.Id; n.Talk.Data["id"] = n.Id;
            n.NpcName = r.Name; n.Talk.Prompt = $"Talk to {r.Name} ({r.Title})";
        }
    }

    public static string Greet(Regular r)
    {
        bool first = !S.LastTalk.ContainsKey(r.Id);
        double last = S.LastTalk.GetValueOrDefault(r.Id);
        if (first || (int)(last / 1440) != (int)(S.Minutes / 1440)) S.Friends[r.Id] = Friendship(r.Id) + 1;
        S.LastTalk[r.Id] = S.Minutes;
        if (first) { S.Log($"Met {r.Name}, {r.Title}.", "people"); return r.Intro; }
        double days = (S.Minutes - last) / 1440;
        string hello = days > 6 ? $"\"Well, look who it is! Where have you been — {(int)days} days!\" " : "";
        return hello + r.Chat();
    }

    /// <summary>The current story request, if their friendship allows it.</summary>
    public static Step Current(Regular r)
    {
        int st = Stage(r.Id);
        if (st >= r.Steps.Length) return null;
        var step = r.Steps[st];
        if (Friendship(r.Id) < step.Friend) return null;
        // baselines for "since now" requests
        if (r.Id == "arkady" && st == 1 && !S.Story.ContainsKey("base:arkady_wolves")) SetBase("arkady_wolves", KillsOf("wolf"));
        if (r.Id == "lebedev" && st == 0 && !S.Story.ContainsKey("base:lebedev_bandits")) SetBase("lebedev_bandits", S.Stats.GetValueOrDefault("bandits"));
        return step;
    }

    public static string Complete(Regular r)
    {
        var step = Current(r); if (step == null || !step.Ready()) return null;
        step.Take();
        S.Story[r.Id] = Stage(r.Id) + 1;
        S.Friends[r.Id] = Friendship(r.Id) + 2;
        S.Log($"Helped {r.Name}.", "people");
        Audio.Play("level_up", -6);
        return step.Done;
    }
}

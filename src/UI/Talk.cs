using System;
using System.Linq;
using Godot;

namespace NF;

public static partial class Ui
{
    public static void OpenBoard(int sid)
    {
        var town = G.World.Settlements[sid];
        var (s, v) = Panel($"Contract board — {town.Name}", new Vector2(1000, 700));
        var list = new VBoxContainer(); v.AddChild(Scroll(list, 560));
        Action refresh = null;
        refresh = () =>
        {
            foreach (var c in list.GetChildren()) c.QueueFree();
            var cs = Contracts.BoardFor(sid);
            foreach (var c in cs.OrderBy(c => c.Accepted ? 0 : 1))
            {
                var box = new VBoxContainer();
                box.AddChild(L(c.Title + (c.Accepted ? "  (accepted)" : ""), 19, c.Accepted ? Olive : Rust));
                box.AddChild(L(c.Desc, 16, null, true));
                box.AddChild(L($"Reward {Money(c.Reward)} · {Factions.Get(c.Faction).Name} · due {Time(c.Deadline)}" + (c.Accepted ? " · " + Contracts.ProgressText(c) : ""), 14, Faded, true));
                var row = new HBoxContainer(); row.AddChild(Spacer());
                var cc = c;
                if (!c.Accepted) row.AddChild(Btn("Accept", () => { Contracts.Accept(cc); refresh(); }, 120));
                else if (Contracts.CanTurnIn(c, sid)) row.AddChild(Btn("Turn in", () => { Contracts.TurnIn(cc); refresh(); }, 120));
                box.AddChild(row); box.AddChild(new HSeparator());
                list.AddChild(box);
            }
            if (cs.Count == 0) list.AddChild(L("The board is empty. New notices go up every few days.", 16, Faded));
        };
        refresh();
        Push(s);
    }

    public static void Dialog(Npc n)
    {
        var st = G.State;
        var (s, v) = Panel(n.NpcName, new Vector2(720, 480));
        var f = Factions.Get(n.Faction);
        var infoLabel = L($"{f.Name}{(n.Service != null ? " · " + People.ServiceName(n.Service) : n.Role == "hunter" ? " · hunter" : n.Role == "guard" ? " · militia" : "")}", 14, Faded);
        v.AddChild(infoLabel);
        var text = Rich("", 200); v.AddChild(text);
        var opts = new VBoxContainer(); v.AddChild(opts);
        void Say(string t) { text.Text = t; Audio.Play3D("radio_voice", n.GlobalPosition, -18, 1.3f); }
        void O(string t, Action a) { var b = Btn(t, a); b.Alignment = HorizontalAlignment.Left; opts.AddChild(b); }
        var r = new Rng(Hash.Str(n.Id) ^ (uint)st.Day);
        string greet = n.Role switch
        {
            "trader" => r.Pick(new[] { "\"Come in, come in. Close the door, you're letting the cold in.\"", "\"Looking or buying? Both are free until you buy.\"", "\"Ah, a hunter. Good. Meat? Hides? I'm listening.\"" }),
            "guard" => r.Pick(new[] { "\"Keep your rifle slung in town and we'll get along.\"", "\"Quiet day. Too quiet. I like it.\"", "\"Jackals on the roads again. Watch yourself out there.\"" }),
            "hunter" => r.Pick(new[] { "\"Easy. I saw you before you saw me — that's how it should be.\"", "\"Tracks are fresh east of here. Something big.\"", "\"Wind's swinging round. Bad for stalking, good for tea.\"" }),
            "traveller" => r.Pick(new[] { "\"Long road. Is the bridge still standing ahead?\"", "\"Don't suppose you have a smoke? No? Never mind.\"", "\"Heading to the next village before dark. You?\"" }),
            "lost" => "\"Thank God… I thought nobody would come.\"",
            _ => r.Pick(new[] { "\"Good day.\"", "\"Cold, isn't it? It's always cold.\"", "\"You're the new hunter, aren't you? Everyone's talking.\"" }),
        };
        var reg = Regulars.Of(n);
        if (reg != null)
        {
            greet = Regulars.Greet(reg);
            infoLabel.Text = $"{reg.Title} · friendship {Regulars.Friendship(reg.Id):0}";
        }
        Say(greet);
        if (reg != null)
        {
            var step = Regulars.Current(reg);
            if (step != null)
            {
                bool ready = step.Ready();
                O(ready ? "\u2605 I've done what you asked." : "\u2605 Is there anything I can do for you?", () =>
                {
                    if (step.Ready()) { var done = Regulars.Complete(reg); Say(done); Close(s); ShowDoc(reg.Name, done); }
                    else Say(step.Ask);
                });
            }
        }
        var contract = n.Contract != null ? st.Contracts.FirstOrDefault(c => c.Id == n.Contract) : null;
        if (contract != null && n.Role == "lost" && contract.Progress == 0)
        {
            O("Let me help you. (Use a bandage or medicine)", () =>
            {
                var med = st.P.Inv.FirstOrDefault(x => Db.Item(x.Id)?.Cat == "medical");
                if (med == null && contract.Type == "rescue") { Say("\"I need bandages at least… please, find some.\""); return; }
                if (med != null) { med.Count--; if (med.Count <= 0) st.P.Inv.Remove(med); }
                contract.Progress = 1; n.State = NState.Idle; n.Role = "traveller";
                Say(contract.Type == "missing" ? $"\"A bear chased me up a tree and I twisted my ankle coming down. I can make it home now. Tell them I'm alive — and thank you.\"" : "\"You saved my life. I'll walk to the road from here. I won't forget this.\"");
                st.AddRep(contract.Faction, 3); GameWorld.I.Notify("Return to the contract board for the reward.", false);
                if (contract.Type == "rescue") { st.P.Money += contract.Reward; contract.Done = true; st.ContractsDone++; st.Log($"Completed: {contract.Title}.", "contract"); GameWorld.I.Notify($"+{Money(contract.Reward)}", true); }
            });
        }
        if (GameWorld.I.Encounters._breakdowns.TryGetValue(n.Id, out var need))
            O($"Help with the vehicle (give {Db.Name(need)})", () =>
            {
                if (!Inv.Remove(need)) { Say($"\"I need {Db.Name(need).ToLower()}, friend. Without it I'm stuck here.\""); return; }
                GameWorld.I.Encounters._breakdowns.Remove(n.Id); int pay = Db.Item(need).Value * 3;
                st.P.Money += pay; st.AddRep(n.Faction, 4); Skills.Gain("trading", 3);
                Say($"\"You're a lifesaver! Here — {Money(pay)}, and I owe you a drink in town.\"");
            });
        if (n.Talk.Prompt.Contains("(lost)"))
            O("Point them the way to the nearest village", () =>
            {
                var t = G.World.NearestSettlement(n.GlobalPosition.X, n.GlobalPosition.Z, out _);
                n.Talk.Prompt = "Talk to " + n.NpcName; st.AddRep(n.Faction, 2);
                var gift = new Rng(Hash.Str(n.Id)).Pick(new[] { "tea", "chocolate", "canned_fish", "bandage" }); Inv.Add(gift);
                Say($"\"{t.Name}? That way? Thank you! Here, take this — it's not much.\" (Received {Db.Name(gift)}.)");
            });
        O("Any news?", () => Say(People.I.Rumour(n)));
        O("Where am I?", () =>
        {
            var w = G.World; var p = n.GlobalPosition; var town = w.NearestSettlement(p.X, p.Z, out float d);
            Say($"\"You're in {RegionInfo.Get(w.RegionAt(p.X, p.Z)).Name}. {(d < town.Radius + 100 ? $"This is {town.Name}." : $"{town.Name} is {d / 1000:0.0} km {Tracks.Compass(new Vector3(town.X - p.X, 0, town.Z - p.Z).Normalized())} of here.")}\"");
        });
        if (n.Service != null && n.Settlement >= 0) O($"Let's trade. ({People.ServiceName(n.Service)})", () => { Close(s); Trade.OpenShop(n.Settlement, n.Service); });
        if (n.Role is "traveller" or "hunter" && n.Faction is "traders" or "hunters") O("Got anything to trade?", () =>
        {
            var town = G.World.NearestSettlement(n.GlobalPosition.X, n.GlobalPosition.Z, out _);
            Close(s); OpenTrade(town.Id, n.Faction == "traders" ? "general" : "hunting");
        });
        if (n.Role == "hunter" && !st.Dog.Adopted && r.Chance(0.35f) && st.RepOf("hunters") >= 5)
            O("That's a fine dog. Any puppies?", () => Say("\"My Laika had a litter. One's left — clever, good nose. 2500 roubles and she's yours. Find me at the Association lodge in Kedrovka; I'll bring her there.\""));
        if (n.Role == "guard" && st.RepOf("militia") >= 10) O("Any trouble on the roads?", () => { var hide = G.World.Pois.Where(p => p.Bandits && !st.Known.Contains(p.Id)).OrderBy(p => p.Id).FirstOrDefault(); if (hide != null) { st.Known.Add(hide.Id); Say($"\"Jackals use {hide.Name} as a base. I've marked it for you. If you clear it, the Cooperative will pay.\""); } else Say("\"Nothing new. You've seen more of the territory than we have.\""); });
        O("Goodbye.", () => Close(s));
        Push(s);
    }

    public static void Surrendered(Npc n)
    {
        Choice(n.NpcName, "He's on his knees with his hands up. \"Take what you want. Just let me go.\"", new (string, Action)[]
        {
            ("Take his money and let him go", () => { int m = new Rng(Hash.Str(n.Id)).Range(200, 1500); G.State.P.Money += m; GameWorld.I.Notify($"+{Money(m)}. He runs for the trees.", false); n.State = NState.Flee; n.Weapon = null; n.StateT = 60; n.Goal = n.GlobalPosition + (n.GlobalPosition - Player.I.GlobalPosition).Normalized() * 200; G.State.AddRep("jackals", 2); }),
            ("Let him go", () => { n.State = NState.Flee; n.Weapon = null; n.StateT = 60; n.Goal = n.GlobalPosition + (n.GlobalPosition - Player.I.GlobalPosition).Normalized() * 200; G.State.AddRep("jackals", 4); G.State.AddRep("wanderers", 2); }),
            ("Tie him up for the militia", () => { n.Hostile = false; n.Faction = "wanderers"; n.State = NState.Wounded; G.State.AddRep("militia", 6); G.State.P.Money += 800; GameWorld.I.Notify("The militia will collect him. +800 ₽ bounty.", false); }),
        });
    }
}

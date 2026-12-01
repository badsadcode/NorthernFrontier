using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace NF;

public class LoreDoc { public string Id, Title, Text, Reveal, Mystery; public string[] Kinds; public int Stage; public bool Final; }

/// <summary>
/// Documents, letters and journals found in the world. Generic finds give flavour and sometimes point to another
/// place; mystery chains lead from place to place and end in something worth the walk. Placement is derived from
/// the world seed, so every save of the same world shares the same stories in the same places.
/// </summary>
public static class Lore
{
    public static Dictionary<string, LoreDoc> Docs = new();
    static readonly Dictionary<int, List<string>> _poiDocs = new();   // poi id -> mystery docs placed there
    static readonly Dictionary<string, int> _docPoi = new();          // mystery doc -> poi
    public static readonly Dictionary<string, (string title, string hint)> Mysteries = new()
    {
        ["zarya"] = ("The Last Shift at Zarya", "A miners' payroll vanished when a mine flooded on Iron Ridge."),
        ["vostok"] = ("The Silence of Vostok", "A weather station's crew walked off into the highlands."),
        ["ledger"] = ("The Jackals' Ledger", "A stolen Cooperative payroll, moved from hiding place to hiding place."),
        ["anfisa"] = ("Anfisa's Letters", "A fisherman, his wife, and forty years of waiting."),
        ["stag"] = ("The Royal Stag", "Talk of a great red deer in the Southern Taiga."),
        ["blackwolf"] = ("The Black Wolf", "A black wolf leads the Black Pine pack."),
        ["ivan"] = ("Ivan the Grey", "An old silver-backed bear on Iron Ridge."),
    };
    static readonly Dictionary<string, Vector2> Anchors = new()
    {
        ["zarya"] = new(3400, 5200), ["vostok"] = new(13600, 5600), ["ledger"] = new(12800, 12800), ["anfisa"] = new(3000, 10600),
        ["stag"] = new(5200, 13600), ["blackwolf"] = new(12800, 13000), ["ivan"] = new(3400, 5600),
    };

    public static void Load(WorldMap w)
    {
        if (Docs.Count > 0 && _docPoi.Count > 0) return;
        using var f = FileAccess.Open("res://data/lore.json", FileAccess.ModeFlags.Read);
        foreach (var d in JsonSerializer.Deserialize<List<LoreDoc>>(f.GetAsText(), new JsonSerializerOptions { IncludeFields = true, PropertyNameCaseInsensitive = true })) Docs[d.Id] = d;
        // place mystery chains
        foreach (var (mid, anchor) in Anchors)
        {
            var chain = Docs.Values.Where(d => d.Mystery == mid).OrderBy(d => d.Stage).ToList();
            Vector2 at = anchor; var used = new HashSet<int>();
            foreach (var doc in chain)
            {
                var kinds = doc.Kinds.Select(k => Enum.TryParse<PoiKind>(k, out var pk) ? pk : PoiKind.Landmark).ToList();
                var poi = w.Pois.Where(p => kinds.Contains(p.Kind) && !used.Contains(p.Id) && !_poiDocs.ContainsKey(p.Id))
                                .OrderBy(p => (new Vector2(p.X, p.Z) - at).Length()).FirstOrDefault();
                if (poi == null) break;
                used.Add(poi.Id);
                _docPoi[doc.Id] = poi.Id;
                if (!_poiDocs.TryGetValue(poi.Id, out var l)) _poiDocs[poi.Id] = l = new();
                l.Add(doc.Id);
                at = new Vector2(poi.X, poi.Z);
            }
        }
    }

    /// <summary>Documents to place at a POI, one per note spot (mystery docs first).</summary>
    public static List<string> DocsFor(Poi p, int spots)
    {
        var res = new List<string>();
        if (_poiDocs.TryGetValue(p.Id, out var m)) res.AddRange(m);
        var kind = p.Kind.ToString();
        var pool = Docs.Values.Where(d => d.Mystery == null && d.Kinds.Contains(kind)).ToList();
        var r = new Rng(p.Seed ^ 0x51ED);
        for (int i = res.Count; i < spots && pool.Count > 0; i++)
        {
            if (!r.Chance(0.75f)) continue;
            var d = r.Pick(pool); pool.Remove(d); res.Add(d.Id);
        }
        return res;
    }
    public static bool HasMystery(int poiId) => _poiDocs.ContainsKey(poiId);

    /// <summary>Read a document: journal, map reveals, mystery progress and rewards.</summary>
    public static string Read(string docId, Poi at)
    {
        if (!Docs.TryGetValue(docId, out var d)) return "";
        var st = G.State; var w = G.World;
        bool first = st.Lore.Add(docId);
        string extra = "";
        if (first)
        {
            st.Log($"Found: \"{d.Title}\"" + (at != null ? $" at {at.Name}." : "."), "lore");
            Skills.Gain("tracking", 1);
        }
        // reveal
        Poi reveal = null;
        if (d.Mystery != null)
        {
            var chain = Docs.Values.Where(x => x.Mystery == d.Mystery).OrderBy(x => x.Stage).ToList();
            var next = chain.FirstOrDefault(x => x.Stage == d.Stage + 1);
            if (next != null && _docPoi.TryGetValue(next.Id, out int pid)) reveal = w.Pois[pid];
            int prev = st.Mystery.TryGetValue(d.Mystery, out var s) ? s : 0;
            if (d.Stage > prev)
            {
                st.Mystery[d.Mystery] = d.Stage;
                var (title, _) = Mysteries[d.Mystery];
                st.Log($"{title}: {(d.Final ? "solved" : "a new lead")}.", "mystery");
                if (d.Final && first) extra = Reward(d.Mystery);
            }
            if (d.Mystery is "stag") st.Flags.Add("legend_hint_reddeer");
            if (d.Mystery is "blackwolf") st.Flags.Add("legend_hint_wolf");
            if (d.Mystery is "ivan") st.Flags.Add("legend_hint_bear");
        }
        else if (d.Reveal != null && Enum.TryParse<PoiKind>(d.Reveal, out var rk) && at != null)
        {
            reveal = w.Pois.Where(p => p.Kind == rk && !st.Known.Contains(p.Id) && !st.Discovered.Contains(p.Id)).OrderBy(p => (p.X - at.X) * (p.X - at.X) + (p.Z - at.Z) * (p.Z - at.Z)).FirstOrDefault();
        }
        if (reveal != null && st.Known.Add(reveal.Id)) extra += $"\n\nMarked on your map: {reveal.Name}.";
        Audio.Play("journal", -4);
        return extra;
    }

    static string Reward(string mystery)
    {
        var st = G.State;
        switch (mystery)
        {
            case "zarya": Inv.Add("coins_old", 6); Inv.Add("gold_ring", 2); Inv.Add("medal"); st.P.Money += 3000; return "\n\nYou take the gold. The families can't be found any more — but Rudny's chapel will get a new roof. (+3000 ₽, valuables)";
            case "vostok": Inv.Add("parka", 1, 0.9f); Inv.Add("valenki", 1, 0.9f); Inv.Add("magnum", 1, 0.85f); Inv.Add("ammo_300wm", 12); return "\n\nThe crate holds a down parka, felt boots and a magnum rifle in oiled cloth.";
            case "ledger": st.P.Money += 8000; st.AddRep("coop", 15); st.AddRep("jackals", -10); return "\n\nYou return the payroll to the Cooperative in spirit and keep a finder's share. (+8000 ₽, Cooperative reputation up)";
            case "anfisa": Inv.Add("gold_ring"); return "\n\nYou leave the ring where it is. Then, after a while, you take it — and promise yourself to come back with flowers in summer.";
        }
        return "";
    }
}

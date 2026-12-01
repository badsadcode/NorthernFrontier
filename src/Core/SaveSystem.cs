using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace NF;

/// <summary>JSON saves in user://saves. Multiple slots, plus quicksave and autosave.</summary>
public static class SaveSystem
{
    public const string Dir = "user://saves";
    static readonly JsonSerializerOptions Opt = new() { IncludeFields = true, WriteIndented = false };

    public class Meta { public string Slot, Name; public int Day; public string Season, Region; public double Play; public DateTime Saved; public int Money; }

    public static void Save(string slot)
    {
        var st = G.State; if (st == null) return;
        DirAccess.MakeDirRecursiveAbsolute(Dir);
        st.SlotName = slot; st.Saved = DateTime.Now;
        if (GameWorld.I?.Player != null) { var p = GameWorld.I.Player.GlobalPosition; st.P.X = p.X; st.P.Y = p.Y + 0.1f; st.P.Z = p.Z; st.P.Yaw = GameWorld.I.Player.Yaw; }
        GameWorld.I?.Dog?.Persist();
        GameWorld.I?.Vehicles?.Persist();
        try
        {
            string json = JsonSerializer.Serialize(st, Opt);
            using (var f = FileAccess.Open($"{Dir}/{slot}.json", FileAccess.ModeFlags.Write)) f.StoreString(json);
            var w = G.World;
            var meta = new Meta { Slot = slot, Name = st.CharName, Day = st.Day, Season = Climate.SeasonNames[(int)Climate.SeasonOf(Climate.YearF(st.Minutes, st.SeasonDays))], Region = w != null ? RegionInfo.Get(w.RegionAt(st.P.X, st.P.Z)).Name : "", Play = st.PlaySeconds, Saved = st.Saved, Money = st.P.Money };
            using (var f = FileAccess.Open($"{Dir}/{slot}.meta", FileAccess.ModeFlags.Write)) f.StoreString(JsonSerializer.Serialize(meta, Opt));
        }
        catch (Exception e) { GD.PushError($"[Save] {e}"); GameWorld.I?.Notify("Saving failed: " + e.Message, true); }
    }

    public static GameState Load(string slot)
    {
        using var f = FileAccess.Open($"{Dir}/{slot}.json", FileAccess.ModeFlags.Read);
        if (f == null) return null;
        try { return JsonSerializer.Deserialize<GameState>(f.GetAsText(), Opt); }
        catch (Exception e) { GD.PushError($"[Load] {e}"); return null; }
    }
    public static bool Exists(string slot) => FileAccess.FileExists($"{Dir}/{slot}.json");
    public static void Delete(string slot) { DirAccess.RemoveAbsolute($"{Dir}/{slot}.json"); DirAccess.RemoveAbsolute($"{Dir}/{slot}.meta"); }

    public static List<Meta> List()
    {
        var res = new List<Meta>();
        using var d = DirAccess.Open(Dir);
        if (d == null) return res;
        foreach (var file in d.GetFiles())
        {
            if (!file.EndsWith(".meta")) continue;
            using var f = FileAccess.Open($"{Dir}/{file}", FileAccess.ModeFlags.Read);
            try { var m = JsonSerializer.Deserialize<Meta>(f.GetAsText(), Opt); if (m != null && Exists(m.Slot)) res.Add(m); } catch { }
        }
        res.Sort((a, b) => b.Saved.CompareTo(a.Saved));
        return res;
    }
    public static string NewSlotName()
    {
        for (int i = 1; i < 100; i++) if (!Exists("slot" + i)) return "slot" + i;
        return "slot99";
    }
}

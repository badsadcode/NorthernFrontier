using System;
using System.Collections.Generic;
using System.Linq;

namespace NF;

/// <summary>Inventory rules on top of <see cref="PlayerState"/>: stacking, weight, equipment, clothing stats.</summary>
public static class Inv
{
    public static readonly string[] ClothSlots = { "head", "torso", "legs", "feet", "hands", "back" };
    public static readonly string[] WeaponSlots = { "primary", "secondary", "sidearm", "melee" };
    static PlayerState P => G.State.P;

    public static float UnitWeight(ItemStack s) { var d = Db.Item(s.Id); return s.Weight > 0 ? s.Weight : d?.Weight ?? 0.5f; }
    public static float StackWeight(ItemStack s) => UnitWeight(s) * s.Count;
    public static float Carried() => P.Inv.Sum(StackWeight) + P.Equip.Values.Sum(e => e == null ? 0 : StackWeight(e));
    public static float Capacity() => 20f + (P.Equip.TryGetValue("back", out var b) && b != null ? Db.Item(b.Id)?.Carry ?? 0 : 0) + Skills.Level("survival") * 0.5f;
    public static float LoadFactor() => Carried() / MathF.Max(1, Capacity());

    public static bool Stackable(ItemStack a, ItemStack b)
    {
        if (a.Id != b.Id) return false;
        var d = Db.Item(a.Id); if (d == null || d.Stack <= 1) return false;
        if (d.Variable) return MathF.Abs(UnitWeight(a) - UnitWeight(b)) < 0.001f && MathF.Abs(a.Cond - b.Cond) < 0.05f;
        return MathF.Abs(a.Cond - b.Cond) < 0.05f && a.Note == b.Note;
    }

    public static void AddTo(List<ItemStack> list, ItemStack s)
    {
        if (s == null || s.Count <= 0) return;
        var d = Db.Item(s.Id);
        int max = Math.Max(1, d?.Stack ?? 1);
        foreach (var e in list)
        {
            if (s.Count <= 0) break;
            if (!Stackable(e, s) || e.Count >= max) continue;
            int mv = Math.Min(max - e.Count, s.Count);
            e.Made = (e.Made * e.Count + s.Made * mv) / (e.Count + mv);
            e.Count += mv; s.Count -= mv;
        }
        while (s.Count > 0)
        {
            var n = s.Clone(); n.Count = Math.Min(max, s.Count); s.Count -= n.Count;
            if (n.Made == 0) n.Made = G.State?.Minutes ?? 0;
            list.Add(n);
        }
    }
    public static void Add(string id, int count = 1, float cond = 1f, float weight = 0, string note = null)
    {
        AddTo(P.Inv, new ItemStack(id, count) { Cond = cond, Weight = weight, Note = note, Made = G.State.Minutes });
    }
    public static int Count(string id) => P.Inv.Where(s => s.Id == id).Sum(s => s.Count);
    public static int CountIn(List<ItemStack> l, string id) => l.Where(s => s.Id == id).Sum(s => s.Count);
    public static bool Remove(string id, int count = 1) => RemoveFrom(P.Inv, id, count);
    public static bool RemoveFrom(List<ItemStack> l, string id, int count)
    {
        if (CountIn(l, id) < count) return false;
        for (int i = l.Count - 1; i >= 0 && count > 0; i--)
        {
            if (l[i].Id != id) continue;
            int t = Math.Min(count, l[i].Count); l[i].Count -= t; count -= t;
            if (l[i].Count <= 0) l.RemoveAt(i);
        }
        return true;
    }
    public static ItemStack FindTool(string tool) => P.Inv.Concat(P.Equip.Values.Where(e => e != null)).Where(s => Db.Item(s.Id)?.Tool == tool && s.Cond > 0).OrderByDescending(s => Db.Item(s.Id).Value).FirstOrDefault();
    public static bool HasTool(string tool) => FindTool(tool) != null;

    public static ItemStack Equipped(string slot) => P.Equip.TryGetValue(slot, out var s) ? s : null;

    public static string SlotFor(ItemStack s)
    {
        var d = Db.Item(s.Id); if (d == null) return null;
        if (d.Cat == "clothing") return d.Slot;
        var w = d.Weapon;
        if (w != null)
        {
            if (w.Kind == "pistol") return "sidearm";
            return Equipped("primary") == null ? "primary" : "secondary";
        }
        if (s.Id == "knife" || s.Id == "hatchet") return "melee";
        return null;
    }

    public static bool Equip(ItemStack s, string slot = null)
    {
        slot ??= SlotFor(s); if (slot == null) return false;
        P.Inv.Remove(s);
        if (P.Equip.TryGetValue(slot, out var old) && old != null) P.Inv.Add(old);
        P.Equip[slot] = s;
        return true;
    }
    public static void Unequip(string slot)
    {
        if (P.Equip.TryGetValue(slot, out var s) && s != null) { P.Inv.Add(s); P.Equip[slot] = null; }
        if (P.ActiveSlot == slot) P.ActiveSlot = "";
    }

    public static float Clothing(Func<ItemDef, float> f)
    {
        float t = 0;
        foreach (var slot in ClothSlots) { var s = Equipped(slot); var d = s == null ? null : Db.Item(s.Id); if (d != null) t += f(d) * (0.4f + 0.6f * s.Cond); }
        return t;
    }
    public static float Warmth() => Clothing(d => d.Warmth);
    public static float Camo() => Math.Clamp(Clothing(d => d.Camo), 0, 0.8f);
    public static float Noise() => Clothing(d => d.Noise);
    public static float Armor() => Math.Clamp(Clothing(d => d.Armor), 0, 0.6f);

    public static int Value(ItemStack s, float mult = 1f)
    {
        var d = Db.Item(s.Id); if (d == null) return 0;
        float v = d.Value;
        if (d.Variable) v *= UnitWeight(s);
        if (d.Cat == "hide" && s.Note == "cured") v *= 1.7f;
        if (d.Cat is "weapon" or "clothing" or "tool") v *= 0.35f + 0.65f * s.Cond;
        if (d.Spoil > 0) v *= M.Clamp01(s.Cond);
        return (int)MathF.Round(v * mult);
    }

    /// <summary>Food decays. Cond goes 1 → 0 over the item's spoil time (days).</summary>
    public static void Age(List<ItemStack> list, double minutes, float coldFactor)
    {
        foreach (var s in list)
        {
            var d = Db.Item(s.Id);
            if (d == null || d.Spoil <= 0) continue;
            s.Cond = MathF.Max(0, s.Cond - (float)(minutes / (d.Spoil * 1440.0)) * coldFactor);
        }
        list.RemoveAll(s => Db.Item(s.Id)?.Spoil > 0 && s.Cond <= 0.001f && Db.Item(s.Id).Cat != "hide");
    }

    public static string Describe(ItemStack s)
    {
        var d = Db.Item(s.Id); if (d == null) return s.Id;
        string n = d.Name;
        if (d.Variable) n += $" {UnitWeight(s):0.0} kg";
        if (d.Cat == "hide" && s.Note == "cured") n += " (cured)";
        if (s.Count > 1) n += $" ×{s.Count}";
        return n;
    }
}

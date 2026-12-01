using System;
using System.Collections.Generic;

namespace NF;

/// <summary>Lightweight practice-based skills. XP from doing; level 0..10 gives modest bonuses.</summary>
public static class Skills
{
    public static readonly string[] All = { "hunting", "tracking", "shooting", "fishing", "survival", "trading", "crafting" };
    public static readonly Dictionary<string, string> Desc = new()
    {
        ["hunting"] = "Cleaner harvests, more meat and better hides.",
        ["tracking"] = "Read tracks further and learn more from them.",
        ["shooting"] = "Steadier aim and faster recovery.",
        ["fishing"] = "Bites come sooner; fish fight less.",
        ["survival"] = "Slower hunger and cold, more carrying capacity.",
        ["trading"] = "Better prices with every merchant.",
        ["crafting"] = "Faster crafting, better repairs.",
    };
    public static float Xp(string s) => G.State.P.Skills.TryGetValue(s, out var v) ? v : 0;
    public static int Level(string s) => Math.Min(10, (int)MathF.Floor(MathF.Sqrt(Xp(s) / 25f)));
    public static float Frac(string s) { float x = Xp(s); int l = Level(s); if (l >= 10) return 1; float a = l * l * 25f, b = (l + 1) * (l + 1) * 25f; return (x - a) / (b - a); }
    public static event Action<string, int> LevelUp;
    public static void Gain(string s, float xp)
    {
        int before = Level(s);
        G.State.P.Skills[s] = Xp(s) + xp;
        int after = Level(s);
        if (after > before) LevelUp?.Invoke(s, after);
    }
}

using System;

namespace NF;

public class Faction { public string Id, Name, Blurb, Bodies; public string[] Weapons; public bool Hostile; }

/// <summary>Loosely organised groups. Reputation shifts with what you do: trade, contracts, who you shoot.</summary>
public static class Factions
{
    public static readonly Faction[] All =
    {
        new() { Id = "coop", Name = "Northern Settlements Cooperative", Blurb = "Villages pooling trade, transport and a little security.", Bodies = "villagers", Weapons = new[] { "izh43", "toz17" } },
        new() { Id = "hunters", Name = "Taiga Hunters Association", Blurb = "Professional hunters, guides and trappers. Respect earns better contracts.", Bodies = "hunters", Weapons = new[] { "mosin", "izh43", "sporter", "lever", "izh27" } },
        new() { Id = "timber", Name = "Northern Timber Company", Blurb = "Loggers, miners and company security. Pays well, asks few questions.", Bodies = "workers", Weapons = new[] { "pump", "sks", "izh43" } },
        new() { Id = "traders", Name = "Free Traders", Blurb = "Independent merchants and travelling suppliers.", Bodies = "villagers", Weapons = new[] { "pump", "makarov", "toz17" } },
        new() { Id = "militia", Name = "Frontier Militia", Blurb = "Local volunteers guarding roads and villages.", Bodies = "militia", Weapons = new[] { "ak", "sks", "mosin" } },
        new() { Id = "jackals", Name = "The Jackals", Blurb = "Organised criminals working out of abandoned settlements.", Bodies = "jackals", Weapons = new[] { "ak", "sawnoff", "pump", "ppsh", "makarov", "pipe_rifle", "tokarev" }, Hostile = true },
        new() { Id = "mercs", Name = "Mercenaries", Blurb = "Guns for hire. Sometimes hired by the Company, sometimes by the Jackals.", Bodies = "mercs", Weapons = new[] { "ak", "svd", "vepr", "kedr" } },
        new() { Id = "wanderers", Name = "Independent Wanderers", Blurb = "People who belong to nobody — like you.", Bodies = "hunters", Weapons = new[] { "mosin", "izh43", "lever" } },
    };
    public static Faction Get(string id) => Array.Find(All, f => f.Id == id) ?? All[^1];
    public static string Standing(float r) => r >= 60 ? "Honoured" : r >= 30 ? "Trusted" : r >= 10 ? "Friendly" : r > -10 ? "Neutral" : r > -40 ? "Unwelcome" : "Hated";
    /// <summary>Price multiplier from reputation (better standing = better prices).</summary>
    public static float PriceMul(string f) => 1f - Math.Clamp(G.State.RepOf(f), -50, 80) * 0.0025f;
    public static bool HostileToPlayer(string f) => f is "jackals" || f == "mercs" && G.State.RepOf("mercs") < -10 || G.State.RepOf(f) <= -40;
    static readonly string[] First = { "Ivan", "Pyotr", "Sergei", "Dmitri", "Alexei", "Nikolai", "Yuri", "Viktor", "Gennady", "Fyodor", "Anatoly", "Boris", "Oleg", "Vadim", "Ilya", "Kirill", "Roman", "Timur", "Anna", "Maria", "Olga", "Tatiana", "Svetlana", "Galina", "Lyudmila", "Irina", "Zinaida", "Polina", "Nadezhda", "Raisa" };
    static readonly string[] Last = { "Petrov", "Sokolov", "Volkov", "Kuznetsov", "Morozov", "Lebedev", "Kozlov", "Orlov", "Medvedev", "Zaitsev", "Belov", "Gromov", "Sorokin", "Karpov", "Fedorov", "Nikitin", "Zhukov", "Popov", "Ryabov", "Tikhonov" };
    static readonly string[] Nick = { "Scar", "the Tooth", "Grey", "Shorty", "the Bull", "Ghost", "Crow", "the Priest", "Lucky", "Hammer", "the Accountant", "Smiley" };
    public static string Name(Rng r, bool bandit = false)
    {
        string f = r.Pick(First), l = r.Pick(Last);
        if (f.EndsWith("a") && !l.EndsWith("a")) l += "a";
        return bandit && r.Chance(0.5f) ? $"{f} \"{r.Pick(Nick)}\"" : $"{f} {l}";
    }
}

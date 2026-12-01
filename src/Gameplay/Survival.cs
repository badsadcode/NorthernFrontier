using System;

namespace NF;

/// <summary>
/// Forgiving survival: hunger, thirst, energy, body warmth, bleeding and injury. Everything ticks in game minutes.
/// Warmth is "how warm you feel" (0 freezing .. 100 cosy); it moves toward a comfort target set by air temperature,
/// clothing, shelter, fire, wind and wetness.
/// </summary>
public static class Survival
{
    public struct Ctx { public float AirTemp, Wind; public bool Indoors, NearFire, InTent, Swimming, Running, Sleeping, Resting; public float Exertion; }
    public static float FeelsLike;
    public static float Comfort;

    public static float DiffMul => G.State.DiffSurvival switch { 0 => 0.6f, 2 => 1.45f, _ => 1f };

    public static void Tick(float min, Ctx c)
    {
        var P = G.State.P; var st = G.State;
        float dm = DiffMul;
        float surv = 1f - Skills.Level("survival") * 0.025f;
        float sleepMul = c.Sleeping ? 0.45f : 1f;
        P.Hunger = Math.Max(0, P.Hunger - min * 0.046f * dm * surv * sleepMul * (1 + c.Exertion * 0.6f));
        P.Thirst = Math.Max(0, P.Thirst - min * 0.07f * dm * surv * sleepMul * (1 + c.Exertion * 0.8f));
        if (c.Sleeping) P.Energy = Math.Min(100, P.Energy + min * (c.InTent || c.Indoors ? 0.22f : 0.15f));
        else if (c.Resting) P.Energy = Math.Min(100, P.Energy + min * 0.04f);
        else P.Energy = Math.Max(0, P.Energy - min * 0.055f * dm * (1 + c.Exertion * 1.5f));

        // warmth
        var wet = st.Weather.Wet;
        if (c.Indoors || c.InTent) wet = Math.Max(0, wet - min * 0.01f);
        if (c.NearFire) wet = Math.Max(0, wet - min * 0.03f);
        if (c.Swimming) wet = 1;
        st.Weather.Wet = wet;
        float clothes = Inv.Warmth();
        float feels = c.AirTemp + clothes * 0.75f + (c.Indoors ? 12 : c.InTent ? 9 : 0) + (c.NearFire ? 22 : 0) - wet * 9 - c.Wind * (c.Indoors ? 0 : 7) + c.Exertion * 4 - (c.Swimming ? 18 : 0);
        if (c.Sleeping && !c.Indoors && !c.InTent && Inv.HasTool("bedroll")) feels += 10;
        FeelsLike = feels;
        Comfort = feels;
        if (feels >= 14) P.Warmth = Math.Min(100, P.Warmth + min * (0.6f + (feels - 14) * 0.05f));
        else P.Warmth = Math.Max(0, P.Warmth - min * (14 - feels) * 0.02f * dm);

        // health
        float drain = 0;
        if (P.Hunger <= 0) drain += 0.06f;
        if (P.Thirst <= 0) drain += 0.1f;
        if (P.Warmth <= 0) drain += 0.15f;
        if (P.Energy <= 0) drain += 0.03f;
        if (P.Bleeding > 0) { drain += P.Bleeding * 0.8f; P.Bleeding = Math.Max(0, P.Bleeding - min * 0.004f); }
        P.Health -= drain * min * dm;
        bool ok = P.Hunger > 20 && P.Thirst > 20 && P.Warmth > 25 && P.Bleeding <= 0;
        if (ok) P.Health = Math.Min(100, P.Health + min * (c.Sleeping ? 0.12f : 0.03f) * (1 - P.Injury * 0.5f));
        if (P.Injury > 0 && (c.Sleeping || c.Resting)) P.Injury = Math.Max(0, P.Injury - min * 0.0012f);
    }

    public static string Status(float v, string[] words) => v > 75 ? words[0] : v > 45 ? words[1] : v > 20 ? words[2] : words[3];

    /// <summary>Eat or drink an item. Returns a message.</summary>
    public static string Consume(ItemStack s)
    {
        var d = Db.Item(s.Id); var P = G.State.P;
        if (d == null) return "";
        if (s.Id == "dog_food") return "That's for the dog.";
        float q = d.Spoil > 0 ? Math.Max(0.3f, s.Cond) : 1;
        float scale = d.Variable ? Math.Clamp(Inv.UnitWeight(s), 0.2f, 1.2f) : 1;
        P.Hunger = Math.Clamp(P.Hunger + d.Food * q * scale, 0, 100);
        P.Thirst = Math.Clamp(P.Thirst + d.Water * q, 0, 100);
        P.Energy = Math.Clamp(P.Energy + d.Energy, 0, 100);
        P.Warmth = Math.Clamp(P.Warmth + d.Warm, 0, 100);
        if (d.Heal > 0) P.Health = Math.Min(100, P.Health + d.Heal);
        string msg = $"{(d.Cat == "drink" ? "Drank" : "Ate")} {d.Name}.";
        if (d.Raw && d.Cat != "drink")
        {
            if (new Rng((uint)(G.State.Minutes * 13)).Chance(0.35f * DiffMul)) { P.Health -= 12; P.Hunger = Math.Max(0, P.Hunger - 15); msg += " Your stomach turns."; }
        }
        if (s.Id == "dirty_water" && new Rng((uint)(G.State.Minutes * 7)).Chance(0.3f * DiffMul)) { P.Health -= 8; msg += " It tasted of mud. You feel sick."; }
        if (d.Spoil > 0 && s.Cond < 0.25f) { P.Health -= 10; msg += " It had gone off."; }
        if (d.Booze) msg += " Warm inside. Briefly.";
        Inv.Remove(s.Id == null ? "" : s.Id, 0);
        s.Count--;
        if (s.Count <= 0) { P.Inv.Remove(s); }
        Audio.Play(d.Cat == "drink" ? "drink" : "eat", -4);
        return msg;
    }

    public static string Treat(ItemStack s)
    {
        var d = Db.Item(s.Id); var P = G.State.P;
        if (d == null) return "";
        P.Health = Math.Min(100, P.Health + d.Heal);
        if (d.StopBleed) P.Bleeding = 0;
        P.Injury = Math.Max(0, P.Injury - d.CureAmt);
        s.Count--; if (s.Count <= 0) P.Inv.Remove(s);
        Audio.Play("zipper", -6);
        return $"Used {d.Name}.";
    }
}

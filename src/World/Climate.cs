using System;
using Godot;

namespace NF;

public enum Season { Summer, Autumn, Winter, Spring }
public enum WeatherKind { Clear, Cloudy, Overcast, Rain, Snow, Fog, Windy, Storm, Blizzard }

/// <summary>Pure functions of game time: seasons, daylight, weather presets, temperature.</summary>
public static class Climate
{
    public static readonly string[] WeatherNames = { "Clear", "Partly cloudy", "Overcast", "Rain", "Snowfall", "Fog", "Strong wind", "Thunderstorm", "Blizzard" };
    public static readonly string[] SeasonNames = { "Summer", "Autumn", "Winter", "Spring" };

    /// <summary>Position in the year in season units, 0..4 (0 = start of summer).</summary>
    public static float YearF(double minutes, int seasonDays) => (float)((minutes / 1440.0 / seasonDays + 0.35) % 4.0);
    public static Season SeasonOf(float yf) => (Season)((int)yf % 4);

    public static float DaylightHours(float yf) => 12f + 6.5f * MathF.Cos(MathF.Tau * (yf - 0.5f) / 4f);
    public static float NoonElevation(float yf) => (31f + 22f * MathF.Cos(MathF.Tau * (yf - 0.5f) / 4f)) * MathF.PI / 180f;

    /// <summary>Unit vector toward the sun. North is -Z; the sun rises east (+X), noon in the south (+Z).</summary>
    public static Vector3 SunDir(float hour, float yf, out float elevNorm)
    {
        float phi = MathF.Tau * (hour - 12f) / 24f;
        float phi0 = MathF.PI * DaylightHours(yf) / 24f;
        elevNorm = (MathF.Cos(phi) - MathF.Cos(phi0)) / (1f - MathF.Cos(phi0));
        float e = NoonElevation(yf) * MathF.Max(elevNorm, -0.6f);
        return new Vector3(-MathF.Sin(phi) * MathF.Cos(e), MathF.Sin(e), MathF.Cos(phi) * MathF.Cos(e)).Normalized();
    }

    public static float SnowCover(float yf) => M.SmoothStep(1.8f, 2.12f, yf) * (1f - M.SmoothStep(3.15f, 3.55f, yf));
    public static float IceCover(float yf) => M.SmoothStep(2.05f, 2.3f, yf) * (1f - M.SmoothStep(3.05f, 3.3f, yf));
    public static float LeafCut(float yf) => yf > 1.92f && yf < 3.2f ? 1f : 0f;
    public static Color LeafTint(float yf)
    {
        float autumn = M.SmoothStep(1.05f, 1.45f, yf) * (1f - M.SmoothStep(1.9f, 2.0f, yf));
        float spring = M.SmoothStep(3.15f, 3.3f, yf) * (1f - M.SmoothStep(3.7f, 3.95f, yf));
        var c = new Color(1, 1, 1).Lerp(new Color(1.55f, 1.12f, 0.42f), autumn);
        return c.Lerp(new Color(0.95f, 1.12f, 0.85f), spring);
    }
    public static Color GrassTint(float yf)
    {
        float autumn = M.SmoothStep(1.0f, 1.6f, yf) * (1f - M.SmoothStep(3.3f, 3.5f, yf));
        float spring = M.SmoothStep(3.3f, 3.5f, yf) * (1f - M.SmoothStep(3.85f, 4f, yf));
        float summer = 1f - autumn - spring;
        return new Color(1, 1, 1) * summer + new Color(1.3f, 1.05f, 0.62f) * autumn + new Color(0.92f, 1.08f, 0.9f) * spring;
    }

    /// <summary>Base air temperature °C at sea-ish level for this time (before weather, region, altitude).</summary>
    public static float BaseTemp(float yf, float hour)
    {
        float seasonal = 4f + 13f * MathF.Cos(MathF.Tau * (yf - 0.55f) / 4f);  // summer ~+17, winter ~-9
        float diurnal = 4.5f * MathF.Cos(MathF.Tau * (hour - 15f) / 24f);
        return seasonal + diurnal;
    }

    public struct Preset { public float Cloud, Fog, Rain, Snow, Wind, Dark, TempMod; }
    public static Preset Get(WeatherKind k) => k switch
    {
        WeatherKind.Clear => new Preset { Cloud = 0.08f, Fog = 0.1f, Wind = 0.25f, TempMod = 1 },
        WeatherKind.Cloudy => new Preset { Cloud = 0.45f, Fog = 0.15f, Wind = 0.35f },
        WeatherKind.Overcast => new Preset { Cloud = 0.85f, Fog = 0.3f, Wind = 0.4f, Dark = 0.25f, TempMod = -1 },
        WeatherKind.Rain => new Preset { Cloud = 0.95f, Fog = 0.45f, Rain = 0.8f, Wind = 0.5f, Dark = 0.4f, TempMod = -3 },
        WeatherKind.Snow => new Preset { Cloud = 0.92f, Fog = 0.5f, Snow = 0.7f, Wind = 0.35f, Dark = 0.3f, TempMod = -2 },
        WeatherKind.Fog => new Preset { Cloud = 0.7f, Fog = 1f, Wind = 0.05f, Dark = 0.2f, TempMod = -1 },
        WeatherKind.Windy => new Preset { Cloud = 0.5f, Fog = 0.15f, Wind = 1f, Dark = 0.1f, TempMod = -4 },
        WeatherKind.Storm => new Preset { Cloud = 1f, Fog = 0.55f, Rain = 1f, Wind = 0.9f, Dark = 0.6f, TempMod = -4 },
        WeatherKind.Blizzard => new Preset { Cloud = 1f, Fog = 0.95f, Snow = 1f, Wind = 1f, Dark = 0.5f, TempMod = -9 },
        _ => default,
    };
    public static Preset Mix(Preset a, Preset b, float t) => new()
    {
        Cloud = M.Lerp(a.Cloud, b.Cloud, t), Fog = M.Lerp(a.Fog, b.Fog, t), Rain = M.Lerp(a.Rain, b.Rain, t), Snow = M.Lerp(a.Snow, b.Snow, t),
        Wind = M.Lerp(a.Wind, b.Wind, t), Dark = M.Lerp(a.Dark, b.Dark, t), TempMod = M.Lerp(a.TempMod, b.TempMod, t)
    };

    /// <summary>Pick the next weather for the season (Markov-ish, with persistence).</summary>
    public static WeatherKind Roll(Season s, WeatherKind cur, Rng r)
    {
        (WeatherKind, float)[] t = s switch
        {
            Season.Summer => new[] { (WeatherKind.Clear, 5f), (WeatherKind.Cloudy, 4f), (WeatherKind.Overcast, 1.5f), (WeatherKind.Rain, 1.5f), (WeatherKind.Fog, 0.8f), (WeatherKind.Windy, 0.7f), (WeatherKind.Storm, 0.7f) },
            Season.Autumn => new[] { (WeatherKind.Clear, 2f), (WeatherKind.Cloudy, 3f), (WeatherKind.Overcast, 3f), (WeatherKind.Rain, 3f), (WeatherKind.Fog, 2f), (WeatherKind.Windy, 1.5f), (WeatherKind.Snow, 0.6f), (WeatherKind.Storm, 0.4f) },
            Season.Winter => new[] { (WeatherKind.Clear, 3f), (WeatherKind.Cloudy, 2.5f), (WeatherKind.Overcast, 2.5f), (WeatherKind.Snow, 3f), (WeatherKind.Fog, 1f), (WeatherKind.Windy, 1.2f), (WeatherKind.Blizzard, 0.8f) },
            _ => new[] { (WeatherKind.Clear, 3f), (WeatherKind.Cloudy, 3f), (WeatherKind.Overcast, 2f), (WeatherKind.Rain, 2.5f), (WeatherKind.Fog, 1.5f), (WeatherKind.Snow, 0.6f), (WeatherKind.Windy, 1f) },
        };
        if (r.Chance(0.3f)) return cur;
        return r.Weighted(t);
    }
}

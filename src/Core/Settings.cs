using System;
using Godot;

namespace NF;

/// <summary>Player settings persisted in user://settings.cfg.</summary>
public static class Settings
{
    public static int TrailMode = 1, HudCompass = 0, Quality = 1, FpsLimit = 60, WindowMode = 0, TimeSpeed = 1, AutosaveMinutes = 10;
    public static bool FogOfWar = true, VSync = true, InvertY, PauseInMenus = true, PauseOnFocusLoss = true, MusicOn = true, ShowHints = true;
    public static float Fov = 72, MouseSens = 1f, RenderScale = 1f;
    public static float VolMaster = 0.85f, VolMusic = 0.5f, VolSfx = 0.9f, VolAmb = 0.8f, VolUi = 0.7f;
    public static readonly float[] TimeSpeeds = { 0.2f, 0.4f, 0.8f, 1.6f };
    public static readonly string[] TimeSpeedNames = { "Slow (1 day = 2 hours)", "Normal (1 day = 1 hour)", "Fast (1 day = 30 min)", "Very fast (1 day = 15 min)" };
    const string Path = "user://settings.cfg";

    public static void Load()
    {
        var c = new ConfigFile();
        if (c.Load(Path) != Error.Ok) { ApplyGlobal(); return; }
        Quality = (int)c.GetValue("gfx", "quality", Quality); FpsLimit = (int)c.GetValue("gfx", "fps", FpsLimit); WindowMode = (int)c.GetValue("gfx", "window", WindowMode);
        VSync = (bool)c.GetValue("gfx", "vsync", VSync); Fov = (float)c.GetValue("gfx", "fov", Fov); RenderScale = (float)c.GetValue("gfx", "scale", RenderScale);
        MouseSens = (float)c.GetValue("input", "sens", MouseSens); InvertY = (bool)c.GetValue("input", "invert", InvertY);
        VolMaster = (float)c.GetValue("audio", "master", VolMaster); VolMusic = (float)c.GetValue("audio", "music", VolMusic); VolSfx = (float)c.GetValue("audio", "sfx", VolSfx);
        VolAmb = (float)c.GetValue("audio", "amb", VolAmb); VolUi = (float)c.GetValue("audio", "ui", VolUi); MusicOn = (bool)c.GetValue("audio", "music_on", MusicOn);
        PauseInMenus = (bool)c.GetValue("game", "pause_menus", PauseInMenus); PauseOnFocusLoss = (bool)c.GetValue("game", "pause_focus", PauseOnFocusLoss);
        AutosaveMinutes = (int)c.GetValue("game", "autosave", AutosaveMinutes); TimeSpeed = (int)c.GetValue("game", "time", TimeSpeed); ShowHints = (bool)c.GetValue("game", "hints", ShowHints);
        HudCompass = (int)c.GetValue("game", "hud_compass", HudCompass);
        TrailMode = (int)c.GetValue("game", "trail", TrailMode); FogOfWar = (bool)c.GetValue("game", "fog", FogOfWar);
        ApplyGlobal();
    }
    public static void Save()
    {
        var c = new ConfigFile();
        c.SetValue("gfx", "quality", Quality); c.SetValue("gfx", "fps", FpsLimit); c.SetValue("gfx", "window", WindowMode); c.SetValue("gfx", "vsync", VSync); c.SetValue("gfx", "fov", Fov); c.SetValue("gfx", "scale", RenderScale);
        c.SetValue("input", "sens", MouseSens); c.SetValue("input", "invert", InvertY);
        c.SetValue("audio", "master", VolMaster); c.SetValue("audio", "music", VolMusic); c.SetValue("audio", "sfx", VolSfx); c.SetValue("audio", "amb", VolAmb); c.SetValue("audio", "ui", VolUi); c.SetValue("audio", "music_on", MusicOn);
        c.SetValue("game", "pause_menus", PauseInMenus); c.SetValue("game", "pause_focus", PauseOnFocusLoss); c.SetValue("game", "autosave", AutosaveMinutes); c.SetValue("game", "time", TimeSpeed); c.SetValue("game", "hints", ShowHints); c.SetValue("game", "hud_compass", HudCompass); c.SetValue("game", "trail", TrailMode); c.SetValue("game", "fog", FogOfWar);
        c.Save(Path);
    }

    public static void ApplyGlobal()
    {
        if (DisplayServer.GetName() != "headless")
        {
            var mode = WindowMode switch { 1 => DisplayServer.WindowMode.Fullscreen, 2 => DisplayServer.WindowMode.ExclusiveFullscreen, _ => DisplayServer.WindowMode.Windowed };
            if (WindowMode == 1) { DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, true); }
            else DisplayServer.WindowSetFlag(DisplayServer.WindowFlags.Borderless, false);
            if (DisplayServer.WindowGetMode() != mode) DisplayServer.WindowSetMode(mode);
            DisplayServer.WindowSetVsyncMode(VSync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        }
        Engine.MaxFps = FpsLimit;
        Audio.SetBusVolume("Master", VolMaster); Audio.SetBusVolume("Music", VolMusic); Audio.SetBusVolume("Sfx", VolSfx); Audio.SetBusVolume("Ambience", VolAmb); Audio.SetBusVolume("Ui", VolUi);
        Audio.MusicEnabled = MusicOn;
        var vp = (Engine.GetMainLoop() as SceneTree)?.Root;
        if (vp != null) vp.Scaling3DScale = RenderScale;
    }

    /// <summary>Forward+ features per preset: Low = plain, Medium = SSAO + glow + light shafts, High = + SSIL, longer shadows.</summary>
    static void ApplyGraphics(GameWorld g)
    {
        var e = g.Sky.Env.Environment; var sun = g.Sky.Sun;
        e.SsaoEnabled = Quality >= 1;
        e.SsilEnabled = Quality >= 1;   // bounce light: sunlit ground warms the shade around it
        e.GlowEnabled = Quality >= 1;
        e.VolumetricFogEnabled = Quality >= 1;
        g.Sky.GodRays = Quality >= 1;
        g.Sky.VolumetricClouds = Quality >= 1 && !Main.DevFlatClouds;
        g.Water?.SetQuality(Quality);
        if (g.Water != null && Main.DevNoWater) g.Water.Visible = false;   // ray-marched clouds (JustBad); Low keeps the flat deck
        g.Sky.PostEnabled = true;
        sun.DirectionalShadowMode = Quality == 0 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Parallel4Splits;
        RenderingServer.EnvironmentSetVolumetricFogVolumeSize(Quality >= 2 ? 128 : 64, Quality >= 2 ? 96 : 64);
        RenderingServer.EnvironmentSetSsaoQuality(Quality >= 2 ? RenderingServer.EnvironmentSsaoQuality.High : RenderingServer.EnvironmentSsaoQuality.Medium, true, 0.5f, 2, 50, 300);
        RenderingServer.DirectionalShadowAtlasSetSize(Quality >= 2 ? 8192 : 4096, true);
    }

    public static void Apply(GameWorld g)
    {
        ApplyGlobal();
        if (g == null) return;
        g.Terrain.SetQuality(Quality);
        (g.Terrain.Band0, g.Terrain.Band1, g.Terrain.ShadowsMidTrees) = Quality switch { 0 => (20f, 70f, false), 2 => (55f, 160f, true), _ => (38f, 115f, true) };
        g.Sky.Quality = Quality == 0 ? 0.5f : 1f;
        g.Sky.Sun.DirectionalShadowMaxDistance = Quality switch { 0 => 60, 2 => 260, _ => 160 };
        g.Sky.Sun.ShadowEnabled = Quality > 0;
        ApplyGraphics(g);
        g.Structures.PoiRange = Quality == 0 ? 400 : Quality == 2 ? 650 : 520;
        g.Wildlife.TargetGroups = Quality == 0 ? 10 : 13;
        g.GameMinutesPerSecond = TimeSpeeds[Math.Clamp(TimeSpeed, 0, TimeSpeeds.Length - 1)];
        if (g.Player != null) { g.Player.Fov = Fov; g.Player.MouseSens = 0.0025f * MouseSens; g.Player.InvertY = InvertY; }
    }
}

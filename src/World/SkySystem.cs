using System;
using Godot;

namespace NF;

/// <summary>
/// Owns the WorldEnvironment, sun, moon and precipitation. Advances weather in game time and exposes the
/// current conditions (temperature, wind, rain...) for survival, animals, sound and fishing.
/// </summary>
public partial class SkySystem : Node3D
{
    public WorldEnvironment Env;
    public DirectionalLight3D Sun, Moon;
    ShaderMaterial _sky;
    GpuParticles3D _rain, _snow;
    ShaderMaterial _rainMat, _snowMat;
    public Climate.Preset Now;
    public float YearF, Hour, Daylight, Night;
    public Season Season;
    public Vector3 SunDirection;
    public float Temperature;     // air °C at the player (before shelter)
    public Vector2 WindDir = new(1, 0);
    public float Aurora;
    float _flash; double _nextFlash;
    public event Action<float> Lightning; // distance m
    float _cloudTime;
    public float Quality = 1;
    Vector3 _sunApplied;

    public void Init()
    {
        _sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky, RadianceSize = Sky.RadianceSizeEnum.Size64, ProcessMode = Sky.ProcessModeEnum.Realtime },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightSkyContribution = 0.6f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            TonemapExposure = 1.0f,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogDensity = 0.0003f,
            FogSkyAffect = 0.35f,
            FogSunScatter = 0.15f,
            GlowEnabled = false,
        };
        Env = new WorldEnvironment { Environment = env };
        AddChild(Env);
        Sun = new DirectionalLight3D
        {
            ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, DirectionalShadowMaxDistance = 140f,
            ShadowBias = 0.06f, ShadowNormalBias = 2.2f, LightAngularDistance = 0.5f, Name = "Sun", DirectionalShadowBlendSplits = true
        };
        AddChild(Sun);
        Moon = new DirectionalLight3D { ShadowEnabled = false, LightColor = new Color(0.55f, 0.62f, 0.8f), LightEnergy = 0.12f, Name = "Moon", SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly };
        AddChild(Moon);
        _rain = MakePrecip(true); _snow = MakePrecip(false);
    }

    GpuParticles3D MakePrecip(bool rain)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/precip.gdshader") };
        mat.SetShaderParameter("stretch", rain ? 8f : 1f);
        mat.SetShaderParameter("tint", rain ? new Color(0.75f, 0.8f, 0.88f, 0.35f) : new Color(0.95f, 0.96f, 1f, 0.85f));
        var quad = new QuadMesh { Size = rain ? new Vector2(0.02f, 0.12f) : new Vector2(0.06f, 0.06f), Material = mat };
        var pm = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(22, 1, 22),
            Direction = new Vector3(0, -1, 0), Spread = rain ? 3 : 25,
            InitialVelocityMin = rain ? 14 : 1.2f, InitialVelocityMax = rain ? 17 : 2.2f,
            Gravity = rain ? new Vector3(0, -6, 0) : new Vector3(0, -0.4f, 0),
            TurbulenceEnabled = !rain, TurbulenceNoiseStrength = 0.6f, TurbulenceNoiseScale = 3f,
        };
        var p = new GpuParticles3D
        {
            Amount = rain ? 3500 : 2600, Lifetime = rain ? 1.4f : 9f, ProcessMaterial = pm, DrawPass1 = quad, Preprocess = rain ? 1 : 6,
            VisibilityAabb = new Aabb(new Vector3(-40, -60, -40), new Vector3(80, 80, 80)), Emitting = false, LocalCoords = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = rain ? "Rain" : "Snow",
        };
        AddChild(p);
        if (rain) _rainMat = mat; else _snowMat = mat;
        return p;
    }

    /// <summary>Advance weather (game minutes elapsed) and update visuals. Call every frame.</summary>
    public void Tick(GameState st, double gameMinutesDelta, Vector3 camPos, float camHeightAboveGround, float regionCold, bool indoors)
    {
        YearF = Climate.YearF(st.Minutes, st.SeasonDays);
        Season = Climate.SeasonOf(YearF);
        Hour = st.HourF;
        var ws = st.Weather;
        // weather state machine
        if (st.Minutes >= ws.Until)
        {
            var r = new Rng((uint)(st.Minutes * 7 + 13));
            ws.Kind = ws.Next;
            var next = Climate.Roll(Season, (WeatherKind)ws.Kind, r);
            // snow only when it's cold enough; rain when it's warm enough
            float t0 = Climate.BaseTemp(YearF, Hour);
            if (next == WeatherKind.Rain && t0 < -1) next = WeatherKind.Snow;
            if (next == WeatherKind.Storm && t0 < 4) next = WeatherKind.Overcast;
            if ((next == WeatherKind.Snow || next == WeatherKind.Blizzard) && t0 > 5) next = WeatherKind.Rain;
            ws.Next = (int)next; ws.Blend = 0;
            ws.Until = st.Minutes + r.Range(150f, 520f);
        }
        ws.Blend = (float)Math.Min(1, ws.Blend + gameMinutesDelta / 45.0);
        Now = Climate.Mix(Climate.Get((WeatherKind)ws.Kind), Climate.Get((WeatherKind)ws.Next), M.SmoothStep(0, 1, ws.Blend));
        // wind direction drifts slowly
        float wa = Noise.Perlin((float)(st.Minutes / 600.0), 0.5f, 99) * MathF.PI * 1.5f;
        WindDir = new Vector2(MathF.Cos(wa), MathF.Sin(wa));

        float tempBase = Climate.BaseTemp(YearF, Hour) + Now.TempMod - regionCold - MathF.Max(0, camPos.Y - 80f) * 0.0065f - Now.Wind * 2f;
        Temperature = tempBase;
        // snow accumulates while it snows, melts above freezing
        float dt = (float)gameMinutesDelta;
        ws.SnowAccum = M.Clamp01(ws.SnowAccum + (Now.Snow * 0.003f - (Temperature > 1 ? 0.0012f * (Temperature - 1) : 0)) * dt);
        ws.Wet = M.Clamp01(ws.Wet + (Now.Rain * 0.01f - 0.0025f) * dt);

        // sun & sky
        SunDirection = Climate.SunDir(Hour, YearF, out float en);
        Daylight = M.SmoothStep(-0.18f, 0.25f, en);
        Night = 1f - M.SmoothStep(-0.25f, 0.02f, en);
        float golden = M.SmoothStep(0.45f, 0.0f, en) * M.SmoothStep(-0.2f, 0.05f, en);
        float dark = Now.Dark;
        var dayZen = new Color(0.27f, 0.47f, 0.78f).Lerp(new Color(0.5f, 0.53f, 0.56f), Now.Cloud * 0.85f);
        var dayHor = new Color(0.72f, 0.8f, 0.88f).Lerp(new Color(0.68f, 0.7f, 0.72f), Now.Cloud * 0.8f);
        var nightZen = new Color(0.012f, 0.02f, 0.045f); var nightHor = new Color(0.05f, 0.065f, 0.1f);
        var zen = nightZen.Lerp(dayZen, Daylight); var hor = nightHor.Lerp(dayHor, Daylight);
        hor = hor.Lerp(new Color(0.98f, 0.58f, 0.32f), golden * (1 - Now.Cloud * 0.7f) * 0.85f);
        zen = zen.Lerp(new Color(0.35f, 0.38f, 0.6f), golden * 0.3f);
        zen = zen.Darkened(dark * 0.5f); hor = hor.Darkened(dark * 0.4f);
        var sunCol = new Color(1f, 0.93f, 0.8f).Lerp(new Color(1f, 0.55f, 0.28f), golden);
        // aurora: clear cold nights, more likely in winter and late autumn
        float aurBase = Season == Season.Winter ? 0.9f : Season == Season.Autumn ? 0.5f : Season == Season.Spring ? 0.35f : 0.12f;
        float nightRoll = Hash.F(st.Day, 3, 77);
        Aurora = nightRoll < aurBase ? M.Clamp01(0.4f + 0.6f * Noise.Perlin((float)(st.Minutes / 90.0), 1.7f, 5)) * (1 - Now.Cloud) : 0;
        _cloudTime += (float)gameMinutesDelta * (0.5f + Now.Wind);
        _sky.SetShaderParameter("zenith", zen); _sky.SetShaderParameter("horizon", hor);
        _sky.SetShaderParameter("ground_col", hor.Darkened(0.5f));
        _sky.SetShaderParameter("sun_dir", SunDirection); _sky.SetShaderParameter("sun_col", sunCol);
        _sky.SetShaderParameter("moon_dir", (-SunDirection + new Vector3(0, 0.7f, 0)).Normalized());
        _sky.SetShaderParameter("night", Night); _sky.SetShaderParameter("clouds", Now.Cloud);
        _sky.SetShaderParameter("cloud_col", new Color(0.97f, 0.97f, 0.98f).Darkened(dark * 0.6f).Lerp(new Color(1f, 0.7f, 0.5f), golden * 0.5f));
        _sky.SetShaderParameter("aurora", Aurora); _sky.SetShaderParameter("haze", Now.Fog);
        _sky.SetShaderParameter("cloud_time", _cloudTime);

        Sun.Visible = SunDirection.Y > -0.05f;
        // move the shadow-casting sun in small steps: continuous tiny rotations make shadow edges shimmer
        if (Sun.Visible && (_sunApplied.AngleTo(SunDirection) > 0.0045f || _sunApplied == Vector3.Zero))
        {
            _sunApplied = SunDirection;
            Sun.LookAtFromPosition(Vector3.Zero, -SunDirection, MathF.Abs(SunDirection.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        }
        Sun.LightColor = sunCol;
        Sun.LightEnergy = M.SmoothStep(-0.05f, 0.25f, en) * (1.15f - Now.Cloud * 0.6f - dark * 0.3f);
        // hysteresis so shadows don't flick on and off while clouds hover around the threshold
        Sun.ShadowEnabled = Quality > 0 && Sun.LightEnergy > (Sun.ShadowEnabled ? 0.12f : 0.18f);
        var moonDir = (-SunDirection + new Vector3(0, 0.7f, 0)).Normalized();
        Moon.Visible = Night > 0.05f;
        if (Moon.Visible) Moon.LookAtFromPosition(Vector3.Zero, -moonDir, Vector3.Up);
        Moon.LightEnergy = 0.16f * Night * (1 - Now.Cloud * 0.7f) + Aurora * 0.08f;
        Moon.LightColor = new Color(0.55f, 0.62f, 0.8f).Lerp(new Color(0.4f, 0.9f, 0.6f), Aurora * 0.5f);

        var e = Env.Environment;
        float fogD = 0.00012f + Now.Fog * Now.Fog * 0.0065f + Now.Snow * 0.0025f + Now.Rain * 0.0008f;
        if (indoors) fogD *= 0.3f;
        e.FogDensity = fogD;
        var fogCol = hor.Lerp(new Color(0.62f, 0.64f, 0.66f).Darkened(1 - Daylight * 0.9f), M.Clamp01(Now.Fog * 1.2f));
        e.FogLightColor = fogCol;
        e.FogSunScatter = 0.2f * (1 - Now.Cloud);
        e.AmbientLightEnergy = M.Lerp(0.22f, 1.0f, Daylight) * (1f - dark * 0.35f);
        e.AmbientLightSkyContribution = 0.75f;
        e.TonemapExposure = M.Lerp(1.35f, 1.0f, Daylight);
        // lightning
        _flash = MathF.Max(0, _flash - (float)gameMinutesDelta * 3f);
        if ((WeatherKind)ws.Next == WeatherKind.Storm && ws.Blend > 0.6f && st.Minutes > _nextFlash)
        {
            var r = new Rng((uint)st.Minutes);
            _nextFlash = st.Minutes + r.Range(1.5f, 7f);
            _flash = 1f;
            Lightning?.Invoke(r.Range(300f, 3000f));
        }
        if (_flash > 0) e.AmbientLightEnergy += _flash * 2.5f;

        // precipitation follows the camera (and stays outside)
        _rain.GlobalPosition = camPos + new Vector3(0, 14, 0); _snow.GlobalPosition = camPos + new Vector3(0, 12, 0);
        _rain.Emitting = Now.Rain > 0.15f && !indoors; _snow.Emitting = Now.Snow > 0.15f && !indoors;
        _rain.AmountRatio = M.Clamp01(Now.Rain) * Quality; _snow.AmountRatio = M.Clamp01(Now.Snow) * Quality;
        var spm = (ParticleProcessMaterial)_snow.ProcessMaterial;
        spm.Gravity = new Vector3(WindDir.X * Now.Wind * 3f, -0.5f, WindDir.Y * Now.Wind * 3f);
        var rpm = (ParticleProcessMaterial)_rain.ProcessMaterial;
        rpm.Gravity = new Vector3(WindDir.X * Now.Wind * 2f, -6f, WindDir.Y * Now.Wind * 2f);
    }

    public Color HorizonColor => (Color)_sky.GetShaderParameter("horizon");
}

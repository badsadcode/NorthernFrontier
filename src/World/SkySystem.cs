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
    public float Aurora, Golden;   // Golden: low warm sun (0..1)
    float _flash; double _nextFlash;
    public event Action<float> Lightning; // distance m
    float _cloudTime;
    public float Quality = 1;
    Vector3 _sunApplied;
    public ShaderMaterial Post;   // full-screen grading pass (shaders/post.gdshader), attached to the player camera
    MeshInstance3D _postQuad;
    float _exposure = 1f, _mist;
    double _driftX, _driftZ, _cloudSecs;   // cloud drift (m) and churn clock (s), in doubles: wrapped before the shaders see them
    Color _horizon = new(0.7f, 0.8f, 0.9f);
    public bool VolumetricClouds = true;   // Medium/High; Low draws the flat deck
    public bool GodRays = true;

    public void Init()
    {
        _sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/sky.gdshader") };
        // JustBad's volumetric clouds: a 2D map (where cloud is, how tall) shared with the ground shadows, and 3D billows
        var cloudMap = CloudNoise3D.CloudMap();
        _sky.SetShaderParameter("cloud_tex", cloudMap);
        _sky.SetShaderParameter("cloud_noise", CloudNoise3D.Create());
        _sky.SetShaderParameter("cloud_fine_noise", CloudNoise3D.CreateDetail());
        RenderingServer.GlobalShaderParameterSet("cloud_noise_tex", cloudMap);
        var env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky, RadianceSize = Sky.RadianceSizeEnum.Size64, ProcessMode = Sky.ProcessModeEnum.Realtime },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightSkyContribution = 0.6f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.0f,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Exponential,
            FogDensity = 0.0003f,
            FogSkyAffect = 0.3f,
            FogSunScatter = 0.15f,
            FogAerialPerspective = 0.45f,
            // Forward+ extras (ignored by the Compatibility fallback); Settings.ApplyGraphics turns them on per preset
            SsaoEnabled = true, SsaoRadius = 1.6f, SsaoIntensity = 1.8f, SsaoPower = 1.6f, SsaoDetail = 0.6f, SsaoLightAffect = 0.2f, SsaoAOChannelAffect = 1f,
            SsilEnabled = false, SsilRadius = 5f, SsilIntensity = 0.6f,
            GlowEnabled = true, GlowIntensity = 0.32f, GlowBloom = 0.02f, GlowHdrThreshold = 1.3f, GlowHdrScale = 1.2f, GlowBlendMode = Godot.Environment.GlowBlendModeEnum.Additive,
            VolumetricFogEnabled = true, VolumetricFogDensity = 0.0012f, VolumetricFogAnisotropy = 0.6f, VolumetricFogLength = 220f,
            VolumetricFogDetailSpread = 2.2f, VolumetricFogAmbientInject = 0.6f, VolumetricFogSkyAffect = 0.3f, VolumetricFogTemporalReprojectionEnabled = true,
            AdjustmentEnabled = false,
        };
        Env = new WorldEnvironment { Environment = env };
        AddChild(Env);
        Sun = new DirectionalLight3D
        {
            ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits, DirectionalShadowMaxDistance = 140f,
            DirectionalShadowSplit1 = 0.06f, DirectionalShadowSplit2 = 0.18f, DirectionalShadowSplit3 = 0.45f,
            ShadowBias = 0.05f, ShadowNormalBias = 2.0f, LightAngularDistance = 0.6f, Name = "Sun", DirectionalShadowBlendSplits = true,
            LightVolumetricFogEnergy = 1.2f
        };
        AddChild(Sun);
        Moon = new DirectionalLight3D { ShadowEnabled = false, LightColor = new Color(0.55f, 0.62f, 0.8f), LightEnergy = 0.12f, Name = "Moon", SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly };
        AddChild(Moon);
        _rain = MakePrecip(true); _snow = MakePrecip(false);
        Post = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/post.gdshader"), RenderPriority = -128 };
    }

    /// <summary>Put the grading quad in front of a camera (call again when the camera changes).</summary>
    public void AttachPost(Camera3D cam)
    {
        if (_postQuad != null && IsInstanceValid(_postQuad)) _postQuad.QueueFree();
        _postQuad = new MeshInstance3D
        {
            Name = "PostFx", Mesh = new QuadMesh { Size = new Vector2(2, 2) }, MaterialOverride = Post,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, ExtraCullMargin = 16384, Position = new Vector3(0, 0, -1),
            GIMode = GeometryInstance3D.GIModeEnum.Disabled,
        };
        cam.AddChild(_postQuad);
    }

    public bool PostEnabled { set { if (_postQuad != null) _postQuad.Visible = value; } }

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
        Golden = golden;
        float dark = Now.Dark;
        // a deep northern blue overhead fading to a pale, slightly warm haze at the horizon; greys under cloud
        var dayZen = new Color(0.16f, 0.36f, 0.72f).Lerp(new Color(0.48f, 0.52f, 0.57f), Now.Cloud * 0.85f);
        var dayHor = new Color(0.66f, 0.76f, 0.86f).Lerp(new Color(0.66f, 0.68f, 0.71f), Now.Cloud * 0.8f);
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
        _horizon = hor;
        // sky and clouds (JustBad's renderer): look uniforms on the sky material, cloud state as shader globals
        var skyMoon = (-SunDirection + new Vector3(0, 0.7f, 0)).Normalized();
        _sky.SetShaderParameter("sun_dir", SunDirection);
        _sky.SetShaderParameter("moon_dir", skyMoon);
        _sky.SetShaderParameter("moon_light", 0.6f + 0.4f * Hash.F(st.Day / 3, 5, 11));
        _sky.SetShaderParameter("daylight", Daylight);
        _sky.SetShaderParameter("sunset", golden);
        _sky.SetShaderParameter("haze", M.Clamp01(0.08f + Now.Fog * 0.8f + Now.Snow * 0.3f));
        _sky.SetShaderParameter("volumetric", VolumetricClouds);
        _sky.SetShaderParameter("cloud_cover", Now.Cloud);
        _sky.SetShaderParameter("cloud_dark", dark);
        _sky.SetShaderParameter("flash", M.Clamp01(_flash));
        _sky.SetShaderParameter("aurora", Aurora);
        // the clouds drift with the wind, a few times true speed (at 1.5 km up, true speed looks frozen)
        double cdt = GetProcessDeltaTime();
        float windMs = 2f + Now.Wind * 18f;
        _driftX = (_driftX + WindDir.X * windMs * 3 * cdt) % 60000;
        _driftZ = (_driftZ + WindDir.Y * windMs * 3 * cdt) % 60000;
        _cloudSecs = (_cloudSecs + cdt) % 100000;
        float storm = M.Clamp01(dark * 1.1f - 0.1f);
        bool stormy = (WeatherKind)ws.Next == WeatherKind.Storm || (WeatherKind)ws.Kind == WeatherKind.Storm;
        float baseAlt = 1500f - 400f * dark;   // world height of the cloud base; lower under a storm deck
        RenderingServer.GlobalShaderParameterSet("cloud_state", new Vector4((float)(camPos.X + _driftX), (float)(camPos.Z + _driftZ), Now.Cloud, storm));
        RenderingServer.GlobalShaderParameterSet("cloud_types", new Vector4(stormy ? 0.65f : 0.35f, 0, 0, 0));
        RenderingServer.GlobalShaderParameterSet("cloud_more", new Vector4(0, MathF.Atan2(WindDir.Y, WindDir.X), (float)_cloudSecs, MathF.Min(baseAlt - camPos.Y, 2200f)));
        RenderingServer.GlobalShaderParameterSet("cloud_wind", new Vector4(WindDir.X, windMs / 8f, WindDir.Y, 0));
        RenderingServer.GlobalShaderParameterSet("cloud_offset_g", new Vector2((float)(_driftX % 12000), (float)(_driftZ % 12000)));
        RenderingServer.GlobalShaderParameterSet("cloud_cover_g", Now.Cloud);
        RenderingServer.GlobalShaderParameterSet("sun_dir_g", SunDirection);
        // shadows show with a real sun and broken cloud; under a full deck it is all shade anyway
        float broken = M.SmoothStep(0.05f, 0.3f, Now.Cloud) * M.SmoothStep(0.97f, 0.75f, Now.Cloud);
        RenderingServer.GlobalShaderParameterSet("cloud_shadow_k", indoors ? 0f : 0.45f * broken * M.SmoothStep(0.05f, 0.3f, en));

        Sun.Visible = SunDirection.Y > -0.05f;
        // move the shadow-casting sun in small steps: continuous tiny rotations make shadow edges shimmer
        if (Sun.Visible && (_sunApplied.AngleTo(SunDirection) > 0.0045f || _sunApplied == Vector3.Zero))
        {
            _sunApplied = SunDirection;
            Sun.LookAtFromPosition(Vector3.Zero, -SunDirection, MathF.Abs(SunDirection.Y) > 0.99f ? Vector3.Forward : Vector3.Up);
        }
        Sun.LightColor = sunCol;
        // a strong, warm sun against cooler, weaker sky light: that contrast is what makes sunlit places glow
        Sun.LightEnergy = M.SmoothStep(-0.05f, 0.2f, en) * (1.5f + 1.3f * M.SmoothStep(0.1f, 0.6f, en)) * (1f - Now.Cloud * 0.72f) * (1f - dark * 0.35f);
        // hysteresis so shadows don't flick on and off while clouds hover around the threshold
        Sun.ShadowEnabled = Quality > 0 && Sun.LightEnergy > (Sun.ShadowEnabled ? 0.12f : 0.18f);
        var moonDir = (-SunDirection + new Vector3(0, 0.7f, 0)).Normalized();
        Moon.Visible = Night > 0.05f;
        if (Moon.Visible) Moon.LookAtFromPosition(Vector3.Zero, -moonDir, Vector3.Up);
        Moon.LightEnergy = 0.16f * Night * (1 - Now.Cloud * 0.7f) + Aurora * 0.08f;
        Moon.LightColor = new Color(0.55f, 0.62f, 0.8f).Lerp(new Color(0.4f, 0.9f, 0.6f), Aurora * 0.5f);

        var e = Env.Environment;
        float fogD = 0.00012f + Now.Cloud * Now.Cloud * 0.0003f + Now.Fog * Now.Fog * 0.0065f + Now.Snow * 0.0025f + Now.Rain * 0.0008f;
        if (indoors) fogD *= 0.3f;
        e.FogDensity = fogD;
        var fogCol = hor.Lerp(new Color(0.62f, 0.64f, 0.66f).Darkened(1 - Daylight * 0.9f), M.Clamp01(Now.Fog * 1.2f));
        e.FogLightColor = fogCol;
        e.FogSunScatter = 0.2f * (1 - Now.Cloud);
        // shade light: part sky colour, part a cool blue (warm sun / cool shade); fuller under cloud, where it's all you get
        e.AmbientLightEnergy = M.Lerp(0.16f, 0.62f, Daylight) * (1f + Now.Cloud * 0.25f) * (1f - dark * 0.45f);
        e.AmbientLightSkyContribution = 0.55f;
        e.AmbientLightColor = new Color(0.55f, 0.66f, 0.86f).Lerp(new Color(0.62f, 0.64f, 0.68f), Now.Cloud).Lerp(new Color(0.2f, 0.26f, 0.42f), Night);
        // eyes adapt: brighter at night and under cloud, eased over a few real seconds (AgX is a touch darker than Filmic)
        float expTarget = M.Lerp(1.8f, 0.92f, Daylight) + Now.Cloud * 0.3f * Daylight + dark * 0.15f;
        float rdt = (float)GetProcessDeltaTime();
        _exposure = gameMinutesDelta <= 0 ? expTarget : M.Lerp(_exposure, expTarget, 1f - MathF.Exp(-rdt / 1.2f));
        e.TonemapExposure = _exposure;
        // dawn valley mist: thick just after sunrise on calm days, burns off by mid-morning
        float dawn = M.SmoothStep(-0.05f, 0.08f, en) * M.SmoothStep(0.45f, 0.15f, en) * (Hour < 13 ? 1 : 0.25f);
        float mistTarget = M.Clamp01(dawn * 0.7f * (1 - Now.Wind * 0.8f) * (Season == Season.Winter ? 0.5f : 1f) + Now.Fog * 0.5f + Now.Rain * 0.2f);
        _mist = gameMinutesDelta <= 0 ? mistTarget : M.Lerp(_mist, mistTarget, M.Clamp01((float)gameMinutesDelta * 0.05f));
        float ground = camPos.Y - camHeightAboveGround;
        e.FogHeight = ground + 4f + _mist * 14f;
        e.FogHeightDensity = indoors ? 0 : 0.0018f * _mist * _mist;
        // volumetric fog carries the light shafts; thinner under heavy cloud so a hidden sun doesn't glow through
        e.VolumetricFogDensity = indoors ? 0.0004f : 0.00035f + _mist * 0.0016f + Now.Fog * 0.003f + Now.Snow * 0.0015f + Now.Rain * 0.0008f;
        e.VolumetricFogAlbedo = fogCol.Lerp(new Color(0.9f, 0.92f, 0.95f), 0.5f);
        Sun.LightVolumetricFogEnergy = 1.4f * (1 - Now.Cloud * 0.85f) * (0.6f + golden * 0.8f);
        Moon.LightVolumetricFogEnergy = 0.8f * (1 - Now.Cloud);
        UpdatePost(sunCol, en, golden, dark);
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

    void UpdatePost(Color sunCol, float en, float golden, float dark)
    {
        if (Post == null) return;
        float up = M.SmoothStep(-0.02f, 0.12f, en);
        float clear = 1 - Now.Cloud * 0.85f;
        float wet = M.Clamp01(MathF.Max(Now.Rain, Now.Snow) + Now.Fog * 0.5f);
        Post.SetShaderParameter("sun_dir", SunDirection);
        Post.SetShaderParameter("sun_color", new Vector3(sunCol.R, sunCol.G, sunCol.B) * M.Clamp01(Sun.LightEnergy));
        Post.SetShaderParameter("haze", (0.12f + 0.25f * golden) * up * clear * (1 - wet * 0.7f));
        Post.SetShaderParameter("rays", GodRays ? (0.14f + 0.2f * golden) * up * clear * (1 - wet) : 0f);
        var shadow = new Vector3(0.95f, 1f, 1.06f).Lerp(new Vector3(0.88f, 0.96f, 1.16f), Night);
        var high = new Vector3(1.04f, 1f, 0.94f).Lerp(new Vector3(1.1f, 0.99f, 0.82f), golden * clear);
        Post.SetShaderParameter("shadow_tint", shadow.Lerp(new Vector3(0.98f, 1f, 1.02f), wet));
        Post.SetShaderParameter("highlight_tint", high.Lerp(Vector3.One, wet));
        // winter and overcast are greyer; summer and golden hour richer
        float sat = M.Lerp(1.1f, 0.85f, Night) * M.Lerp(1f, 0.88f, wet) * (Season == Season.Winter ? 0.94f : 1f) * (1 + golden * 0.06f);
        Post.SetShaderParameter("saturation", sat);
        Post.SetShaderParameter("contrast", M.Lerp(1.08f, 1.02f, wet));
        Post.SetShaderParameter("vignette", 0.16f + 0.1f * dark + 0.06f * Night);
        Post.SetShaderParameter("lift", 0.01f * (1 - dark * 0.7f));
    }

    public Color HorizonColor => _horizon;
}

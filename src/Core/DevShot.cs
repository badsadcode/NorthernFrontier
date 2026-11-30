using System;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>Developer tool: `-- --shot x z yaw pitch hour [height] [file]` renders a view of the world and quits.</summary>
public partial class DevShot : Node3D
{
    public float X, Z, Yaw, Pitch, Hour, Height = 2f; public string File = "user://shot.png"; public int SeasonDay = 0; public int WeatherK = 0;
    TerrainSystem _t; SkySystem _s; WaterSystem _w; Camera3D _cam; int _frames; GameState _st;
    public override void _Ready()
    {
        var w = WorldGen.Generate();
        G.World = w;
        Foliage.Build();
        _s = new SkySystem(); AddChild(_s); _s.Init();
        _t = new TerrainSystem(); AddChild(_t); _t.Init(w);
        _w = new WaterSystem(); AddChild(_w); _w.Init(w);
        float y = w.GroundHeight(X, Z) + Height;
        _cam = new Camera3D { Far = 9000, Near = 0.1f, Fov = 70 }; AddChild(_cam);
        _cam.GlobalPosition = new Vector3(X, y, Z); _cam.Rotation = new Vector3(Pitch * MathF.PI / 180, Yaw * MathF.PI / 180, 0); _cam.Current = true;
        _t.Focus = _cam.GlobalPosition;
        _st = new GameState { Minutes = SeasonDay * 1440 + Hour * 60 };
        _st.Weather.Kind = _st.Weather.Next = WeatherK; _st.Weather.Until = 1e9;
        _s.Tick(_st, 0, _cam.GlobalPosition, 2, 0, false);
        float yf = Climate.YearF(_st.Minutes, _st.SeasonDays);
        float snow = Climate.SnowCover(yf);
        _t.Material.SetShaderParameter("snow_amount", snow);
        _t.Material.SetShaderParameter("grass_tint", Climate.GrassTint(yf));
        Foliage.SetSeason(snow, Climate.LeafTint(yf), Climate.LeafCut(yf), 0.3f);
        _w.SetIce(Climate.IceCover(yf));
        GD.Print($"[shot] season {Climate.SeasonOf(yf)} yf={yf:F2}");
    }
    public override void _Process(double delta)
    {
        _s.Tick(_st, 0, _cam.GlobalPosition, 2, 0, false);
        if (_t.Pending > 0 || _frames < 30) { _frames++; if (_frames < 1200) return; }
        _frames++;
        if (_frames < 45) return;
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(File);
        GD.Print("[shot] saved ", ProjectSettings.GlobalizePath(File));
        GetTree().Quit();
    }
}

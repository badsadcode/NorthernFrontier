using System;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Developer tool: renders a settlement or POI with terrain around it and saves PNGs.
/// Run with a GDScript SceneTree wrapper (see tools/structshot.gd in the Structures report):
///   target = settlement name or PoiKind name; views = how many angles. Also prints build timings.
/// </summary>
public partial class StructShot : Node3D
{
    public string Target = "Kedrovka"; public string File = "user://struct.png"; public float Hour = 11; public float Dist = 0; public float Height = 0; public float Yaw = 35;
    TerrainSystem _t; SkySystem _s; WaterSystem _w; Camera3D _cam; int _frames; GameState _st; Vector3 _focus;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        string Arg(string k, string d) { int i = Array.IndexOf(args, k); return i >= 0 && i + 1 < args.Length ? args[i + 1] : d; }
        Target = Arg("--target", Target); File = Arg("--file", File);
        Hour = float.Parse(Arg("--hour", "11"), System.Globalization.CultureInfo.InvariantCulture);
        Dist = float.Parse(Arg("--dist", "0"), System.Globalization.CultureInfo.InvariantCulture);
        Height = float.Parse(Arg("--height", "0"), System.Globalization.CultureInfo.InvariantCulture);
        Yaw = float.Parse(Arg("--yaw", "35"), System.Globalization.CultureInfo.InvariantCulture);
        int nth = int.Parse(Arg("--nth", "0"));
        var w = WorldGen.Generate();
        G.World = w;
        Foliage.Build();
        _s = new SkySystem(); AddChild(_s); _s.Init();
        _t = new TerrainSystem(); AddChild(_t); _t.Init(w);
        _w = new WaterSystem(); AddChild(_w); _w.Init(w);

        // time every structure once
        double tot = 0, worst = 0; string worstName = "";
        if (Array.IndexOf(args, "--time") >= 0)
        {
        foreach (var st in w.Settlements) { var n = StructureBuilder.BuildSettlement(st, w); GD.Print($"[structshot] {st.Name}: {StructureBuilder.LastMs:F1} ms, {Tris(n)} tris"); n.Free(); }
        foreach (var p in w.Pois) { var n = StructureBuilder.BuildPoi(p, w); tot += StructureBuilder.LastMs; if (StructureBuilder.LastMs > worst) { worst = StructureBuilder.LastMs; worstName = p.Kind + "#" + p.Id; } n.Free(); }
        GD.Print($"[structshot] {w.Pois.Count} POIs: avg {tot / w.Pois.Count:F1} ms, worst {worst:F1} ms ({worstName})");
        }

        Node3D built; float radius;
        var set = w.Settlements.FirstOrDefault(x => x.Name == Target);
        if (set != null) { built = StructureBuilder.BuildSettlement(set, w); _focus = new Vector3(set.X, set.Y, set.Z); radius = set.Radius; }
        else
        {
            var kind = Enum.Parse<PoiKind>(Target);
            var list = w.Pois.Where(x => x.Kind == kind).ToList();
            var p = list[Math.Min(nth, list.Count - 1)];
            built = StructureBuilder.BuildPoi(p, w); _focus = new Vector3(p.X, p.Y, p.Z); radius = MathF.Max(p.Radius, 14);
            GD.Print($"[structshot] {p.Name} at {p.X:F0},{p.Z:F0}");
        }
        AddChild(built);
        StructureBuilder.SetNight(Hour > 20 || Hour < 5 ? 1 : 0);
        float d = Dist > 0 ? Dist : radius * 1.7f + 12;
        float yaw = Yaw * MathF.PI / 180;
        var pos = _focus + new Vector3(MathF.Sin(yaw) * d, 0, MathF.Cos(yaw) * d);
        float h = Height > 0 ? Height : d * 0.45f;
        pos.Y = MathF.Max(w.GroundHeight(pos.X, pos.Z) + 2, _focus.Y + h);
        _cam = new Camera3D { Far = 9000, Near = 0.1f, Fov = 60 }; AddChild(_cam);
        _cam.GlobalPosition = pos; _cam.LookAt(_focus + new Vector3(0, 2, 0)); _cam.Current = true;
        _t.Focus = _focus;
        _st = new GameState { Minutes = Hour * 60 };
        _st.Weather.Kind = _st.Weather.Next = 0; _st.Weather.Until = 1e9;
        _s.Tick(_st, 0, _cam.GlobalPosition, 2, 0, false);
    }
    static int Tris(Node n)
    {
        int t = 0;
        foreach (var c in n.GetChildren()) if (c is MeshInstance3D mi && mi.Mesh != null) for (int i = 0; i < mi.Mesh.GetSurfaceCount(); i++) t += ((Godot.Collections.Array)mi.Mesh.SurfaceGetArrays(i)[0]).Count;
        return t;
    }
    public override void _Process(double delta)
    {
        _s.Tick(_st, 0, _cam.GlobalPosition, 2, 0, false);
        _frames++;
        if ((_t.Pending > 0 || _frames < 40) && _frames < 1200) return;
        if (_frames < 60) return;
        var img = GetViewport().GetTexture().GetImage();
        img.SavePng(File);
        GD.Print("[structshot] saved ", ProjectSettings.GlobalizePath(File));
        GetTree().Quit();
    }
}

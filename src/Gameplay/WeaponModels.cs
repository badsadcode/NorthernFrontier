using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace NF;

/// <summary>Loads BadGun weapon GLBs (+ their socket metadata) and builds simple meshes for tools.</summary>
public static class WeaponModels
{
    static Dictionary<string, (Vector3 ads, Vector3 muzzle)> _meta;
    static readonly Dictionary<string, Dictionary<string, Vector3>> _sockets = new();
    /// <summary>Any BadGun socket position (weapon space, grip origin): SOCKET_Shoulder, SOCKET_Hand_Support, SOCKET_ADS…</summary>
    public static Vector3? Socket(string model, string name) { LoadMeta(); return _sockets.TryGetValue(model ?? "", out var d) && d.TryGetValue(name, out var v) ? v : null; }
    static readonly Dictionary<string, PackedScene> _scenes = new();
    static StandardMaterial3D _toolMat;

    static void LoadMeta()
    {
        if (_meta != null) return;
        _meta = new();
        using var f = FileAccess.Open("res://assets/weapons/weapons.meta.json", FileAccess.ModeFlags.Read);
        if (f == null) return;
        using var doc = JsonDocument.Parse(f.GetAsText());
        foreach (var w in doc.RootElement.EnumerateObject())
        {
            Vector3 ads = new(0, 0.08f, -0.1f), muz = new(0, 0.05f, 0.8f);
            foreach (var s in w.Value.GetProperty("sockets").EnumerateArray())
            {
                var n = s.GetProperty("name").GetString(); var p = s.GetProperty("position");
                var v = new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle());
                if (n == "SOCKET_ADS") ads = v; else if (n == "SOCKET_Muzzle") muz = v;
                if (!_sockets.TryGetValue(w.Name, out var sd)) _sockets[w.Name] = sd = new();
                sd[n] = v;
            }
            _meta[w.Name] = (ads, muz);
        }
    }
    public static Vector3 Ads(string model) { LoadMeta(); return _meta.TryGetValue(model ?? "", out var m) ? m.ads : new Vector3(0, 0.08f, -0.1f); }
    public static Vector3 Muzzle(string model) { LoadMeta(); return _meta.TryGetValue(model ?? "", out var m) ? m.muzzle : new Vector3(0, 0.05f, 0.7f); }

    public static Node3D Make(string itemId)
    {
        var w = Db.Weapons.TryGetValue(itemId, out var wd) ? wd : null;
        if (w != null && !string.IsNullOrEmpty(w.Model))
        {
            string path = $"res://assets/weapons/{w.Model}.glb";
            if (!_scenes.TryGetValue(path, out var ps)) _scenes[path] = ps = GD.Load<PackedScene>(path);
            var n = ps.Instantiate<Node3D>();
            n.Name = "Weapon";
            foreach (var c in n.FindChildren("*", "GeometryInstance3D", true, false)) ((GeometryInstance3D)c).CastShadow = GeometryInstance3D.ShadowCastingSetting.On;
            return n;
        }
        return Tool(itemId);
    }

    static Node3D Tool(string id)
    {
        _toolMat ??= new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.8f };
        var k = new MeshKit();
        var dark = new Color("#2a2a2a"); var wood = new Color("#7a5434"); var steel = new Color("#a8aaa8");
        switch (id)
        {
            case "knife": case "knife_w":
                k.Box(new Vector3(0, 0, -0.02f), new Vector3(0.025f, 0.03f, 0.11f), wood);
                k.Box(new Vector3(0, 0.005f, 0.1f), new Vector3(0.004f, 0.028f, 0.14f), steel); break;
            case "hatchet": case "hatchet_w":
                k.Box(new Vector3(0, 0, 0.1f), new Vector3(0.03f, 0.03f, 0.42f), wood);
                k.Box(new Vector3(0, 0.05f, 0.29f), new Vector3(0.012f, 0.12f, 0.07f), steel); break;
            case "rod_basic": case "rod_good":
                k.Pipe(new Vector3(0, 0, -0.25f), new Vector3(0, 0, 2.2f), 0.014f, 0.004f, 5, id == "rod_good" ? dark : new Color("#3a4a6a"));
                k.Cylinder(new Vector3(0.03f, -0.02f, 0.05f), 0.03f, 0.035f, 0.035f, 8, steel); break;
            case "camera":
                k.Box(Vector3.Zero, new Vector3(0.14f, 0.09f, 0.07f), dark); k.Cylinder(new Vector3(0, 0, 0.03f), 0.06f, 0.03f, 0.03f, 8, steel); break;
            case "flashlight":
                k.Pipe(new Vector3(0, 0, -0.08f), new Vector3(0, 0, 0.12f), 0.02f, 0.026f, 8, dark); break;
            default:
                k.Box(Vector3.Zero, new Vector3(0.12f, 0.08f, 0.1f), dark); break;
        }
        return new MeshInstance3D { Mesh = k.ToMesh(null, _toolMat), Name = "Tool" };
    }
}

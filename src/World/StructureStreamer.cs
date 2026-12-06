using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Builds settlements and points of interest when the player comes near, tears them down when far.
/// After building it wires up the gameplay hooks the builders leave behind: chimney smoke, night lights,
/// lore notes, NPC spawn points and home-upgrade slots.
/// </summary>
public partial class StructureStreamer : Node3D
{
    public float PoiRange = 520, TownRange = 950;
    readonly Dictionary<string, Node3D> _built = new();
    readonly List<Node> _nightLights = new();
    double _scanT;
    public event Action<string, Node3D, Settlement, Poi> Built;     // key, root
    public event Action<string> Unbuilt;
    bool _lights = true;

    public Node3D Get(string key) => _built.TryGetValue(key, out var n) && IsInstanceValid(n) ? n : null;
    public IEnumerable<(string key, Node3D node)> All => _built.Where(k => IsInstanceValid(k.Value)).Select(k => (k.Key, k.Value));

    public override void _Process(double delta)
    {
        if (Player.I == null || G.World == null) return;
        _scanT -= delta;
        if (_scanT > 0) return;
        _scanT = 0.5;
        var p = Player.I.GlobalPosition; var w = G.World;
        int budget = 1;
        foreach (var s in w.Settlements)
        {
            string k = "town" + s.Id;
            float d = new Vector2(s.X - p.X, s.Z - p.Z).Length();
            if (d < TownRange && !_built.ContainsKey(k) && budget-- > 0) Build(k, () => StructureBuilder.BuildSettlement(s, w), s, null);
            else if (d > TownRange + 200 && _built.ContainsKey(k)) Unbuild(k);
        }
        foreach (var poi in w.Pois)
        {
            string k = "poi" + poi.Id;
            float d = new Vector2(poi.X - p.X, poi.Z - p.Z).Length();
            float range = poi.Landmark ? PoiRange * 2.2f : PoiRange;
            if (d < range && !_built.ContainsKey(k) && budget-- > 0) Build(k, () => StructureBuilder.BuildPoi(poi, w), null, poi);
            else if (d > range + 150 && _built.ContainsKey(k)) Unbuild(k);
        }
        StructureBuilder.SetNight(GameWorld.I != null ? 1f - GameWorld.I.Sky.Daylight : 0f);
        // night lights follow the sun
        bool night = GameWorld.I != null && GameWorld.I.Sky.Daylight < 0.45f;
        if (night != _lights) { _lights = night; foreach (var n in GetTree().GetNodesInGroup("night_light")) if (n is Light3D l) l.Visible = night; }
    }

    void Build(string key, Func<Node3D> make, Settlement s, Poi poi)
    {
        Node3D root;
        try { root = make(); }
        catch (Exception e) { GD.PushError($"[Structures] {key}: {e}"); _built[key] = null; return; }
        if (root == null) { _built[key] = null; return; }
        root.Name = key;
        AddChild(root);
        _built[key] = root;
        bool inhabited = s != null;
        // chimney smoke for inhabited places (and occupied camps)
        foreach (var m in root.FindChildren("*", "Marker3D", true, false).Cast<Marker3D>())
        {
            if (m.IsInGroup("chimney") && (inhabited || poi?.Kind == PoiKind.BanditHideout)) m.AddChild(Smoke(0.6f));
        }
        foreach (var n in root.FindChildren("*", "Light3D", true, false)) if (n is Light3D l && l.IsInGroup("night_light")) l.Visible = _lights;
        // lore notes
        if (poi != null)
        {
            var spots = root.FindChildren("*", "Marker3D", true, false).Cast<Marker3D>().Where(m => m.IsInGroup("note_spot")).ToList();
            var docs = Lore.DocsFor(poi, Math.Max(1, spots.Count));
            for (int i = 0; i < docs.Count; i++)
            {
                Vector3 pos; Node parent;
                if (i < spots.Count) { pos = spots[i].GlobalPosition; parent = spots[i]; }
                else { pos = root.GlobalPosition + root.GlobalBasis * new Vector3(1.5f, 0, 1.5f); pos.Y = G.World.GroundHeight(pos.X, pos.Z); parent = root; }
                var note = Interactable.Make("note", "Read " + (Lore.Docs.TryGetValue(docs[i], out var dd) ? dd.Title : "note"), new Vector3(0.35f, 0.1f, 0.3f), Vector3.Zero);
                note.Data["lore"] = docs[i]; note.Data["poi"] = poi.Id;
                note.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.22f, 0.012f, 0.3f), Material = new StandardMaterial3D { AlbedoColor = G.State.Lore.Contains(docs[i]) ? new Color(0.75f, 0.72f, 0.62f) : new Color(0.95f, 0.92f, 0.8f), EmissionEnabled = !G.State.Lore.Contains(docs[i]), Emission = new Color(0.3f, 0.28f, 0.2f) } } });
                root.AddChild(note);
                note.GlobalPosition = pos + new Vector3(0, 0.02f, 0);
            }
        }
        Built?.Invoke(key, root, s, poi);
    }

    void Unbuild(string key)
    {
        if (_built.TryGetValue(key, out var n) && n != null && IsInstanceValid(n)) n.QueueFree();
        _built.Remove(key);
        Unbuilt?.Invoke(key);
    }

    public static GpuParticles3D Smoke(float amount)
    {
        var pm = new ParticleProcessMaterial
        {
            Direction = new Vector3(0, 1, 0), Spread = 8, InitialVelocityMin = 0.8f, InitialVelocityMax = 1.4f, Gravity = new Vector3(0.25f, 0.15f, 0),
            ScaleMin = 0.8f, ScaleMax = 1.6f, ScaleCurve = new CurveTexture { Curve = MakeCurve() },
            Color = new Color(0.7f, 0.7f, 0.72f, 0.45f),
        };
        var mat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, AlbedoTexture = SoftDot() };
        return new GpuParticles3D { Amount = (int)(28 * amount + 6), Lifetime = 7, ProcessMaterial = pm, DrawPass1 = new QuadMesh { Size = new Vector2(1.2f, 1.2f), Material = mat }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityAabb = new Aabb(new Vector3(-10, -2, -10), new Vector3(20, 30, 20)), Name = "Smoke" };
    }
    static Curve MakeCurve() { var c = new Curve(); c.AddPoint(new Vector2(0, 0.4f)); c.AddPoint(new Vector2(1, 2.5f)); return c; }
    static Texture2D _dot;
    public static Texture2D SoftDot()
    {
        if (_dot != null) return _dot;
        var img = Image.CreateEmpty(32, 32, false, Image.Format.Rgba8);
        for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) { float d = new Vector2(x - 15.5f, y - 15.5f).Length() / 16f; img.SetPixel(x, y, new Color(1, 1, 1, M.Clamp01(1 - d) * M.Clamp01(1 - d))); }
        return _dot = ImageTexture.CreateFromImage(img);
    }
}

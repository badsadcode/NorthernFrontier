using System;
using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>
/// Foraging: mushrooms, berries, herbs, pine nuts, wild garlic and rose hips grow in season, in the habitats where
/// they belong. Spots are generated deterministically in 32 m cells around the player and regrow a few days after
/// picking. Survival skill means bigger handfuls (and telling porcini from fly agaric).
/// </summary>
public partial class Forage : Node3D
{
    public record Kind(string Id, string Item, string Label, float[] Season, string Habitat, Color Col, string Shape, int Min, int Max, float Chance);
    // Season = yearF window(s) [from,to] in season units (0 summer .. 4)
    public static readonly Kind[] Kinds =
    {
        new("mushroom", "mushrooms", "Pick mushrooms", new[] { 0.5f, 1.85f }, "forest", new Color("#b08850"), "mushroom", 2, 5, 1f),
        new("porcini", "porcini", "Pick porcini", new[] { 0.7f, 1.7f }, "forest", new Color("#7a4a26"), "mushroom", 1, 3, 0.35f),
        new("agaric", "fly_agaric", "Pick red mushrooms", new[] { 0.6f, 1.8f }, "forest", new Color("#c0281c"), "mushroom", 1, 2, 0.35f),
        new("blueberry", "blueberries", "Pick blueberries", new[] { 0.3f, 1.1f }, "forest", new Color("#2a3a7a"), "berries", 2, 6, 0.9f),
        new("lingon", "berries", "Pick lingonberries", new[] { 0.9f, 1.95f }, "forest", new Color("#b0202a"), "berries", 2, 6, 0.9f),
        new("cloud", "cloudberries", "Pick cloudberries", new[] { 0.35f, 1.0f }, "tundra", new Color("#e0901c"), "berries", 2, 5, 1f),
        new("cran", "cranberries", "Pick cranberries", new[] { 1.1f, 2.3f }, "wet", new Color("#9a101c"), "berries", 2, 6, 0.9f),
        new("herbs", "herbs", "Gather herbs", new[] { 3.6f, 4.0f, 0f, 1.2f }, "open", new Color("#e8e8c8"), "herbs", 1, 4, 0.8f),
        new("ledum", "labrador_tea", "Gather Labrador tea", new[] { 0f, 1.6f, 3.5f, 4f }, "tundra", new Color("#6a7a4a"), "herbs", 2, 4, 0.8f),
        new("cones", "pine_nuts", "Collect cedar cones", new[] { 1.0f, 2.2f }, "pines", new Color("#6a4a2a"), "cones", 1, 3, 0.7f),
        new("garlic", "wild_garlic", "Pick wild garlic", new[] { 3.3f, 3.95f }, "wet", new Color("#3a7a2a"), "herbs", 2, 5, 0.9f),
        new("rosehip", "rose_hips", "Pick rose hips", new[] { 1.2f, 2.9f }, "open", new Color("#d0301c"), "berries", 3, 6, 0.7f),
    };
    const float Cell = 32f; const int Ring = 2;
    readonly Dictionary<long, Node3D> _cells = new();
    static readonly Dictionary<string, Mesh> _meshes = new();
    double _t; int _lastSeasonKey = -1;

    static bool InSeason(Kind k, float yf)
    {
        for (int i = 0; i + 1 < k.Season.Length; i += 2) if (yf >= k.Season[i] && yf <= k.Season[i + 1]) return true;
        return false;
    }

    Mesh MeshFor(Kind k)
    {
        if (_meshes.TryGetValue(k.Id, out var m)) return m;
        var kit = new MeshKit(); var leaf = new Color("#3a5a2a"); var c = k.Col;
        switch (k.Shape)
        {
            case "mushroom":
                for (int i = 0; i < 4; i++)
                {
                    var p = new Vector3(MathF.Cos(i * 2.1f) * 0.18f * (i > 0 ? 1 : 0), 0, MathF.Sin(i * 2.1f) * 0.18f * (i > 0 ? 1 : 0));
                    float s = 1f - i * 0.15f;
                    kit.Cylinder(p, 0.09f * s, 0.025f * s, 0.022f * s, 6, new Color("#e8e0cc"));
                    kit.Blob(p + new Vector3(0, 0.1f * s, 0), new Vector3(0.07f, 0.035f, 0.07f) * s, c, (uint)i, 0.05f, 0);
                    if (k.Id == "agaric") for (int d = 0; d < 3; d++) kit.Blob(p + new Vector3(MathF.Cos(d * 2) * 0.03f, 0.13f * s, MathF.Sin(d * 2) * 0.03f), new Vector3(0.01f, 0.006f, 0.01f), new Color("#f0f0e8"), (uint)(9 + d), 0, 0);
                }
                break;
            case "berries":
                kit.Blob(new Vector3(0, 0.1f, 0), new Vector3(0.35f, 0.12f, 0.35f), leaf, 3, 0.25f, 0);
                for (int i = 0; i < 12; i++) kit.Blob(new Vector3(MathF.Cos(i * 2.4f) * (0.1f + i * 0.02f), 0.2f + (i % 3) * 0.02f, MathF.Sin(i * 2.4f) * (0.1f + i * 0.02f)), new Vector3(0.025f, 0.025f, 0.025f), c, (uint)(20 + i), 0.05f, 0);
                break;
            case "herbs":
                for (int i = 0; i < 8; i++)
                {
                    float a = i * 0.8f; var b = new Vector3(MathF.Cos(a) * 0.12f, 0, MathF.Sin(a) * 0.12f);
                    kit.Tri(b - new Vector3(0.02f, 0, 0), b + new Vector3(0.02f, 0, 0), b + new Vector3(0, 0.3f, 0), leaf.Lightened(0.1f));
                    kit.Blob(b + new Vector3(0, 0.3f, 0), new Vector3(0.025f, 0.02f, 0.025f), c, (uint)(30 + i), 0.05f, 0);
                }
                break;
            case "cones":
                for (int i = 0; i < 3; i++) kit.Blob(new Vector3(i * 0.15f - 0.15f, 0.06f, (i % 2) * 0.1f), new Vector3(0.05f, 0.05f, 0.08f), c, (uint)(40 + i), 0.15f, 0);
                break;
        }
        m = kit.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.8f });
        _meshes[k.Id] = m;
        return m;
    }

    static long Key(int i, int j) => ((long)i << 32) | (uint)j;

    public override void _Process(double delta)
    {
        if (Player.I == null || G.World == null || GameWorld.I == null) return;
        _t -= delta; if (_t > 0) return; _t = 0.5;
        int sk = (int)(GameWorld.I.Sky.YearF * 20);
        if (sk != _lastSeasonKey) { _lastSeasonKey = sk; foreach (var n in _cells.Values) n.QueueFree(); _cells.Clear(); }
        var p = Player.I.GlobalPosition;
        int ci = (int)MathF.Floor(p.X / Cell), cj = (int)MathF.Floor(p.Z / Cell);
        var want = new HashSet<long>(); int built = 0;
        for (int dj = -Ring; dj <= Ring; dj++) for (int di = -Ring; di <= Ring; di++)
        {
            long k = Key(ci + di, cj + dj); want.Add(k);
            if (!_cells.ContainsKey(k) && built++ < 2) _cells[k] = Build(ci + di, cj + dj);
        }
        foreach (var k in new List<long>(_cells.Keys)) if (!want.Contains(k)) { _cells[k].QueueFree(); _cells.Remove(k); }
    }

    Node3D Build(int ci, int cj)
    {
        var root = new Node3D(); AddChild(root);
        var W = G.World; float yf = GameWorld.I.Sky.YearF; bool snow = GameWorld.I.SnowCover > 0.5f;
        for (int s = 0; s < 5; s++)
        {
            uint h = Hash.U(ci * 7 + s, cj * 13, W.Seed + 4242);
            float x = (ci + (h & 1023) / 1024f) * Cell, z = (cj + ((h >> 10) & 1023) / 1024f) * Cell;
            if (W.ClearAt(x, z) > 0.3f || W.WaterDepth(x, z) > 0.05f || W.GroundNormalY(x, z) < 0.8f) continue;
            float forest = Foliage.ForestDensity(W, x, z);
            var reg = W.RegionAt(x, z);
            bool wet = Wildlife.I?.NearestWater(new Vector3(x, 0, z), 60).HasValue ?? false;
            var opts = new List<(Kind, float)>();
            foreach (var k in Kinds)
            {
                if (!InSeason(k, yf) || snow && k.Id != "rosehip") continue;
                bool ok = k.Habitat switch
                {
                    "forest" => forest > 0.35f, "open" => forest < 0.35f && reg != RegionId.NorthernTundra, "tundra" => reg is RegionId.NorthernTundra or RegionId.EasternHighlands,
                    "wet" => wet, "pines" => forest > 0.4f && reg is RegionId.BlackPine or RegionId.SouthernTaiga or RegionId.IronRidge, _ => true,
                };
                if (ok) opts.Add((k, k.Chance));
            }
            if (opts.Count == 0 || ((h >> 20) & 7) > 4) continue;
            var kind = new Rng(h).Weighted(opts);
            string id = $"forage:{(int)x}:{(int)z}";
            if (G.State.Cooldowns.TryGetValue(id, out var until) && until > G.State.Minutes) continue;
            var pos = new Vector3(x, W.GroundHeight(x, z), z);
            var mi = new MeshInstance3D { Mesh = MeshFor(kind), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 70 };
            var it = Interactable.Make("gather", kind.Label, new Vector3(0.8f, 0.5f, 0.8f), Vector3.Zero);
            it.Data["forage"] = kind.Id; it.Data["id"] = id;
            it.AddChild(mi); mi.Position = new Vector3(0, -0.2f, 0); mi.Rotation = new Vector3(0, (h >> 5) % 6, 0);
            root.AddChild(it); it.GlobalPosition = pos + new Vector3(0, 0.2f, 0);
        }
        return root;
    }

    /// <summary>Pick a forage spot.</summary>
    public static void Pick(Interactable it)
    {
        var k = Array.Find(Kinds, x => x.Id == it.Str("forage")); if (k == null) return;
        var r = new Rng(Hash.Str(it.Str("id")) ^ (uint)G.State.Day);
        int lvl = Skills.Level("survival");
        int n = r.Range(k.Min, k.Max + 1) + lvl / 3;
        string item = k.Item;
        // the inexperienced sometimes can't tell their mushrooms apart
        if (k.Id == "agaric" && lvl < 2) item = "fly_agaric";
        Inv.Add(item, n);
        G.State.Cooldowns[it.Str("id")] = G.State.Minutes + r.Range(3, 6) * 1440;
        Skills.Gain("survival", 1.5f);
        G.State.Stat("foraged", n);
        GameWorld.I.PassTime(6 + n);
        Player.I.Act("SearchLow", 2f);
        Audio.Play("pickup", -6);
        string extra = k.Id == "agaric" ? (lvl >= 2 ? " (Fly agaric — poisonous. You know better than to eat these.)" : " (Some kind of red mushroom…)") : k.Id == "porcini" ? " Porcini! The good ones." : "";
        GameWorld.I.Notify($"Picked {Db.Name(item).ToLower()} ×{n}.{extra}", false);
        it.GetParent()?.RemoveChild(it); it.QueueFree();
    }
}

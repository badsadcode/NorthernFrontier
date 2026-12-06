using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BadWorld.Bridge;
using BadWorld.Godot;
using Godot;

namespace NF;

/// <summary>
/// Northern Frontier's side of the BadWORLD round-trip (BadWORLD's docs/GAME_ROUNDTRIP.md). The generic part is the
/// BadWORLD Godot kit in <c>src/BadWorld/Kit</c>; this file holds only what is specific to this game.
/// <list type="bullet">
/// <item>Overrides: <c>data/world/territory.overrides.json</c> (CHANGES.md next to it), applied at load.</item>
/// <item>Plants: id = their 6.2 m placement cell. Tom can delete, move, turn, tilt, rescale or swap them.</item>
/// <item>Settlements and points of interest: id = their index. They can be moved, raised, turned and tilted,
///   not deleted or swapped: contracts, trade, lore and homes refer to them by index (locked in the export).</item>
/// <item>Tom's word is final: whatever transform he gives something, even in midair, the game builds it there.</item>
/// </list>
/// Command line: <c>--badworld-export=&lt;dir&gt; [--badworld-region=x0,z0,x1,z1]</c>,
/// <c>--badworldtest=x,z</c>, <c>--nooverrides</c>.
/// </summary>
public static class NfBadWorld
{
    public const string Game = "northernfrontier";
    public const string OverridesPath = "res://data/world/territory.overrides.json";

    public static string PlantId(PlantInst p) => $"{Game}:plant/{p.Gi}_{p.Gj}";
    public static string SettlementId(Settlement s) => $"{Game}:settlement/{s.Id}";
    public static string PoiId(Poi p) => $"{Game}:poi/{p.Id}";
    /// <summary>The i-th home a settlement builds (shops, tavern and the house for sale stay part of the town).</summary>
    /// <summary>
    /// A town building by its key in the town builder: "house/3" (the 4th home), a service ("general", "tavern"...),
    /// "lodging", "property" (the house for sale), or a town-kind building ("banya", "barracks", "warehouse"...).
    /// Homes keep their original ids ("settlement/0/house/3").
    /// </summary>
    public static string BuildingId(Settlement s, string key) =>
        key.StartsWith("house/") ? $"{Game}:settlement/{s.Id}/{key}" : $"{Game}:settlement/{s.Id}/building/{key}";
    public static string BuildingAsset(Settlement s, string key) =>
        key.StartsWith("house/") ? $"{Game}:house/{s.Id}_{key[6..]}" : $"{Game}:building/{s.Id}_{key}";

    /// <summary>Buildings trading, quests and the player's property depend on: they move freely, but stay.</summary>
    public static bool IsGameplay(Settlement s, string key) => key is "lodging" or "property" || s.Services.Contains(key);

    public static string BuildingName(Settlement s, string key) => key switch
    {
        _ when key.StartsWith("house/") => $"{s.Name} house {int.Parse(key[6..]) + 1}",
        "lodging" => $"{s.Name} lodging",
        "property" => $"{s.Name} house for sale",
        _ when Settlements.Labels.TryGetValue(key, out var label) => $"{s.Name} {label.ToLowerInvariant()}",
        _ => $"{s.Name} {key}",
    };

    // ------------------------------------------------------------------ town buildings

    /// <summary>Export: buildings go here (each built on its own) instead of into the town's model.</summary>
    static List<(Settlement Town, string Key, Transform3D World, Node3D Model)> _exportBuildings;

    /// <summary>Does this building need building on its own? (Tom changed it, or it's being exported.)</summary>
    public static bool CapturesBuilding(Settlement s, string key) => _exportBuildings != null || BadWorldOverrides.Touches(BuildingId(s, key));

    /// <summary>
    /// A building built into a capture (see <see cref="Site.BeginCapture"/>), with its interior, sign and people:
    /// export it, or apply Tom's change: gone, swapped for his model, or moved (the same building, exactly where he put
    /// it: height, tilt and scale too). Gameplay buildings (<see cref="IsGameplay"/>) can't be deleted or swapped.
    /// </summary>
    public static void BuildingBuilt(Site site, Settlement town, string key, Transform3D local, Site.Capture cap)
    {
        var world = site.Xf * local;
        if (_exportBuildings != null)
        {
            var model = new Node3D { Name = $"Building_{town.Id}_{key.Replace('/', '_')}" };
            var inv = local.AffineInverse();   // into the house's own space
            foreach (var (kit, mat, name) in new[] { (cap.Main, SMat.Main, "Mesh"), (cap.Metal, SMat.Metal, "Metal"), (cap.Glass, SMat.GlassLit, "Windows"), (cap.GlassDark, SMat.GlassDark, "WindowsDark") })
                if (kit.Count > 0) model.AddChild(new MeshInstance3D { Mesh = kit.ToMesh(null, mat), Name = name, Transform = inv });
            Site.Discard(cap);
            _exportBuildings.Add((town, key, world, model));
            return;
        }
        string id = BuildingId(town, key), asset = BuildingAsset(town, key);
        var r = BadWorldOverrides.Resolve(id, world, asset);
        bool gameplay = IsGameplay(town, key);
        if (gameplay && (r.Outcome == Outcome.Delete || (r.Outcome == Outcome.Change && r.Asset != asset)))
            GD.PushWarning($"[badworld] {id} is needed by the game (trading, quests, property): it can be moved, not deleted or swapped; kept");
        switch (r.Outcome)
        {
            case Outcome.Delete when !gameplay:
                Site.Discard(cap);
                return;
            case Outcome.Change when r.Asset != asset && !gameplay:
                Site.Discard(cap);
                BadWorldOverrides.AddForeign(id, r.Asset, r.Xform);
                return;
            case Outcome.Change:
            {
                // Exactly where Tom put it: height, tilt and scale included, even in midair. (The whole town may be
                // lifted too, see Lift: undo that, so the building lands on Tom's transform and isn't moved twice.)
                var t = BadWorldGodot.ToGodot(r.Xform);
                site.Merge(cap, site.Inv * Lift(SettlementId(town)).AffineInverse() * t * world.AffineInverse() * site.Xf);
                return;
            }
            default:
                site.Merge(cap, Transform3D.Identity);   // (a conflict: built where generated)
                return;
        }
    }

    static bool Noor(Flora k) => NoorFlora.Ready && NoorFlora.Sets.ContainsKey(k);

    /// <summary>The model a plant uses: a NoorForm variant, or the game's own procedural mesh for its kind.</summary>
    public static string PlantAsset(PlantInst p) =>
        Noor(p.Kind) ? $"{Game}:flora/{BadWorldGodot.Slug(NoorFlora.Sets[p.Kind][NoorFlora.VariantOf(p)].Species)}"
                     : $"{Game}:flora/{BadWorldGodot.Slug(p.Kind.ToString())}";

    static float ModelScale(Flora k) => Noor(k) ? NoorFlora.ScaleOf(k) : 1f;

    /// <summary>The transform the game draws a plant with (as TerrainSystem builds it).</summary>
    public static Transform3D PlantTransform(PlantInst p) => BadWorldGodot.Placed(p.Pos, p.Yaw, p.Scale * ModelScale(p.Kind));

    // ------------------------------------------------------------------ applying Tom's changes

    /// <summary>Load the overrides and move settlements/POIs. Call once the world is generated, before anything is built.</summary>
    public static void Load(WorldMap w)
    {
        BadWorldOverrides.Load(OverridesPath);
        _lifts.Clear();
        if (!BadWorldOverrides.Active) return;
        foreach (var s in w.Settlements)
            Move(SettlementId(s), new Vector3(s.X, s.Y, s.Z), s.Rot, $"{Game}:settlement/{s.Id}", w, (x, y, z, rot) => { s.X = x; s.Y = y; s.Z = z; s.Rot = rot; });
        foreach (var p in w.Pois)
            Move(PoiId(p), new Vector3(p.X, p.Y, p.Z), p.Rot, $"{Game}:poi/{p.Id}", w, (x, y, z, rot) => { p.X = x; p.Y = y; p.Z = z; p.Rot = rot; });
    }

    static void Move(string id, Vector3 at, float rot, string asset, WorldMap w, Action<float, float, float, float> set)
    {
        var r = BadWorldOverrides.Resolve(id, BadWorldGodot.Placed(at, rot), asset);
        if (r.Outcome == Outcome.Keep) return;
        if (r.Outcome == Outcome.Delete) { GD.PushWarning($"[badworld] {id} can't be deleted (other systems refer to it); kept"); return; }
        var t = BadWorldGodot.ToGodot(r.Xform);
        // The town or place is generated on the ground under Tom's spot (its pieces follow the ground there, and
        // gameplay finds it by X/Z); whatever else he gave it (height, tilt, scale) lifts the built model as a whole.
        float yaw = BadWorldGodot.YawOf(t), gy = w.GroundHeight(t.Origin.X, t.Origin.Z);
        set(t.Origin.X, gy, t.Origin.Z, yaw);
        var lift = t * BadWorldGodot.Placed(new Vector3(t.Origin.X, gy, t.Origin.Z), yaw).AffineInverse();
        if (!lift.IsEqualApprox(Transform3D.Identity)) _lifts[id] = lift;
    }

    static readonly Dictionary<string, Transform3D> _lifts = new();
    /// <summary>What Tom's transform adds to a town or place beyond standing on the ground at his spot (identity if nothing).</summary>
    public static Transform3D Lift(string id) => _lifts.TryGetValue(id, out var t) ? t : Transform3D.Identity;

    /// <summary>Tom's changes to one chunk's plants (worker threads: thread-safe).</summary>
    public static List<PlantInst> ApplyPlants(List<PlantInst> plants)
    {
        if (!BadWorldOverrides.Active) return plants;
        var result = new List<PlantInst>(plants.Count);
        foreach (var p in plants)
        {
            string id = PlantId(p);
            if (!BadWorldOverrides.Touches(id)) { result.Add(p); continue; }
            string asset = PlantAsset(p);
            var r = BadWorldOverrides.Resolve(id, PlantTransform(p), asset);
            if (r.Outcome == Outcome.Delete) continue;
            if (r.Outcome == Outcome.Change)
            {
                if (r.Asset != asset) { BadWorldOverrides.AddForeign(id, r.Asset, r.Xform); continue; }
                var t = BadWorldGodot.ToGodot(r.Xform);
                var q = p;
                q.Pos = t.Origin; q.Yaw = BadWorldGodot.YawOf(t); q.Scale = BadWorldGodot.ScaleOf(t) / ModelScale(p.Kind);
                var rot = t.Basis.Orthonormalized();
                if (rot.Y.Dot(Vector3.Up) < 0.9999f) { q.Tilted = true; q.Rot = rot; }   // leaning, or lying down
                result.Add(q);
                continue;
            }
            result.Add(p);
        }
        return result;
    }

    /// <summary>Make a model Tom placed by hand (a plant of any kind or variant).</summary>
    public static Node3D Make(string asset)
    {
        foreach (var (kind, variants) in NoorFlora.Sets)
            foreach (var v in variants)
                if (asset == $"{Game}:flora/{BadWorldGodot.Slug(v.Species)}")
                {
                    var mi = new MeshInstance3D { Mesh = v.Lod[0] ?? v.Lod[1] };
                    var root = new Node3D();
                    root.AddChild(mi);
                    mi.Scale = Vector3.One * NoorFlora.ScaleOf(kind);
                    return root;
                }
        for (int f = 0; f < (int)Flora.Count; f++)
            if (asset == $"{Game}:flora/{BadWorldGodot.Slug(((Flora)f).ToString())}" && Foliage.Near[f] != null)
                return new MeshInstance3D { Mesh = Foliage.Near[f] };
        return null;
    }

    // ------------------------------------------------------------------ export

    public static void Export(BadWorldExporter export, Node main)
    {
        var w = WorldGen.Generate();
        G.World = w;
        var home = w.Settlements[0];
        export.Begin(Game, "territory", w.Seed.ToString(), new Rect2(home.X - 750, home.Z - 750, 1500, 1500),
            note: "Northern Frontier: a 16 km square, origin at the north-west corner, +X east, +Z south, Y up, metres.", north: "-Z");

        // Terrain: the game's own height function on its 4 m mesh lattice; water where lakes and rivers are.
        export.Terrain(Vector2.Zero, 8, 8, 513, WorldMap.DetailStep, w.VertexHeight,
            (x, z) => w.WaterLevel(x, z) is var l && l > WorldMap.NoWater + 1 && l > w.VertexHeight(x, z) ? l : float.NaN);

        // Plant models: NoorForm variants are files; the rest are meshes the game builds.
        foreach (var (kind, variants) in NoorFlora.Sets)
            foreach (var v in variants.Where(v => v.File.Length > 0))
            {
                string fid = $"{Game}:flora/{BadWorldGodot.Slug(v.Species)}", fname = v.Species.Replace('_', ' '), fcat = $"flora/{kind.ToString().ToLowerInvariant()}";
                if (v.FileScale == 1f) { export.SceneAsset(fid, fname, fcat, v.File); continue; }
                // a pack plant mixed into a scaled Noor set: the file at the size the game draws it before that scale
                var holder = new Node3D { Name = BadWorldGodot.Slug(v.Species) };
                var inst = GD.Load<PackedScene>(v.File).Instantiate<Node3D>();
                inst.Scale = Vector3.One * v.FileScale;
                holder.AddChild(inst);
                export.NodeAsset(fid, fname, fcat, BadWorldExporter.WithStandardMaterials(holder));
            }
        for (int f = 0; f < (int)Flora.Count; f++)
            if (!Noor((Flora)f) && Foliage.Near[f] != null)
                export.MeshAsset($"{Game}:flora/{BadWorldGodot.Slug(((Flora)f).ToString())}", ((Flora)f).ToString(), $"flora/{((Flora)f).ToString().ToLowerInvariant()}", Foliage.Near[f]);

        // Plants, chunk by chunk as the game streams them.
        export.Writer.NameLayer("plants", "Plants");
        var r = export.Region;
        float cs = TerrainSystem.ChunkSize;
        for (float z0 = MathF.Floor(r.Position.Y / cs) * cs; z0 < r.End.Y; z0 += cs)
        for (float x0 = MathF.Floor(r.Position.X / cs) * cs; x0 < r.End.X; x0 += cs)
            foreach (var p in Foliage.Generate(w, x0, z0, cs))
                export.Add("plants", PlantId(p), PlantAsset(p), PlantTransform(p), null, p.Kind.ToString().ToLowerInvariant());

        // Settlements and POIs: built from code, each its own model; movable, not deletable.
        string[] locks = [Placement.LockDelete, Placement.LockReplace];   // other systems find them by index; height and tilt lift the model (Lift)
        export.Writer.NameLayer("settlements", "Settlements");
        export.Writer.NameLayer("buildings", "Town buildings");
        foreach (var s in w.Settlements.Where(s => export.InRegion(s.X, s.Z)))
        {
            // The town without its homes (square, shops, tavern, the house for sale: gameplay, so locked) and each
            // home as its own object Tom can delete, move, turn or swap for his own model.
            _exportBuildings = new();
            var node = StructureBuilder.BuildSettlement(s, w);
            var buildings = _exportBuildings;
            _exportBuildings = null;
            node.Transform = Transform3D.Identity;   // its own space: the export places it
            export.NodeAsset(SettlementId(s), s.Name, "settlements", BadWorldExporter.WithStandardMaterials(node), placeable: false);
            export.AddLocked("settlements", SettlementId(s), SettlementId(s), BadWorldGodot.Placed(new Vector3(s.X, s.Y, s.Z), s.Rot), s.Name, locks, s.Kind.ToString());
            foreach (var (town, key, world, model) in buildings)
            {
                string name = BuildingName(town, key);
                bool gameplay = IsGameplay(town, key);
                export.NodeAsset(BuildingAsset(town, key), name, gameplay ? "town buildings" : "houses", BadWorldExporter.WithStandardMaterials(model), placeable: false);
                // Shops, the tavern, lodging and the house for sale are needed by the game: no deleting or swapping.
                string[] bLocks = gameplay ? [Placement.LockDelete, Placement.LockReplace] : [];
                export.AddLocked("buildings", BuildingId(town, key), BuildingAsset(town, key), world, name, bLocks, town.Kind.ToString(), key.Split('/')[0]);
            }
        }
        export.Writer.NameLayer("pois", "Points of interest");
        foreach (var p in w.Pois.Where(p => export.InRegion(p.X, p.Z)))
        {
            var node = StructureBuilder.BuildPoi(p, w);
            node.Transform = Transform3D.Identity;
            export.NodeAsset(PoiId(p), p.Name ?? p.Kind.ToString(), "places", BadWorldExporter.WithStandardMaterials(node), placeable: false);
            export.AddLocked("pois", PoiId(p), PoiId(p), BadWorldGodot.Placed(new Vector3(p.X, p.Y, p.Z), p.Rot), p.Name ?? p.Kind.ToString(), locks, p.Kind.ToString());
        }

        int i = 0;
        foreach (var rv in w.Rivers)
            export.Spline($"{Game}:river/{i++}", "river", rv.Pts.Select(q => new Vector3(q.x, q.level, q.z)), rv.Pts.Select(q => q.width));
        i = 0;
        foreach (var rd in w.Roads)
            export.Spline($"{Game}:road/{i++}", rd.Kind == RoadKind.Rail ? "rail" : rd.Kind == RoadKind.Track ? "road/track" : "road",
                rd.Pts.Select(q => new Vector3(q.x, q.y, q.z)), rd.Pts.Select(_ => rd.Width));
        export.Save();
    }

    // ------------------------------------------------------------------ test

    /// <summary>Every triangle a built site draws, as rounded (cm) corner triples, for comparing two builds. Frees the node.</summary>
    static HashSet<(Vector3I, Vector3I, Vector3I)> Triangles(Node3D root)
    {
        var set = new HashSet<(Vector3I, Vector3I, Vector3I)>();
        Vector3I R(Vector3 v) => new((int)MathF.Round(v.X * 100), (int)MathF.Round(v.Y * 100), (int)MathF.Round(v.Z * 100));
        foreach (var mi in root.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>())
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var v = mi.Mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var xf = root.Transform;   // in the world: a town Tom raised or tilted (Lift) counts as moved
                for (int k = 0; k + 2 < v.Length; k += 3) set.Add((R(xf * v[k]), R(xf * v[k + 1]), R(xf * v[k + 2])));
            }
        root.Free();
        return set;
    }

    /// <summary><c>--badworldtest=x,z</c>: start a game, stand there, report what was applied, quit.</summary>
    public static async Task RunTest(Node main, string at)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var a = at.Split(',');
        float x = float.Parse(a[0], inv), z = float.Parse(a[1], inv);
        while (GameWorld.I?.Player == null) await main.ToSignal(main.GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int f = 0; f < 30; f++) await main.ToSignal(main.GetTree(), SceneTree.SignalName.ProcessFrame);
        GameWorld.I.Player.Teleport(new Vector3(x, G.World.GroundHeight(x, z) + 0.5f, z), 0);
        await main.ToSignal(main.GetTree().CreateTimer(3), SceneTreeTimer.SignalName.Timeout);
        // Plants: run each changed plant's chunk through the same path TerrainSystem uses (it streams hundreds of
        // chunks in its own order, so waiting for a particular one is slow and not what's being tested here).
        float cs = TerrainSystem.ChunkSize;
        foreach (var chunk in BadWorldOverrides.Set.Overrides.Changes.Where(c => c.Id.Contains(":plant/"))
                     .Select(c => ((int)Math.Floor(c.Expect.Position.X / cs), (int)Math.Floor(c.Expect.Position.Z / cs))).Distinct())
            foreach (var p in ApplyPlants(Foliage.Generate(G.World, chunk.Item1 * cs, chunk.Item2 * cs, cs)))
                if (BadWorldOverrides.Touches(PlantId(p)))
                    GD.Print($"[badworldtest] plant {PlantId(p)} at {p.Pos.X:0.0},{p.Pos.Y:0.0},{p.Pos.Z:0.0}, leaning {Mathf.RadToDeg(p.Basis.Y.AngleTo(Vector3.Up)):0}°");
        // Towns: build the nearest one with Tom's house changes and without, and compare every triangle: only the
        // houses he changed may differ.
        // (the nearest town is built with Tom's changes first, so they're in the report even if it hasn't streamed in yet;
        //  the build without them below resets the record)
        var town = G.World.Settlements.OrderBy(s => new Vector2(s.X - x, s.Z - z).Length()).First();
        var with = Triangles(StructureBuilder.BuildSettlement(town, G.World));
        int conflicts = BadWorldReport.Print(GameWorld.I.GetChildren().OfType<BadWorldPlaced>().FirstOrDefault());
        string path = BadWorldOverrides.Path;
        BadWorldOverrides.Disable();
        var without = Triangles(StructureBuilder.BuildSettlement(town, G.World));
        BadWorldOverrides.Load(path);
        int kept = without.Count(t => with.Contains(t));
        GD.Print($"[badworldtest] town {town.Name}: {without.Count:N0} triangles as generated, {with.Count:N0} with changes; " +
                 $"{kept:N0} identical, {without.Count - kept:N0} gone or moved, {with.Count - kept:N0} new (moved)");
        // where the changed pieces went: their lowest point before and after (a raised house is raised by Tom's amount)
        var gone = without.Where(t => !with.Contains(t)).ToList(); var moved = with.Where(t => !without.Contains(t)).ToList();
        if (gone.Count > 0 && moved.Count > 0)
            GD.Print($"[badworldtest] changed pieces: lowest point {gone.Min(t => Math.Min(t.Item1.Y, Math.Min(t.Item2.Y, t.Item3.Y))) / 100f:0.00} m as generated, {moved.Min(t => Math.Min(t.Item1.Y, Math.Min(t.Item2.Y, t.Item3.Y))) / 100f:0.00} m now");
        foreach (var p in G.World.Pois.Where(p => new Vector2(p.X - x, p.Z - z).Length() < 800))
            GD.Print($"[badworldtest] poi {p.Id} {p.Kind} at {p.X:0.0},{p.Y:0.0},{p.Z:0.0} rot {Mathf.RadToDeg(p.Rot):0}°");
        main.GetTree().Quit(conflicts == 0 ? 0 : 1);
    }
}

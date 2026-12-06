using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>Shared materials for all architecture. Glass glow follows <see cref="StructureBuilder.SetNight"/>.</summary>
public static class SMat
{
    static StandardMaterial3D _main, _lit, _dark, _metal;
    public static StandardMaterial3D Main => _main ??= new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.92f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    public static StandardMaterial3D Metal => _metal ??= new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.6f, Metallic = 0.35f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
    public static StandardMaterial3D GlassLit => _lit ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.25f, CullMode = BaseMaterial3D.CullModeEnum.Disabled, EmissionEnabled = true, Emission = new Color(1f, 0.72f, 0.38f), EmissionEnergyMultiplier = 0.15f
    };
    public static StandardMaterial3D GlassDark => _dark ??= new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.2f, Metallic = 0.2f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
}

/// <summary>Palette for the frontier: weathered, muted, a few painted accents.</summary>
public static class Pal
{
    public static readonly Color Log = new("#6b5038"), LogDark = new("#56402e"), LogCedar = new("#7a5636"), Plank = new("#7d7468"), PlankDark = new("#5e574e"),
        Grey = new("#8c8a84"), Concrete = new("#8c8981"), ConcreteDark = new("#74716a"), Panel = new("#b4ae9f"), Brick = new("#9a5a44"), Whitewash = new("#c2bdb0"),
        Stone = new("#64615b"), RoofIron = new("#6a4a3a"), RoofRust = new("#8a5232"), RoofGreen = new("#4e6a50"), RoofTar = new("#3e3c3a"), RoofBlue = new("#4c5f72"),
        PaintGreen = new("#4f7356"), PaintBlue = new("#4e6f8f"), PaintRed = new("#8f3e32"), PaintYellow = new("#b89a4a"), Trim = new("#d8d2c2"), Dark = new("#2e2a26"),
        Metal = new("#6e7072"), Rust = new("#8a5434"), Glass = new("#3a4a52"), GlassLit = new("#e8b870"), Canvas = new("#7a7558"), Tarp = new("#4f6a5a"), Sand = new("#94845e"),
        Soil = new("#5c4a36"), Hay = new("#b8a060"), Cloth = new("#8a3a30"), Wood = new("#8a6440"), WoodLight = new("#a88458"), Black = new("#262626");
    public static Color Vary(Color c, Rng r, float a = 0.06f) { float k = r.Range(-a, a); return new Color(Math.Clamp(c.R + k, 0, 1), Math.Clamp(c.G + k, 0, 1), Math.Clamp(c.B + k * 0.8f, 0, 1)); }
}

/// <summary>
/// Build context for one structure group (a settlement or a POI): world placement, merged mesh kits,
/// merged collision triangles, interactables and markers. <see cref="Finish"/> turns it into nodes.
/// All coordinates handed to Site are site-local (origin at the site position, rotated by the site yaw).
/// </summary>
public class Site
{
    public readonly WorldMap W;
    public readonly Transform3D Xf, Inv;
    public readonly Node3D Root;
    // (Properties, not fields: a capture swaps them for one building's own kits; see BeginCapture.)
    public MeshKit Main { get; private set; } = new();
    public MeshKit Metal { get; private set; } = new();
    public MeshKit Glass { get; private set; } = new();
    public MeshKit GlassDark { get; private set; } = new();
    public List<Vector3> Col { get; private set; } = new();
    public readonly Rng R;
    public readonly string Prefix;
    int _c;
    public float Radius;
    /// <summary>Footprints already used (site-local x, z, radius) so pieces don't overlap.</summary>
    public readonly List<(float x, float z, float r)> Used = new();

    public Site(WorldMap w, Vector3 worldPos, float rot, uint seed, string prefix, string name, float radius)
    {
        W = w; R = new Rng(seed); Prefix = prefix; Radius = radius;
        Xf = new Transform3D(new Basis(Vector3.Up, rot), worldPos);
        Inv = Xf.AffineInverse();
        Root = new Node3D { Name = name, Transform = Xf };
    }

    public string NextId() => $"{Prefix}_c{_c++}";

    int _added;
    Node3D _captureNodes;
    /// <summary>Nodes added so far (captured ones included): ids built from it stay the same whether or not a
    /// building was captured.</summary>
    public int NodeCount => _added;

    /// <summary>One building's geometry, collision and nodes, built apart from the rest of the site.</summary>
    public sealed class Capture
    {
        public MeshKit Main = new(), Metal = new(), Glass = new(), GlassDark = new();
        public List<Vector3> Col = new();
        public Node3D Nodes = new() { Name = "Captured" };
        internal MeshKit OMain, OMetal, OGlass, OGlassDark;
        internal List<Vector3> OCol;
    }

    /// <summary>
    /// Until <see cref="EndCapture"/>, everything built goes into the capture instead of the site (BadWORLD: a
    /// building Tom moved, deleted or swapped, or one exported on its own). Random draws and claimed lots are the
    /// site's as usual, so the rest of the site comes out exactly the same.
    /// </summary>
    public Capture BeginCapture()
    {
        var c = new Capture { OMain = Main, OMetal = Metal, OGlass = Glass, OGlassDark = GlassDark, OCol = Col };
        Main = c.Main; Metal = c.Metal; Glass = c.Glass; GlassDark = c.GlassDark; Col = c.Col;
        _captureNodes = c.Nodes;
        return c;
    }

    public void EndCapture(Capture c)
    {
        Main = c.OMain; Metal = c.OMetal; Glass = c.OGlass; GlassDark = c.OGlassDark; Col = c.OCol;
        _captureNodes = null;
    }

    /// <summary>Put a captured building into the site, moved by <paramref name="delta"/> (site-local).</summary>
    public void Merge(Capture c, Transform3D delta)
    {
        void Kit(MeshKit from, MeshKit to)
        {
            for (int i = 0; i < from.V.Count; i++)
            {
                to.V.Add(delta * from.V[i]);
                to.Nrm.Add((delta.Basis * from.Nrm[i]).Normalized());
                to.Col.Add(from.Col[i]);
                to.UV.Add(from.UV[i]);
            }
        }
        Kit(c.Main, Main); Kit(c.Metal, Metal); Kit(c.Glass, Glass); Kit(c.GlassDark, GlassDark);
        foreach (var p in c.Col) Col.Add(delta * p);
        foreach (var n in c.Nodes.GetChildren().OfType<Node3D>().ToList())
        {
            c.Nodes.RemoveChild(n);
            n.Transform = delta * n.Transform;
            Root.AddChild(n);
        }
        c.Nodes.Free();
    }

    /// <summary>A node added to the site by name: in the current capture (a building being built on its own) or the site.</summary>
    public T GetNode<T>(string name) where T : Node => _captureNodes?.GetNodeOrNull<T>(name) ?? Root.GetNode<T>(name);

    /// <summary>Forget a captured building (deleted, or swapped for another model).</summary>
    public static void Discard(Capture c) => c.Nodes.Free();

    public bool Free(float x, float z, float r)
    {
        foreach (var u in Used) if ((u.x - x) * (u.x - x) + (u.z - z) * (u.z - z) < (u.r + r) * (u.r + r)) return false;
        return true;
    }
    public void Claim(float x, float z, float r) => Used.Add((x, z, r));

    /// <summary>Ground height in site-local Y at a site-local point.</summary>
    public float Ground(float lx, float lz)
    {
        if (W == null) return 0;
        var wp = Xf * new Vector3(lx, 0, lz);
        return W.GroundHeight(wp.X, wp.Z) - Xf.Origin.Y;
    }
    public float Ground(Vector3 l) => Ground(l.X, l.Z);
    public Vector3 World(Vector3 l) => Xf * l;
    public Vector3 Local(Vector3 w) => Inv * w;
    public float WaterLocal(float lx, float lz)
    {
        if (W == null) return WorldMap.NoWater;
        var wp = Xf * new Vector3(lx, 0, lz);
        float wl = W.WaterLevel(wp.X, wp.Z);
        return wl <= WorldMap.NoWater + 1 ? WorldMap.NoWater : wl - Xf.Origin.Y;
    }
    public bool Wet(float lx, float lz) => WaterLocal(lx, lz) > WorldMap.NoWater + 1 && WaterLocal(lx, lz) > Ground(lx, lz) - 0.3f;
    public float RoadDist(float lx, float lz, bool rail = true)
    {
        if (W == null) return 1e9f;
        var wp = Xf * new Vector3(lx, 0, lz);
        return W.RoadDistance(wp.X, wp.Z, out _, out _, rail);
    }
    /// <summary>Site-local yaw that points local +Z toward the nearest road (or toward the site centre).</summary>
    public float FaceRoad(float lx, float lz)
    {
        if (W != null)
        {
            var wp = Xf * new Vector3(lx, 0, lz);
            float d = W.RoadDistance(wp.X, wp.Z, out var road, out int seg, false);
            if (road != null && d < 60)
            {
                var a = road.Pts[seg]; var b = road.Pts[seg + 1];
                M.SegDist(wp.X, wp.Z, a.x, a.z, b.x, b.z, out float t);
                var p = Inv * new Vector3(a.x + (b.x - a.x) * t, 0, a.z + (b.z - a.z) * t);
                if (d > 0.5f) return MathF.Atan2(p.X - lx, p.Z - lz);
            }
        }
        return MathF.Atan2(-lx, -lz);
    }

    /// <summary>Collision box (site-local transform t, local centre/size).</summary>
    public void ColBox(Transform3D t, Vector3 c, Vector3 size)
    {
        var h = size * 0.5f;
        Span<Vector3> p = stackalloc Vector3[8];
        for (int i = 0; i < 8; i++) p[i] = t * (c + new Vector3((i & 1) == 0 ? -h.X : h.X, (i & 2) == 0 ? -h.Y : h.Y, (i & 4) == 0 ? -h.Z : h.Z));
        void Q(Span<Vector3> pp, int a, int b, int cc, int d) { Col.Add(pp[a]); Col.Add(pp[b]); Col.Add(pp[cc]); Col.Add(pp[a]); Col.Add(pp[cc]); Col.Add(pp[d]); }
        Q(p, 0, 1, 3, 2); Q(p, 4, 6, 7, 5); Q(p, 0, 4, 5, 1); Q(p, 2, 3, 7, 6); Q(p, 0, 2, 6, 4); Q(p, 1, 5, 7, 3);
    }
    /// <summary>Visible + solid box.</summary>
    public void Solid(Transform3D t, Vector3 c, Vector3 size, Color col, bool metal = false)
    {
        Vis(t, c, size, col, metal);
        ColBox(t, c, size);
    }
    public void Vis(Transform3D t, Vector3 c, Vector3 size, Color col, bool metal = false)
    {
        var k = metal ? Metal : Main;
        var o = k.Xf; k.Xf = t; k.Box(c, size, col, true, false); k.Xf = o;
    }
    /// <summary>Box rotated by an extra basis inside transform t.</summary>
    public void VisB(Transform3D t, Vector3 c, Vector3 size, Basis b, Color col, bool solid = false, bool metal = false)
    {
        var tt = t * new Transform3D(b, c);
        Vis(tt, Vector3.Zero, size, col, metal);
        if (solid) ColBox(tt, Vector3.Zero, size);
    }
    public void Cyl(Transform3D t, Vector3 b, float h, float r0, float r1, int seg, Color col, bool solid = false, bool metal = false)
    {
        var k = metal ? Metal : Main;
        var o = k.Xf; k.Xf = t; k.Cylinder(b, h, r0, r1, seg, col); k.Xf = o;
        if (solid) ColBox(t, b + new Vector3(0, h / 2, 0), new Vector3(r0 * 1.6f, h, r0 * 1.6f));
    }
    public void Pipe(Transform3D t, Vector3 a, Vector3 b, float r, Color col, int seg = 5, bool metal = false)
    {
        var k = metal ? Metal : Main;
        var o = k.Xf; k.Xf = t; k.Pipe(a, b, r, r, seg, col); k.Xf = o;
    }
    public void Blob(Transform3D t, Vector3 c, Vector3 r, Color col, uint seed, bool solid = false)
    {
        var o = Main.Xf; Main.Xf = t; Main.Blob(c, r, col, seed, 0.22f); Main.Xf = o;
        if (solid) ColBox(t, c, r * 1.5f);
    }

    public T Add<T>(T n, Transform3D t) where T : Node3D { n.Transform = t * n.Transform; (_captureNodes ?? Root).AddChild(n); _added++; return n; }

    public Interactable Interact(string kind, string prompt, Transform3D t, Vector3 pos, Vector3 size)
    {
        var it = Interactable.Make(kind, prompt, size, pos);
        return Add(it, t);
    }
    public Interactable Container(Transform3D t, Vector3 pos, Vector3 size, string loot, string title)
    {
        var it = Interact("container", $"Search {title.ToLowerInvariant()}", t, pos, size);
        it.Data["id"] = NextId(); it.Data["loot"] = loot; it.Data["title"] = title;
        return it;
    }
    public Marker3D Marker(string name, Transform3D t, Vector3 pos, string group = null)
    {
        var m = new Marker3D { Name = name, Position = pos };
        if (group != null) m.AddToGroup(group);
        return Add(m, t);
    }
    public Marker3D Spawn(string role, Transform3D t, Vector3 pos, string service = null)
    {
        var m = Marker("Spawn_" + role, t, pos, "npc_spawn");
        m.SetMeta("role", role); if (service != null) m.SetMeta("service", service);
        return m;
    }
    public OmniLight3D Light(Transform3D t, Vector3 pos, float range = 6f, float energy = 1.2f, Color? col = null)
    {
        var l = new OmniLight3D { Position = pos, OmniRange = range, LightEnergy = energy, LightColor = col ?? new Color(1f, 0.74f, 0.45f), ShadowEnabled = false, OmniAttenuation = 1.2f, Name = "Light" };
        l.AddToGroup("night_light");
        return Add(l, t);
    }

    public Node3D Finish()
    {
        // Large sites are split into ~20 m cells: better culling, and the Compatibility renderer only applies a
        // handful of lights per mesh, so each cell keeps its own window/lamp lights.
        const float cell = 20f;
        bool split = Radius > 30;
        void Mesh(MeshKit k, Material m, string n, bool shadow = true)
        {
            if (k.Count == 0) return;
            var sh = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off;
            if (!split) { Root.AddChild(new MeshInstance3D { Mesh = k.ToMesh(null, m), Name = n, CastShadow = sh }); return; }
            var cells = new Dictionary<long, MeshKit>();
            for (int i = 0; i + 2 < k.V.Count; i += 3)
            {
                var c = (k.V[i] + k.V[i + 1] + k.V[i + 2]) / 3f;
                long key = ((long)(int)MathF.Floor(c.X / cell) << 32) ^ (uint)(int)MathF.Floor(c.Z / cell);
                if (!cells.TryGetValue(key, out var ck)) cells[key] = ck = new MeshKit();
                for (int j = 0; j < 3; j++) { ck.V.Add(k.V[i + j]); ck.Nrm.Add(k.Nrm[i + j]); ck.Col.Add(k.Col[i + j]); ck.UV.Add(k.UV[i + j]); }
            }
            int idx = 0;
            foreach (var ck in cells.Values) Root.AddChild(new MeshInstance3D { Mesh = ck.ToMesh(null, m), Name = $"{n}{idx++}", CastShadow = sh });
        }
        Mesh(Main, SMat.Main, "Mesh"); Mesh(Metal, SMat.Metal, "MeshMetal"); Mesh(Glass, SMat.GlassLit, "Windows", false); Mesh(GlassDark, SMat.GlassDark, "WindowsDark", false);
        if (Col.Count > 0)
        {
            var body = new StaticBody3D { Name = "Collision", CollisionLayer = 1, CollisionMask = 0 };
            var sh = new ConcavePolygonShape3D { BackfaceCollision = true };
            sh.SetFaces(Col.ToArray());
            body.AddChild(new CollisionShape3D { Shape = sh });
            Root.AddChild(body);
        }
        return Root;
    }
}

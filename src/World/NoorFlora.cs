using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace NF;

/// <summary>
/// Trees, bushes and rocks from Noor's NoorForm packs (assets/noor). Each species has variants and three detail
/// levels: [0] close (LOD1), [1] middle (LOD2), [2] far (LOD3 textured billboard, trees only). Materials are
/// rebuilt on the seasonal wind shader (shaders/noortree.gdshader) so snow, autumn colour and bare birches work.
/// </summary>
public static class NoorFlora
{
    public class Variant { public Mesh[] Lod = new Mesh[3]; public float Height; public string Species = ""; public string File = "";
        /// <summary>File drawn at this size in the game (a pack plant pre-shrunk to sit in Noor's scaled set).</summary>
        public float FileScale = 1f; }

    /// <summary>Which variant a plant uses: from where it was generated, so moving it (BadWORLD) keeps its look.</summary>
    public static int VariantOf(PlantInst p) => (int)(Hash.U(p.VarX, p.VarZ, 77) % (uint)Sets[p.Kind].Length);
    public static readonly Dictionary<Flora, Variant[]> Sets = new();
    static readonly List<ShaderMaterial> _mats = new();
    public static bool Ready;

    static readonly (Flora kind, string dir, string[] species, bool deciduous, float scale)[] Map =
    {
        (Flora.Spruce, "trees", new[] { "Spruce" }, false, 1f),
        (Flora.Pine, "trees", new[] { "Pine" }, false, 1f),
        (Flora.Birch, "trees", new[] { "Birch" }, true, 1f),
        (Flora.Larch, "trees", new[] { "Windswept_juniper" }, false, 1.6f),
        (Flora.DeadTree, "trees", new[] { "Dead_tree", "Bog_snag" }, false, 1f),
        (Flora.Bush, "trees", new[] { "Creeping_juniper" }, false, 1f),
        (Flora.Willow, "trees", new[] { "Dry_shrub" }, true, 1f),
        (Flora.Rock, "rocks", new[] { "Angular_boulder", "Rock_cluster", "Schist_tor" }, false, 0.45f),
        (Flora.Boulder, "rocks", new[] { "Rocky_outcrop", "Stone_pillar" }, false, 1f),
    };
    // Tom's biome vegetation packs (assets/vegetation, see PACK_README.md): two specimens (A/B) x two detail levels per
    // species. Where present they replace NoorForm's close and middle meshes; the far band keeps Noor's billboard,
    // rescaled to the new tree's height. Their foliage has no wind UVs, so the shader derives a gentle flutter.
    // replace = the pack takes over that kind (Noor's billboards stay for the far band); otherwise it is added to Noor's set
    static readonly (Flora kind, string[] species, bool deciduous, bool replace)[] PackMap =
    {
        (Flora.Spruce, new[] { "siberian_spruce", "siberian_fir", "black_spruce", "norway_spruce" }, false, true),
        (Flora.Pine, new[] { "scots_pine", "siberian_stone_pine" }, false, true),
        (Flora.Birch, new[] { "silver_birch", "eurasian_aspen" }, true, true),
        (Flora.Larch, new[] { "siberian_larch", "dahurian_larch" }, true, true),          // gold in autumn, bare in winter
        (Flora.Bush, new[] { "siberian_dwarf_pine" }, false, false),
        (Flora.Willow, new[] { "dwarf_birch" }, true, false),
        (Flora.BerryBush, new[] { "lingonberry", "black_crowberry", "lowbush_blueberry" }, true, true),
    };
    static readonly HashSet<Flora> _packReplaced = new();
    public static bool UsePack = true;

    public static float ScaleOf(Flora f) { if (_packReplaced.Contains(f)) return 1f; foreach (var m in Map) if (m.kind == f) return m.scale; return 1f; }

    public static void Load()
    {
        if (Ready) return;
        var shader = GD.Load<Shader>("res://shaders/noortree.gdshader");
        foreach (var (kind, dir, species, deciduous, _) in Map)
        {
            var list = new List<Variant>();
            foreach (var sp in species)
            {
                string manifest = $"res://assets/noor/{dir}/{sp}.manifest.json";
                for (int v = 1; v <= 10; v++)
                {
                    float height = ReadHeight(manifest, v - 1);
                    var vr = new Variant { Height = height, Species = $"{sp}_{v:00}" };
                    // textured exports ship LOD0/1/3 (lighter meshes): close = LOD0, middle = LOD1; older ones LOD1/2/3
                    bool textured = ResourceLoader.Exists($"res://assets/noor/{dir}/{sp}_{v:00}_LOD0.glb");
                    int[] files = textured ? new[] { 0, 1, 3 } : new[] { 1, 2, 3 };
                    for (int b = 0; b < 3; b++)
                    {
                        string path = $"res://assets/noor/{dir}/{sp}_{v:00}_LOD{files[b]}.glb";
                        if (!ResourceLoader.Exists(path)) continue;
                        vr.Lod[b] = Extract(path, shader, deciduous, height, files[b] == 3);
                        if (b < 2 && vr.Lod[b] != null) vr.File = path;   // the middle detail level, for BadWORLD and placing
                    }
                    if (vr.Lod[0] != null) list.Add(vr);
                }
            }
            if (list.Count > 0) Sets[kind] = list.ToArray();
        }
        if (UsePack) LoadPack(shader);
        Ready = Sets.Count > 0;
        GD.Print($"[NoorFlora] {Sets.Count} kinds, {_mats.Count} materials");
    }

    /// <summary>A small vegetation-pack plant (tundra ground cover) on the seasonal shader, or null if missing.</summary>
    public static Mesh PackPlant(string file, bool deciduous)
    {
        string path = $"res://assets/vegetation/{file}.glb";
        if (!ResourceLoader.Exists(path)) return null;
        var shader = GD.Load<Shader>("res://shaders/noortree.gdshader");
        var m = Extract(path, shader, deciduous, 0.5f, false, true);
        if (m != null) for (int s = 0; s < m.GetSurfaceCount(); s++) if (m.SurfaceGetMaterial(s) is ShaderMaterial sm) { sm.SetShaderParameter("wind_enabled", false); sm.SetShaderParameter("crown_occlusion", 0.2f); }
        return m;
    }

    static void LoadPack(Shader shader)
    {
        foreach (var (kind, species, deciduous, replace) in PackMap)
        {
            Sets.TryGetValue(kind, out var noor);
            var list = new List<Variant>();
            float noorScale = 1f; foreach (var m in Map) if (m.kind == kind) noorScale = m.scale;
            foreach (var sp in species)
                foreach (var letter in new[] { "A", "B" })
                {
                    string p0 = $"res://assets/vegetation/{sp}_{letter}_LOD0.glb", p1 = $"res://assets/vegetation/{sp}_{letter}_LOD1.glb";
                    if (!ResourceLoader.Exists(p0)) continue;
                    var probe = Extract(p0, shader, deciduous, 10f, false, true);
                    if (probe == null) continue;
                    float h = probe.GetAabb().End.Y;
                    var vr = new Variant { Height = h, Species = $"{sp}_{letter}", File = ResourceLoader.Exists(p1) ? p1 : p0 };   // BadWORLD shows and places by these
                    for (int si = 0; si < probe.GetSurfaceCount(); si++) (probe.SurfaceGetMaterial(si) as ShaderMaterial)?.SetShaderParameter("tree_height", h);
                    vr.Lod[0] = probe;
                    vr.Lod[1] = ResourceLoader.Exists(p1) ? Extract(p1, shader, deciduous, h, false, true) : vr.Lod[0];
                    if (!replace && noor != null)
                    {
                        // mixed into Noor's set, which is drawn at Noor's scale: pre-shrink so the pack plant keeps its own size
                        if (noorScale != 1f) for (int b = 0; b < 2; b++) if (vr.Lod[b] is ArrayMesh am) vr.Lod[b] = ScaledCopy(am, 1f / noorScale);
                        vr.FileScale = 1f / noorScale;
                    }
                    else if (Foliage.IsTree[(int)kind])
                    {
                        // far band: an impostor baked from this very tree (TreeImpostors), not Noor's billboard
                        vr.Lod[2] = TreeImpostors.Register(vr.Lod[0], deciduous, _mats);
                    }
                    else if (noor != null && noor.Length > 0)
                    {
                        var nv = noor[list.Count % noor.Length];
                        if (nv.Lod[2] is ArrayMesh bb) vr.Lod[2] = ScaledCopy(bb, h / MathF.Max(1f, nv.Height));
                    }
                    list.Add(vr);
                }
            if (list.Count == 0) continue;
            if (replace || noor == null) { Sets[kind] = list.ToArray(); _packReplaced.Add(kind); }
            else { var all = new List<Variant>(noor); all.AddRange(list); Sets[kind] = all.ToArray(); }
        }
    }

    static ArrayMesh ScaledCopy(ArrayMesh src, float k)
    {
        var m = new ArrayMesh();
        for (int s = 0; s < src.GetSurfaceCount(); s++)
        {
            var arr = src.SurfaceGetArrays(s);
            var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array(); for (int i = 0; i < v.Length; i++) v[i] *= k; arr[(int)Mesh.ArrayType.Vertex] = v;
            m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
            m.SurfaceSetMaterial(s, src.SurfaceGetMaterial(s));
        }
        return m;
    }

    static float ReadHeight(string path, int index)
    {
        try
        {
            using var f = FileAccess.Open(path, FileAccess.ModeFlags.Read);
            using var doc = JsonDocument.Parse(f.GetAsText());
            var vs = doc.RootElement.GetProperty("variants");
            return vs[System.Math.Min(index, vs.GetArrayLength() - 1)].GetProperty("heightMetres").GetSingle();
        }
        catch { return 8f; }
    }

    static Mesh Extract(string path, Shader shader, bool deciduous, float height, bool billboard, bool pack = false)
    {
        var scene = GD.Load<PackedScene>(path).Instantiate<Node3D>();
        var mesh = new ArrayMesh();
        // wood and leaves are separate nodes in the glTF: merge every surface of every mesh node into one mesh
        foreach (var n in scene.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            var xf = mi.Transform;
            for (var par = mi.GetParent() as Node3D; par != null && par != scene; par = par.GetParent() as Node3D) xf = par.Transform * xf;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var arr = mi.Mesh.SurfaceGetArrays(s);
                // the extra UV set arrives as a custom channel (needs format flags we don't need): drop custom channels
                for (int c = (int)Mesh.ArrayType.Custom0; c <= (int)Mesh.ArrayType.Custom3; c++) arr[c] = default;
                if (!xf.IsEqualApprox(Transform3D.Identity))
                {
                    var v = arr[(int)Mesh.ArrayType.Vertex].AsVector3Array(); for (int i = 0; i < v.Length; i++) v[i] = xf * v[i]; arr[(int)Mesh.ArrayType.Vertex] = v;
                    if (arr[(int)Mesh.ArrayType.Normal].VariantType != Godot.Variant.Type.Nil) { var nn = arr[(int)Mesh.ArrayType.Normal].AsVector3Array(); for (int i = 0; i < nn.Length; i++) nn[i] = (xf.Basis * nn[i]).Normalized(); arr[(int)Mesh.ArrayType.Normal] = nn; }
                }
                mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
                var src = mi.GetActiveMaterial(s) as BaseMaterial3D;
                var mat = MakeMat(src, shader, deciduous, height, billboard, pack);
                if (pack) { mat.SetShaderParameter("auto_flutter", true); mat.SetShaderParameter("keep_coverage", 0.35f); }
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, mat);
            }
        }
        scene.Free();
        return mesh.GetSurfaceCount() > 0 ? mesh : null;
    }

    static Shader _leafShader, _opaqueShader;
    /// <summary>The same shader without the cut-out block, for wood, bark and rocks (see CUTOUT_BEGIN in noortree.gdshader).</summary>
    static Shader OpaqueOf(Shader s)
    {
        if (_opaqueShader != null) return _opaqueShader;
        string code = s.Code; int a = code.IndexOf("// CUTOUT_BEGIN"), b = code.IndexOf("// CUTOUT_END");
        if (a < 0 || b < a) return s;
        return _opaqueShader = new Shader { Code = code[..a] + code[(b + "// CUTOUT_END".Length)..] };
    }
    static ShaderMaterial MakeMat(BaseMaterial3D src, Shader shader, bool deciduous, float height, bool billboard, bool pack = false)
    {
        string name = src?.ResourceName ?? "";
        bool isLeaves = name.Contains("Leaves", StringComparison.OrdinalIgnoreCase) || name.Contains("Needle", StringComparison.OrdinalIgnoreCase) || name.Contains("Foliage", StringComparison.OrdinalIgnoreCase);
        bool isBillboard = billboard || name.Contains("Billboard", StringComparison.OrdinalIgnoreCase);
        // leaf cards still cast shadows but don't receive them: self-shadowed cards flip between lit and dark every
        // time the sun steps, which made the whole forest blink
        // (the vegetation-pack crowns are dense and read flat without shading, and Forward+'s softer 4-split
        // shadows don't blink, so those leaves do receive shadows)
        if ((isLeaves && !pack) || isBillboard)
            shader = _leafShader ??= new Shader { Code = shader.Code.Replace("render_mode cull_disabled, depth_draw_opaque, diffuse_burley;", "render_mode cull_disabled, depth_draw_opaque, diffuse_burley, shadows_disabled;") };
        bool cutout = src?.AlbedoTexture != null && (isLeaves || isBillboard || src.Transparency is BaseMaterial3D.TransparencyEnum.AlphaScissor or BaseMaterial3D.TransparencyEnum.AlphaHash);
        if (!cutout) shader = OpaqueOf(shader);
        var m = new ShaderMaterial { Shader = shader };
        m.SetShaderParameter("albedo_tint", src?.AlbedoColor ?? Colors.White);
        if (src?.AlbedoTexture != null) { m.SetShaderParameter("use_albedo_texture", true); m.SetShaderParameter("albedo_texture", src.AlbedoTexture); 
            m.SetShaderParameter("use_alpha_cutoff", cutout); m.SetShaderParameter("alpha_cutoff", src.AlphaScissorThreshold > 0 ? src.AlphaScissorThreshold : 0.5f); }
        if (src?.NormalEnabled == true && src.NormalTexture != null) { m.SetShaderParameter("use_normal_texture", true); m.SetShaderParameter("normal_texture", src.NormalTexture); m.SetShaderParameter("normal_strength", src.NormalScale); }
        m.SetShaderParameter("vertex_shading", !isBillboard);
        m.SetShaderParameter("leaves", isLeaves);
        m.SetShaderParameter("billboard", isBillboard);
        m.SetShaderParameter("deciduous", deciduous);
        m.SetShaderParameter("tree_height", height);
        m.SetShaderParameter("backlight", isLeaves ? 0.25f : 0f);
        if (isLeaves) { m.SetShaderParameter("specular_amount", 0.15f); m.SetShaderParameter("roughness", 0.92f); }
        m.SetShaderParameter("wind_enabled", height > 1.2f || isLeaves);
        _mats.Add(m);
        return m;
    }

    /// <summary>Leaf colour balance and wetness from the sky (golden light, fog, rain).</summary>
    public static void SetMood(Color grade, float wet)
    {
        foreach (var m in _mats) { m.SetShaderParameter("foliage_grade", grade); m.SetShaderParameter("wetness", wet); }
    }

    public static void SetSeason(float snow, Color leafTint, float leafCut, float wind, Vector2 windDir)
    {
        foreach (var m in _mats)
        {
            m.SetShaderParameter("snow_amount", snow);
            m.SetShaderParameter("leaf_tint", leafTint);
            m.SetShaderParameter("leaf_cut", leafCut);
            m.SetShaderParameter("wind_strength", 0.25f + wind * 1.4f);
            m.SetShaderParameter("wind_direction", new Vector3(windDir.X, 0, windDir.Y));
        }
    }
}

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
    public class Variant { public Mesh[] Lod = new Mesh[3]; public float Height; public string Species = ""; public string File = ""; }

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
    public static float ScaleOf(Flora f) { foreach (var m in Map) if (m.kind == f) return m.scale; return 1f; }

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
        Ready = Sets.Count > 0;
        GD.Print($"[NoorFlora] {Sets.Count} kinds, {_mats.Count} materials");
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

    static Mesh Extract(string path, Shader shader, bool deciduous, float height, bool billboard)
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
                mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, MakeMat(src, shader, deciduous, height, billboard));
            }
        }
        scene.Free();
        return mesh.GetSurfaceCount() > 0 ? mesh : null;
    }

    static Shader _leafShader;
    static ShaderMaterial MakeMat(BaseMaterial3D src, Shader shader, bool deciduous, float height, bool billboard)
    {
        string name = src?.ResourceName ?? "";
        bool isLeaves = name.Contains("Leaves", StringComparison.OrdinalIgnoreCase) || name.Contains("Needle", StringComparison.OrdinalIgnoreCase) || name.Contains("Foliage", StringComparison.OrdinalIgnoreCase);
        bool isBillboard = billboard || name.Contains("Billboard", StringComparison.OrdinalIgnoreCase);
        // leaf cards still cast shadows but don't receive them: self-shadowed cards flip between lit and dark every
        // time the sun steps, which made the whole forest blink
        if (isLeaves || isBillboard)
            shader = _leafShader ??= new Shader { Code = shader.Code.Replace("render_mode cull_disabled, depth_draw_opaque;", "render_mode cull_disabled, depth_draw_opaque, shadows_disabled;") };
        var m = new ShaderMaterial { Shader = shader };
        m.SetShaderParameter("albedo_tint", src?.AlbedoColor ?? Colors.White);
        if (src?.AlbedoTexture != null) { m.SetShaderParameter("use_albedo_texture", true); m.SetShaderParameter("albedo_texture", src.AlbedoTexture); m.SetShaderParameter("use_alpha_cutoff", true); m.SetShaderParameter("alpha_cutoff", src.AlphaScissorThreshold > 0 ? src.AlphaScissorThreshold : 0.5f); }
        if (src?.NormalEnabled == true && src.NormalTexture != null) { m.SetShaderParameter("use_normal_texture", true); m.SetShaderParameter("normal_texture", src.NormalTexture); m.SetShaderParameter("normal_strength", src.NormalScale); }
        m.SetShaderParameter("vertex_shading", !isBillboard);
        m.SetShaderParameter("leaves", isLeaves);
        m.SetShaderParameter("billboard", isBillboard);
        m.SetShaderParameter("deciduous", deciduous);
        m.SetShaderParameter("tree_height", height);
        m.SetShaderParameter("backlight", isLeaves ? 0.25f : 0f);
        m.SetShaderParameter("wind_enabled", height > 1.2f || isLeaves);
        _mats.Add(m);
        return m;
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

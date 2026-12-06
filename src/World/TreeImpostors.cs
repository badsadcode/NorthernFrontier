using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>
/// Distant trees as impostors (ported from JustBad's VegetationImpostors, which has it from Baltic Drive / Thornwake).
/// Beyond the middle band a tree is a few pixels tall, yet a 3D tree still sends thousands of leaf cards through the
/// GPU, and Noor's old flat billboards read as sticks. An impostor draws the same tree as one quad showing a picture of
/// its own model. At start-up every vegetation-pack tree variant is rendered unlit from 8 sides and from straight
/// above, four times (colour, crown normal, leaf mask, bare branches), into texture arrays; tree_impostor.gdshader
/// blends the two side views nearest the camera and lights them like the 3D leaves.
/// Each variant gets its own impostor quad + material as its far mesh (Variant.Lod[2]); they show once the bake is done.
/// </summary>
public static class TreeImpostors
{
    public const int Views = 8, Frames = Views + 1, Resolution = 128;

    class Entry { public Mesh Source; public ShaderMaterial Mat; public bool Deciduous; }
    static readonly List<Entry> _entries = new();
    static ArrayMesh _quadArrays;
    public static bool Ready { get; private set; }
    static bool _baking;

    /// <summary>The far mesh for a tree variant: a quad drawn by its own impostor material (seasons set via NoorFlora).</summary>
    public static ArrayMesh Register(Mesh source, bool deciduous, List<ShaderMaterial> seasonal)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/tree_impostor.gdshader") };
        mat.SetShaderParameter("layer_base", _entries.Count * Frames);
        mat.SetShaderParameter("views", Views);
        mat.SetShaderParameter("deciduous", deciduous);
        _entries.Add(new Entry { Source = source, Mat = mat, Deciduous = deciduous });
        seasonal.Add(mat);
        var quad = new ArrayMesh();
        var arrays = new Godot.Collections.Array(); arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { new Vector3(-.5f, 0, 0), new Vector3(.5f, 0, 0), new Vector3(.5f, 1, 0), new Vector3(-.5f, 1, 0) };
        arrays[(int)Mesh.ArrayType.TexUV] = new[] { new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0), new Vector2(0, 0) };
        arrays[(int)Mesh.ArrayType.Normal] = new[] { Vector3.Back, Vector3.Back, Vector3.Back, Vector3.Back };
        arrays[(int)Mesh.ArrayType.Index] = new[] { 0, 2, 1, 0, 3, 2 };
        quad.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        quad.SurfaceSetMaterial(0, mat);
        // moved in the vertex shader: a box big enough for any tree, so culling never drops one
        quad.CustomAabb = new Aabb(new Vector3(-20, -2, -20), new Vector3(40, 45, 40));
        return quad;
    }

    /// <summary>Render every registered variant's views (a batch per pair of frames) under <paramref name="host"/>.</summary>
    public static async void Bake(Node host)
    {
        if (Ready || _baking || _entries.Count == 0) return;
        if (DisplayServer.GetName() == "headless") return;   // nothing draws headless
        _baking = true;
        ulong started = Time.GetTicksMsec();
        var bakeShader = GD.Load<Shader>("res://shaders/tree_impostor_bake.gdshader");
        int n = _entries.Count;
        var albedoAt = new Image[n * Frames]; var normalAt = new Image[n * Frames]; var maskAt = new Image[n * Frames]; var bareAt = new Image[n * Frames];
        const int Batch = 8;
        for (int first = 0; first < n; first += Batch)
        {
            int count = Math.Min(Batch, n - first);
            var viewports = new List<SubViewport>(); var materials = new List<ShaderMaterial>();
            for (int s = first; s < first + count; s++)
            {
                var e = _entries[s];
                var world = new World3D();
                var inst = new MeshInstance3D { Mesh = e.Source, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                for (int surf = 0; surf < e.Source.GetSurfaceCount(); surf++)
                {
                    var bake = BakeMaterial(bakeShader, e.Source.SurfaceGetMaterial(surf) as ShaderMaterial);
                    inst.SetSurfaceOverrideMaterial(surf, bake); materials.Add(bake);
                }
                var box = e.Source.GetAabb();
                float half = Math.Max(Math.Max(Math.Abs(box.Position.X), Math.Abs(box.End.X)), Math.Max(Math.Abs(box.Position.Z), Math.Abs(box.End.Z)));
                float size = Math.Max(1, Math.Max(box.Size.Y, half * 2) * 1.04f);
                float bottom = box.Position.Y - size * .01f;
                var centre = new Vector3(0, bottom + size * .5f, 0);
                e.Mat.SetShaderParameter("view_size", size); e.Mat.SetShaderParameter("view_bottom", bottom);
                for (int v = 0; v < Frames; v++)
                {
                    var vp = new SubViewport
                    {
                        Size = new Vector2I(Resolution, Resolution), TransparentBg = true, OwnWorld3D = false, World3D = world,
                        RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, Msaa3D = Viewport.Msaa.Disabled,
                        ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled, UseTaa = false,
                    };
                    var cam = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Current = true, Size = size, Near = .05f, Far = size * 4 };
                    vp.AddChild(cam);
                    if (v == 0) vp.AddChild(inst);
                    host.AddChild(vp);
                    if (v < Views) { float a = v * Mathf.Tau / Views; cam.LookAtFromPosition(centre + new Vector3(Mathf.Sin(a), 0, Mathf.Cos(a)) * size * 2, centre, Vector3.Up); }
                    else cam.LookAtFromPosition(centre + Vector3.Up * size * 2, centre, Vector3.Forward);
                    viewports.Add(vp);
                }
            }
            for (int mode = 0; mode < 4; mode++)
            {
                foreach (var m in materials) m.SetShaderParameter("mode", mode);
                foreach (var vp in viewports) vp.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
                await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                await host.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                var target = mode switch { 0 => albedoAt, 1 => normalAt, 2 => maskAt, _ => bareAt };
                for (int i = 0; i < viewports.Count; i++) { var img = viewports[i].GetTexture().GetImage(); img.Convert(Image.Format.Rgba8); target[first * Frames + i] = img; }
            }
            foreach (var vp in viewports) vp.QueueFree();
        }
        // the leaf mask goes into the normal's alpha; transparent pixels take the nearest colour so mips don't darken edges
        var normData = new byte[n * Frames][];
        for (int k = 0; k < normalAt.Length; k++)
        {
            var nd = normalAt[k].GetData(); var md = maskAt[k].GetData();
            for (int i = 0; i < nd.Length; i += 4) nd[i + 3] = md[i + 3] > 0 ? md[i] : (byte)0;
            normData[k] = nd;
        }
        var albData = albedoAt.Select(i => i.GetData()).ToArray(); var bareData = bareAt.Select(i => i.GetData()).ToArray();
        Parallel.For(0, n * Frames, k => { albData[k] = Dilate(albData[k]); bareData[k] = Dilate(bareData[k]); normData[k] = DilateKeepAlpha(normData[k], albData[k]); });
        Texture2DArray Make(byte[][] data)
        {
            var imgs = new Godot.Collections.Array<Image>();
            foreach (var d in data) { var im = Image.CreateFromData(Resolution, Resolution, false, Image.Format.Rgba8, d); im.GenerateMipmaps(); imgs.Add(im); }
            var arr = new Texture2DArray(); arr.CreateFromImages(imgs); return arr;
        }
        var albArr = Make(albData); var nrmArr = Make(normData); var bareArr = Make(bareData);
        foreach (var e in _entries)
        {
            e.Mat.SetShaderParameter("albedo_frames", albArr); e.Mat.SetShaderParameter("normal_frames", nrmArr);
            e.Mat.SetShaderParameter("bare_frames", bareArr); e.Mat.SetShaderParameter("ready", true);
        }
        // dev: --impostor-dump=<dir> writes each variant's views as strips (colour, then bare) to check the bake
        if (OS.GetCmdlineUserArgs().FirstOrDefault(x => x.StartsWith("--impostor-dump=")) is { } dump)
        {
            string dir = dump["--impostor-dump=".Length..]; DirAccess.MakeDirRecursiveAbsolute(dir);
            for (int s = 0; s < n; s++)
            {
                var strip = Image.CreateEmpty(Resolution * Frames, Resolution * 2, false, Image.Format.Rgba8);
                for (int v = 0; v < Frames; v++)
                {
                    strip.BlitRect(Image.CreateFromData(Resolution, Resolution, false, Image.Format.Rgba8, albData[s * Frames + v]), new Rect2I(0, 0, Resolution, Resolution), new Vector2I(v * Resolution, 0));
                    strip.BlitRect(Image.CreateFromData(Resolution, Resolution, false, Image.Format.Rgba8, bareData[s * Frames + v]), new Rect2I(0, 0, Resolution, Resolution), new Vector2I(v * Resolution, Resolution));
                }
                strip.SavePng($"{dir}/impostor_{s:00}.png");
            }
        }
        Ready = true; _baking = false;
        GD.Print($"[TreeImpostors] {n} tree variants x {Frames} views baked in {Time.GetTicksMsec() - started} ms");
    }

    /// <summary>An unlit bake material with the same texture, vertex colours, cut-out and crown as the tree's own.</summary>
    static ShaderMaterial BakeMaterial(Shader shader, ShaderMaterial src)
    {
        var b = new ShaderMaterial { Shader = shader };
        if (src == null) return b;
        foreach (var p in new[] { "albedo_texture", "use_albedo_texture", "albedo_tint", "use_alpha_cutoff", "alpha_cutoff", "leaves", "vertex_shading", "tree_height" })
            b.SetShaderParameter(p, src.GetShaderParameter(p));
        return b;
    }

    // fill transparent pixels' colour from their neighbours (alpha stays 0), so smaller mips keep the leaf colour
    static byte[] Dilate(byte[] data)
    {
        int w = Resolution, h = Resolution;
        for (int pass = 0; pass < 6; pass++)
        {
            var next = (byte[])data.Clone(); bool changed = false;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4; if (data[i + 3] > 0) continue;
                    int r = 0, g = 0, b = 0, c = 0;
                    for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                    {
                        int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                        int j = (yy * w + xx) * 4; if (data[j + 3] == 0) continue;
                        r += data[j]; g += data[j + 1]; b += data[j + 2]; c++;
                    }
                    if (c == 0) continue;
                    next[i] = (byte)(r / c); next[i + 1] = (byte)(g / c); next[i + 2] = (byte)(b / c); next[i + 3] = 1; changed = true;
                }
            data = next; if (!changed) break;
        }
        for (int i = 3; i < data.Length; i += 4) if (data[i] == 1) data[i] = 0;
        return data;
    }

    // the normal array's alpha is the leaf mask, not coverage: dilate its colour using the albedo's coverage
    static byte[] DilateKeepAlpha(byte[] normal, byte[] albedo)
    {
        var tmp = (byte[])normal.Clone();
        for (int i = 3; i < tmp.Length; i += 4) tmp[i] = albedo[i];
        tmp = Dilate(tmp);
        for (int i = 0; i < tmp.Length; i += 4) { normal[i] = tmp[i]; normal[i + 1] = tmp[i + 1]; normal[i + 2] = tmp[i + 2]; }
        return normal;
    }
}

using Godot;

namespace NF;

/// <summary>
/// Hand-painted terrain layers (meadow, forest floor, dirt, rock, shore, snow) as two Texture2DArrays.
/// Slice order is shared with shaders/terrain.gdshader; see assets/textures/terrain/LAYERS.md.
/// </summary>
public static class TerrainTextures
{
    public static void Bind(ShaderMaterial m)
    {
        var alb = GD.Load<TextureLayered>("res://assets/textures/terrain/terrain_albedo_array.png");
        var nrm = GD.Load<TextureLayered>("res://assets/textures/terrain/terrain_normal_array.png");
        if (alb == null || nrm == null) { GD.PushWarning("[Terrain] texture arrays missing; using plain colours"); m.SetShaderParameter("textured", false); return; }
        m.SetShaderParameter("layers_albedo", alb);
        m.SetShaderParameter("layers_normal", nrm);
    }

    /// <summary>Quality 0 keeps the cheap flat-colour terrain.</summary>
    public static void SetQuality(ShaderMaterial m, int q)
    {
        m.SetShaderParameter("textured", q > 0);
        m.SetShaderParameter("detail_far", q >= 2 ? 360f : 260f);
    }
}

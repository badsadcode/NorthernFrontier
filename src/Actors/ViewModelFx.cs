using Godot;
using System.Collections.Generic;

namespace NF;

/// <summary>Makes the first-person weapon render relative to the camera (see shaders/viewmodel.gdshader): far from the
/// world origin, float rounding otherwise makes the gun and its parts twitch independently.</summary>
public static class ViewModelFx
{
    static Shader _shader;

    /// <summary>Swap every surface of the held model to the viewmodel shader. Call once after parenting it under the camera.</summary>
    public static void Apply(Node3D root)
    {
        _shader ??= GD.Load<Shader>("res://shaders/viewmodel.gdshader");
        foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            mi.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off; // the shadow pass would use the wrong space
            if (mi.Mesh == null) continue;
            for (int s = 0; s < mi.Mesh.GetSurfaceCount(); s++)
            {
                var src = mi.GetActiveMaterial(s) as BaseMaterial3D;
                if (src != null && src.Transparency != BaseMaterial3D.TransparencyEnum.Disabled) continue; // glass: leave as is
                var m = new ShaderMaterial { Shader = _shader };
                if (src != null)
                {
                    m.SetShaderParameter("albedo", src.AlbedoColor);
                    if (src.AlbedoTexture != null) { m.SetShaderParameter("use_texture", true); m.SetShaderParameter("albedo_texture", src.AlbedoTexture); }
                    m.SetShaderParameter("use_vertex_color", src.VertexColorUseAsAlbedo);
                    m.SetShaderParameter("metallic", src.Metallic);
                    m.SetShaderParameter("roughness", src.Roughness);
                    if (src.EmissionEnabled) m.SetShaderParameter("emission", src.Emission * src.EmissionEnergyMultiplier);
                }
                mi.SetSurfaceOverrideMaterial(s, m);
            }
        }
    }

    /// <summary>Refresh each mesh's mesh-to-camera transform (call every frame after the viewmodel moved).</summary>
    public static void Update(Node3D root, Node3D cam)
    {
        foreach (var n in root.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mi = (MeshInstance3D)n;
            var rel = Transform3D.Identity;
            Node p = mi;
            while (p is Node3D p3 && p != cam) { rel = p3.Transform * rel; p = p.GetParent(); }
            if (p != cam) continue;
            var proj = new Projection(rel);
            for (int s = 0; s < mi.GetSurfaceOverrideMaterialCount(); s++)
                if (mi.GetSurfaceOverrideMaterial(s) is ShaderMaterial sm) sm.SetShaderParameter("vm_xform", proj);
        }
    }
}

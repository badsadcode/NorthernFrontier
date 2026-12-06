using System;
using System.Diagnostics;
using Godot;

namespace NF;

/// <summary>
/// Public entry point for architecture. Builds a settlement or point of interest as one Node3D placed at its
/// world position (rotation Y = Rot) containing merged meshes, one static collision body (layer 1),
/// Interactables (layer 8) and Marker3D hooks. See src/Core/Interactable.cs for the interactable kinds and
/// the Structures report for groups: npc_spawn (meta role/service), night_light, chimney, note_spot, vehicle_spot,
/// and home_slot_* markers in properties.
/// </summary>
public static class StructureBuilder
{
    public static double LastMs;

    public static Node3D BuildSettlement(Settlement s, WorldMap w)
    {
        var sw = Stopwatch.StartNew();
        var site = new Site(w, new Vector3(s.X, s.Y, s.Z), s.Rot, Hash.U(s.Id, 991, w?.Seed ?? 1), $"town{s.Id}", "Town_" + s.Name, s.Radius);
        Settlements.Build(site, s);
        var n = site.Finish();
        n.SetMeta("settlement", s.Id);
        n.Transform = NfBadWorld.Lift(NfBadWorld.SettlementId(s)) * n.Transform;   // Tom's height/tilt from BadWORLD
        LastMs = sw.Elapsed.TotalMilliseconds;
        return n;
    }

    public static Node3D BuildPoi(Poi p, WorldMap w)
    {
        var sw = Stopwatch.StartNew();
        var site = new Site(w, new Vector3(p.X, p.Y, p.Z), p.Rot, p.Seed, $"poi{p.Id}", $"Poi{p.Id}_{p.Kind}", p.Radius);
        try { Pois.Build(site, p); }
        catch (Exception e) { GD.PushError($"[Structures] {p.Kind} #{p.Id}: {e}"); }
        var n = site.Finish();
        n.SetMeta("poi", p.Id);
        n.Transform = NfBadWorld.Lift(NfBadWorld.PoiId(p)) * n.Transform;
        LastMs = sw.Elapsed.TotalMilliseconds;
        return n;
    }

    /// <summary>0 = day, 1 = night: lit windows glow (shared material, call once per frame or on change).</summary>
    public static void SetNight(float night)
    {
        SMat.GlassLit.EmissionEnergyMultiplier = 0.08f + 1.6f * Math.Clamp(night, 0, 1);
    }
}

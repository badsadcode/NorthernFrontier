using System;
using System.Collections.Generic;
using Godot;

namespace NF;

public enum TrackKind { Hoof, Paw, Bird, Boot, Droppings, Blood, Bed, Feeding }

/// <summary>
/// Signs of animal activity: footprints, droppings, beds, feeding spots and blood trails.
/// Stored in a ring buffer and drawn as one MultiMesh (shapes drawn by a shader). Tracks age: fresh ones are dark
/// and crisp, old ones fade; snow makes them easier to read, rain washes them away faster.
/// </summary>
public partial class Tracks : Node3D
{
    public static Tracks I;
    public struct Sign { public Vector3 Pos, Dir; public TrackKind Kind; public float Size; public string Species; public double Made; public bool Running; public bool Live; public byte Sub; }
    // blood sub-kinds (Sign.Sub): what kind of wound left it; a Bed with Sub > 0 has blood in it
    public const byte BloodPlain = 1, BloodBright = 2, BloodDark = 3, BloodDrops = 4;
    const int Max = 4000;
    readonly Sign[] _s = new Sign[Max];
    int _head;
    MultiMeshInstance3D _mmi; MultiMesh _mm; ShaderMaterial _mat;
    bool _dirty; double _lastRebuild;
    public int Highlight = -1;

    public override void _Ready()
    {
        I = this;
        _mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/tracks.gdshader") };
        var quad = new PlaneMesh { Size = new Vector2(1, 1), Material = _mat };
        _mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = quad, InstanceCount = Max, VisibleInstanceCount = 0 };
        _mmi = new MultiMeshInstance3D { Multimesh = _mm, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Name = "TrackDecals" };
        AddChild(_mmi);
    }

    public void Add(Vector3 p, TrackKind k, Vector3 dir, float size, string species, bool running = false, double age = 0, byte sub = 0)
    {
        var W = G.World;
        p.Y = W.GroundHeight(p.X, p.Z) + 0.03f;
        if (W.WaterDepth(p.X, p.Z) > 0.05f && !(GameWorld.I?.Water?.Frozen ?? false)) return;
        _s[_head] = new Sign { Pos = p, Dir = dir.LengthSquared() > 0.001f ? new Vector3(dir.X, 0, dir.Z).Normalized() : Vector3.Forward, Kind = k, Size = size, Species = species, Made = G.State.Minutes - age, Running = running, Live = true, Sub = sub };
        _head = (_head + 1) % Max;
        _dirty = true;
    }

    public void SetSnow(float s) => _mat?.SetShaderParameter("snow", s);

    /// <summary>Hours a sign stays readable (rain shortens it, snow lengthens).</summary>
    static float LifeHours(TrackKind k)
    {
        float baseH = k switch { TrackKind.Droppings => 72, TrackKind.Bed => 48, TrackKind.Blood => 10, TrackKind.Feeding => 36, TrackKind.Boot => 8, _ => 20 };
        var w = GameWorld.I?.Sky.Now ?? default;
        // rain washes blood away much faster than prints; on snow a blood trail stays red for a long time
        float rain = k == TrackKind.Blood ? 0.8f : 0.5f, snow = k == TrackKind.Blood ? 1.5f : 0.5f;
        return baseH * (1f - w.Rain * rain) * (1f + (GameWorld.I?.SnowCover ?? 0) * snow);
    }
    public float Freshness(in Sign s) => M.Clamp01(1f - (float)((G.State.Minutes - s.Made) / 60.0) / LifeHours(s.Kind));

    public override void _Process(double delta)
    {
        if (G.State == null) return;
        double now = Time.GetTicksMsec() / 1000.0;
        if (!_dirty && now - _lastRebuild < 2.0) return;
        _dirty = false; _lastRebuild = now;
        var cam = GetViewport().GetCamera3D(); if (cam == null) return;
        var cp = cam.GlobalPosition;
        int n = 0;
        var buf = new float[Max * 16];
        for (int i = 0; i < Max; i++)
        {
            ref var s = ref _s[i];
            if (!s.Live) continue;
            float f = Freshness(s);
            if (f <= 0) { s.Live = false; continue; }
            if (s.Pos.DistanceSquaredTo(cp) > 60 * 60) continue;
            float yaw = MathF.Atan2(s.Dir.X, s.Dir.Z);
            float sz = s.Size * (s.Kind == TrackKind.Bed ? 1.6f : s.Kind == TrackKind.Feeding ? 1.2f : 1f);
            var b = new Basis(Vector3.Up, yaw).Scaled(new Vector3(sz, 1, sz * (s.Kind is TrackKind.Hoof or TrackKind.Boot ? 1.3f : 1f)));
            int o = n * 16;
            buf[o] = b.X.X; buf[o + 1] = b.Y.X; buf[o + 2] = b.Z.X; buf[o + 3] = s.Pos.X;
            buf[o + 4] = b.X.Y; buf[o + 5] = b.Y.Y; buf[o + 6] = b.Z.Y; buf[o + 7] = s.Pos.Y;
            buf[o + 8] = b.X.Z; buf[o + 9] = b.Y.Z; buf[o + 10] = b.Z.Z; buf[o + 11] = s.Pos.Z;
            buf[o + 12] = (int)s.Kind / 16f; buf[o + 13] = f; buf[o + 14] = i == Highlight ? 1 : 0; buf[o + 15] = s.Sub * 0.2f + (i * 0.618f) % 1f * 0.19f;   // sub-kind in 0.2 steps, a little random below
            n++;
        }
        if (n > 0) { Array.Resize(ref buf, Max * 16); _mm.Buffer = buf; }
        _mm.VisibleInstanceCount = n;
    }

    /// <summary>The sign nearest to the ray (for "read the track" UI). Returns index or -1.</summary>
    public int Pick(Vector3 from, Vector3 dir, float maxDist = 5f)
    {
        int best = -1; float bd = 0.6f;
        for (int i = 0; i < Max; i++)
        {
            ref var s = ref _s[i];
            if (!s.Live) continue;
            var to = s.Pos - from; float t = to.Dot(dir);
            if (t < 0 || t > maxDist + 2) continue;
            if (s.Pos.DistanceTo(Player.I.GlobalPosition) > maxDist) continue;
            float d = (from + dir * t).DistanceTo(s.Pos);
            if (d < bd) { bd = d; best = i; }
        }
        if (best != Highlight) { Highlight = best; _dirty = true; }
        return best;
    }
    public Sign Get(int i) => _s[i];

    public string Describe(int i)
    {
        var s = _s[i];
        int skill = Skills.Level("tracking");
        Db.Animals.TryGetValue(s.Species ?? "", out var a);
        string who = s.Species == "player" ? "Your own boot prints" : s.Species?.StartsWith("npc") == true ? "Boot prints" : a != null ? a.Name : "Unknown animal";
        if (skill < 2 && s.Species != "player" && s.Kind is TrackKind.Hoof or TrackKind.Paw && a != null)
            who = s.Kind == TrackKind.Hoof ? (a.Class >= 4 ? "Large hoofed animal" : "Hoofed animal") : (a.Class >= 4 ? "Very large paw prints" : "Paw prints");
        string what = s.Kind switch { TrackKind.Droppings => "droppings", TrackKind.Blood => "blood", TrackKind.Bed => "bedding spot", TrackKind.Feeding => "feeding signs", _ => "tracks" };
        float hours = (float)((G.State.Minutes - s.Made) / 60.0);
        string age = hours < 1 ? "very fresh" : hours < 4 ? $"fresh, ~{MathF.Round(hours)} h" : hours < 12 ? $"a few hours old (~{MathF.Round(hours)} h)" : hours < 30 ? "about a day old" : "old";
        string dir = s.Kind is TrackKind.Hoof or TrackKind.Paw or TrackKind.Bird or TrackKind.Boot or TrackKind.Blood ? $", heading {Compass(s.Dir)}" : "";
        string gait = s.Running && skill >= 1 ? ", running" : "";
        string blood = s.Kind == TrackKind.Blood ? s.Sub switch
        {
            BloodBright => skill >= 1 ? " Bright, frothy blood: a lung or heart shot. It won't go far." : " A lot of bright blood. It won't go far.",
            BloodDark => skill >= 1 ? " Dark blood, bits of stomach: a gut shot. It will lie down soon; give it time before you follow." : " Dark blood. A bad wound.",
            BloodDrops => skill >= 1 ? " Sparse drops, a bone chip: a leg hit. It can run a long way." : " A few drops of blood.",
            _ => s.Size > 0.35f ? " Heavy bleeding — it won't go far." : " A light wound.",
        } : s.Kind == TrackKind.Bed && s.Sub > 0 ? " Blood in the bed: it lay here wounded, and you pushed it on." : "";
        return $"{who} — {what} ({age}{dir}{gait}).{blood}";
    }
    public static string Compass(Vector3 d)
    {
        float a = MathF.Atan2(d.X, -d.Z) * 180f / MathF.PI; if (a < 0) a += 360;
        string[] n = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };
        return n[(int)MathF.Round(a / 45f) % 8];
    }
}

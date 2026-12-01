using System;
using System.Collections.Generic;
using Godot;

namespace NF;

public enum HitZone { Body, Vitals, Head, Neck, Leg }

/// <summary>Something bullets can hit that isn't world geometry: animals, people, the dog.</summary>
public interface IShootable
{
    Vector3 Center { get; }
    float Radius { get; }                 // broad-phase sphere
    bool Alive { get; }
    /// <summary>Ray vs. hit spheres; returns distance along the ray or -1.</summary>
    float Raycast(Vector3 from, Vector3 dir, float maxDist, out HitZone zone);
    void TakeHit(HitInfo h);
}

public class HitInfo
{
    public float Damage; public HitZone Zone; public Vector3 Point, Dir; public int AmmoClass; public string AmmoId; public object Shooter; public bool Melee;
}

/// <summary>Simple projectile ballistics: gravity drop, flight time, ray steps against world + creatures.</summary>
public partial class Ballistics : Node3D
{
    public static Ballistics I;
    public readonly List<IShootable> Targets = new();
    class Shot { public Vector3 Pos, Vel; public float Life, Damage; public int Class; public string Ammo; public object Shooter; public MeshInstance3D Trail; public bool Arrow, Flare; }
    readonly List<Shot> _shots = new();
    static Mesh _arrowMesh, _flareMesh;
    public event Action<Vector3, object, float> Gunshot; // position, shooter, loudness metres

    public override void _Ready() { I = this; }

    public void Fire(Vector3 origin, Vector3 dir, float velocity, float damage, int ammoClass, string ammoId, object shooter, bool arrow = false, bool flare = false)
    {
        var s = new Shot { Pos = origin, Vel = dir.Normalized() * velocity, Life = 4f, Damage = damage, Class = ammoClass, Ammo = ammoId, Shooter = shooter, Arrow = arrow, Flare = flare };
        if (arrow || flare)
        {
            _arrowMesh ??= MakeArrow(); _flareMesh ??= new SphereMesh { Radius = 0.08f, Height = 0.16f, Material = new StandardMaterial3D { EmissionEnabled = true, Emission = new Color(1, 0.2f, 0.1f), EmissionEnergyMultiplier = 6, AlbedoColor = new Color(1, 0.3f, 0.2f) } };
            s.Trail = new MeshInstance3D { Mesh = flare ? _flareMesh : _arrowMesh };
            AddChild(s.Trail);
            s.Trail.GlobalPosition = origin;
            if (flare) s.Trail.AddChild(new OmniLight3D { LightColor = new Color(1, 0.3f, 0.2f), LightEnergy = 4, OmniRange = 40 });
        }
        _shots.Add(s);
    }

    static Mesh MakeArrow()
    {
        var k = new MeshKit();
        k.Pipe(new Vector3(0, 0, -0.4f), new Vector3(0, 0, 0.35f), 0.006f, 0.006f, 4, new Color("#7a5a3a"));
        k.Pipe(new Vector3(0, 0, 0.35f), new Vector3(0, 0, 0.42f), 0.012f, 0.0f, 4, new Color("#555555"));
        k.Quad(new Vector3(0, 0, -0.4f), new Vector3(0, 0.03f, -0.36f), new Vector3(0, 0.03f, -0.26f), new Vector3(0, 0, -0.3f), new Color("#c02020"));
        return k.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        var space = GetWorld3D().DirectSpaceState;
        for (int i = _shots.Count - 1; i >= 0; i--)
        {
            var s = _shots[i];
            s.Life -= dt;
            var next = s.Pos + s.Vel * dt + new Vector3(0, -9.81f * 0.5f * dt * dt, 0);
            s.Vel += new Vector3(0, -9.81f * dt * (s.Flare ? 0.3f : 1f), 0);
            s.Vel *= 1f - 0.03f * dt; // drag
            var seg = next - s.Pos; float len = seg.Length();
            var dir = len > 0 ? seg / len : Vector3.Forward;
            // world
            var q = PhysicsRayQueryParameters3D.Create(s.Pos, next, 1);
            var hit = space.IntersectRay(q);
            float worldD = hit.Count > 0 ? s.Pos.DistanceTo((Vector3)hit["position"]) : float.MaxValue;
            // creatures
            IShootable best = null; float bestD = float.MaxValue; HitZone bz = HitZone.Body;
            foreach (var t in Targets)
            {
                if (!t.Alive || t == s.Shooter) continue;
                var c = t.Center; float r = t.Radius;
                // broad phase: distance from segment to center
                float sd = M.SegDist(c.X, c.Z, s.Pos.X, s.Pos.Z, next.X, next.Z, out _);
                if (sd > r + 0.5f) continue;
                float d = t.Raycast(s.Pos, dir, len, out var z);
                if (d >= 0 && d < bestD) { bestD = d; best = t; bz = z; }
            }
            if (best != null && bestD < worldD)
            {
                var p = s.Pos + dir * bestD;
                float speedFrac = s.Vel.Length() / MathF.Max(1, s.Vel.Length() + 0.0001f);
                best.TakeHit(new HitInfo { Damage = s.Damage, Zone = bz, Point = p, Dir = dir, AmmoClass = s.Class, AmmoId = s.Ammo, Shooter = s.Shooter });
                Audio.Play3D("impact_flesh", p, -4);
                Kill(i); continue;
            }
            if (hit.Count > 0)
            {
                var p = (Vector3)hit["position"];
                var col = hit["collider"].AsGodotObject();
                bool wood = col is StaticBody3D sb && !sb.Name.ToString().StartsWith("Ground");
                Audio.Play3D(wood ? "impact_wood" : "impact_dirt", p, -6);
                Effects.Puff(p, (Vector3)hit["normal"], wood ? new Color(0.5f, 0.4f, 0.3f) : new Color(0.45f, 0.4f, 0.32f));
                if (s.Arrow && s.Trail != null) { s.Trail.GlobalPosition = p - dir * 0.3f; s.Trail = null; } // arrow stays stuck
                Kill(i); continue;
            }
            // water splash
            float wl = G.World?.WaterLevel(next.X, next.Z) ?? WorldMap.NoWater;
            if (wl > WorldMap.NoWater + 1 && next.Y < wl && s.Pos.Y >= wl) { Audio.Play3D("splash", next, -8); Effects.Puff(new Vector3(next.X, wl, next.Z), Vector3.Up, new Color(0.8f, 0.85f, 0.9f)); Kill(i); continue; }
            s.Pos = next;
            if (s.Trail != null) { s.Trail.GlobalPosition = s.Pos; if (s.Vel.LengthSquared() > 0.01f) s.Trail.LookAt(s.Pos + s.Vel, Vector3.Up); s.Trail.RotateObjectLocal(Vector3.Up, MathF.PI); }
            if (s.Life <= 0 || s.Pos.Y < -200) Kill(i);
        }
    }
    void Kill(int i)
    {
        var s = _shots[i];
        if (s.Trail != null) { var t = s.Trail; if (s.Flare) GetTree().CreateTimer(8).Timeout += () => { if (IsInstanceValid(t)) t.QueueFree(); }; else t.QueueFree(); }
        _shots.RemoveAt(i);
    }

    public void ReportShot(Vector3 pos, object shooter, float loudness) => Gunshot?.Invoke(pos, shooter, loudness);

    /// <summary>Generic sphere-chain raycast helper for IShootable implementations.</summary>
    public static float RaySpheres(Vector3 from, Vector3 dir, float maxD, (Vector3 c, float r, HitZone z)[] spheres, out HitZone zone)
    {
        float best = -1; zone = HitZone.Body;
        foreach (var (c, r, z) in spheres)
        {
            var oc = from - c; float b = oc.Dot(dir); float cc = oc.Dot(oc) - r * r; float disc = b * b - cc;
            if (disc < 0) continue;
            float t = -b - MathF.Sqrt(disc);
            if (t < 0 || t > maxD) continue;
            // prefer the most specific (smaller) zone if nearly the same distance
            if (best < 0 || t < best - 0.05f || (MathF.Abs(t - best) < 0.05f && (z == HitZone.Vitals || z == HitZone.Head))) { best = t; zone = z; }
        }
        return best;
    }
}

/// <summary>Tiny pooled particle effects (dust puffs, blood, smoke).</summary>
public static class Effects
{
    public static Node3D Root;
    public static void Puff(Vector3 p, Vector3 n, Color c, int amount = 10, float size = 0.12f)
    {
        if (Root == null) return;
        var parts = new CpuParticles3D
        {
            OneShot = true, Amount = amount, Lifetime = 0.9f, Explosiveness = 0.95f, Direction = n, Spread = 40, InitialVelocityMin = 0.8f, InitialVelocityMax = 2.5f,
            Gravity = new Vector3(0, -2, 0), ScaleAmountMin = 0.6f, ScaleAmountMax = 1.4f, Color = c,
            Mesh = new SphereMesh { Radius = size, Height = size * 2, RadialSegments = 4, Rings = 2, Material = new StandardMaterial3D { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true } },
        };
        Root.AddChild(parts);
        parts.GlobalPosition = p;
        parts.Emitting = true;
        parts.Finished += parts.QueueFree;
    }
    public static void Blood(Vector3 p, Vector3 dir) => Puff(p, -dir, new Color(0.45f, 0.04f, 0.04f), 8, 0.05f);
}

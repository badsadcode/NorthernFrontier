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
        return k.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled });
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
                best.TakeHit(new HitInfo { Damage = s.Damage, Zone = bz, Point = p, Dir = dir, AmmoClass = s.Class, AmmoId = s.Ammo, Shooter = s.Shooter });
                Audio.Play3D("impact_flesh", p, -4);
                Effects.BloodMist(p, dir);
                if (s.Shooter is Player pl) HitConfirmed?.Invoke(best, bz, !best.Alive, pl.GlobalPosition.DistanceTo(p));
                Kill(i); continue;
            }
            if (hit.Count > 0)
            {
                var p = (Vector3)hit["position"];
                var col = hit["collider"].AsGodotObject();
                bool wood = col is StaticBody3D sb && !sb.Name.ToString().StartsWith("Ground");
                var n = (Vector3)hit["normal"];
                Audio.Play3D(wood ? "impact_wood" : "impact_dirt", p, -6);
                if (wood) Effects.Splinters(p, n, dir);
                else Effects.GroundHit(p, n, GameWorld.I?.SnowCover ?? 0, G.World?.RockAt(p.X, p.Z) ?? 0);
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

    /// <summary>The player's shot landed on something alive: target, zone, killed, distance (for the HUD hit marker).</summary>
    public event Action<IShootable, HitZone, bool, float> HitConfirmed;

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
    public static void Puff(Vector3 p, Vector3 n, Color c, int amount = 10, float size = 0.12f, float life = 0.9f, float vMin = 0.8f, float vMax = 2.5f, float gravity = -2f)
    {
        if (Root == null) return;
        var parts = new CpuParticles3D
        {
            OneShot = true, Amount = amount, Lifetime = life, Explosiveness = 0.95f, Direction = n, Spread = 40, InitialVelocityMin = vMin, InitialVelocityMax = vMax,
            Gravity = new Vector3(0, gravity, 0), ScaleAmountMin = 0.6f, ScaleAmountMax = 1.4f, Color = c,
            Mesh = new SphereMesh { Radius = size, Height = size * 2, RadialSegments = 4, Rings = 2, Material = new StandardMaterial3D { AlbedoColor = c, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true } },
        };
        Root.AddChild(parts);
        parts.GlobalPosition = p;
        parts.Emitting = true;
        parts.Finished += parts.QueueFree;
    }
    public static void Blood(Vector3 p, Vector3 dir) => Puff(p, -dir, new Color(0.45f, 0.04f, 0.04f), 8, 0.05f);

    /// <summary>Quick fine spray along the shot (exit side), plus a few heavier drops.</summary>
    public static void BloodMist(Vector3 p, Vector3 dir)
    {
        Puff(p, dir, new Color(0.38f, 0.03f, 0.03f), 10, 0.035f, 0.45f, 0.8f, 2.6f, -3f);
        Puff(p, dir + Vector3.Up * 0.3f, new Color(0.3f, 0.02f, 0.02f), 6, 0.025f, 0.8f, 1.5f, 3.5f, -9.8f);
    }

    /// <summary>Ground strike: snow kicks up a white plume, rock throws grey grit, earth a brown spurt.</summary>
    public static void GroundHit(Vector3 p, Vector3 n, float snow, float rock)
    {
        if (snow > 0.4f) { Puff(p, n, new Color(0.92f, 0.94f, 0.97f), 18, 0.09f, 1.1f, 1.2f, 3.2f, -1.2f); return; }
        var c = rock > 0.6f ? new Color(0.55f, 0.54f, 0.5f) : new Color(0.38f, 0.30f, 0.2f);
        Puff(p, n, c, 14, 0.07f, 0.9f, 1.2f, 3f, -3f);
        Puff(p, n, c.Darkened(0.3f), 6, 0.02f, 0.6f, 2.5f, 5f, -9.8f);   // grit
    }

    /// <summary>Wood: pale splinters thrown out of the hole, back toward the shooter.</summary>
    public static void Splinters(Vector3 p, Vector3 n, Vector3 shotDir)
    {
        Puff(p, (n * 1.2f - shotDir * 0.4f).Normalized(), new Color(0.72f, 0.6f, 0.42f), 14, 0.02f, 0.9f, 2.5f, 5.5f, -9f);
        Puff(p, n, new Color(0.5f, 0.42f, 0.32f), 6, 0.06f, 0.7f, 0.6f, 1.6f, -1.5f);
    }

    static StandardMaterial3D _flashMat;
    /// <summary>Muzzle flash: a bright star for a few frames and a flash of light on the surroundings.</summary>
    public static void MuzzleFlash(Vector3 p, float size = 1f)
    {
        if (Root == null) return;
        _flashMat ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, AlbedoTexture = FlashTexture(), AlbedoColor = new Color(1f, 0.72f, 0.4f) * 1.6f,
            NoDepthTest = false, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        };
        var root = new Node3D();
        Root.AddChild(root);
        root.GlobalPosition = p;
        float s = (0.12f + GD.Randf() * 0.08f) * size;
        root.AddChild(new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(s, s) }, MaterialOverride = _flashMat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, RotationDegrees = new Vector3(0, 0, GD.Randf() * 360) });
        root.AddChild(new OmniLight3D { LightColor = new Color(1f, 0.72f, 0.4f), LightEnergy = 2.2f * size, OmniRange = 7f, OmniAttenuation = 1.6f, ShadowEnabled = false });
        root.GetTree().CreateTimer(0.05f).Timeout += () => { if (GodotObject.IsInstanceValid(root)) root.QueueFree(); };
    }

    static ImageTexture _flashTex;
    static ImageTexture FlashTexture()
    {
        if (_flashTex != null) return _flashTex;
        const int N = 64; var img = Image.CreateEmpty(N, N, false, Image.Format.Rgba8);
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float dx = (x + 0.5f) / N * 2 - 1, dy = (y + 0.5f) / N * 2 - 1;
            float r = MathF.Sqrt(dx * dx + dy * dy), a = MathF.Atan2(dy, dx);
            float star = MathF.Pow(MathF.Abs(MathF.Cos(a * 2.5f)), 18f) * MathF.Pow(MathF.Max(0, 1 - r), 2f) * 0.9f;
            float core = MathF.Pow(MathF.Max(0, 1 - r * 3f), 2f);
            float v = Math.Clamp(core + star, 0, 1);
            img.SetPixel(x, y, new Color(1, 1, 1, v));
        }
        return _flashTex = ImageTexture.CreateFromImage(img);
    }
}

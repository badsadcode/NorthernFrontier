using System;
using Godot;

namespace NF;

/// <summary>
/// Fog of war and the breadcrumb trail. You reveal the map around you as you walk — further from hilltops and
/// towers. Settlements and places you know show through the fog; a regional survey map reveals a whole region.
/// The trail drops a breadcrumb every 20 m so you can find your way back to a carcass or your camp.
/// </summary>
public partial class Exploration : Node
{
    public const int Grid = 128; public const float CellM = WorldMap.Size / Grid;
    double _t; Vector2 _lastCrumb = new(-1e9f, -1e9f);
    public static int Version; // bumps when fog changes so maps can refresh

    public static bool Seen(int i, int j) { if (i < 0 || j < 0 || i >= Grid || j >= Grid) return false; int k = j * Grid + i; return (G.State.Explored[k >> 3] & (1 << (k & 7))) != 0; }
    public static bool SeenAt(float x, float z) => !Settings.FogOfWar || Seen((int)(x / CellM), (int)(z / CellM));
    static bool Mark(int i, int j) { if (i < 0 || j < 0 || i >= Grid || j >= Grid) return false; int k = j * Grid + i; byte b = (byte)(1 << (k & 7)); if ((G.State.Explored[k >> 3] & b) != 0) return false; G.State.Explored[k >> 3] |= b; return true; }

    public static void Reveal(float x, float z, float r)
    {
        bool any = false;
        int i0 = (int)((x - r) / CellM), i1 = (int)((x + r) / CellM), j0 = (int)((z - r) / CellM), j1 = (int)((z + r) / CellM);
        for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++)
        {
            float cx = (i + 0.5f) * CellM - x, cz = (j + 0.5f) * CellM - z;
            if (cx * cx + cz * cz <= r * r) any |= Mark(i, j);
        }
        if (any) Version++;
    }
    public static void RevealRegion(RegionId reg)
    {
        var w = G.World;
        for (int j = 0; j < Grid; j++) for (int i = 0; i < Grid; i++) if (w.RegionAt((i + 0.5f) * CellM, (j + 0.5f) * CellM) == reg) Mark(i, j);
        Version++;
    }
    public static float Fraction() { int n = 0; foreach (var b in G.State.Explored) n += System.Numerics.BitOperations.PopCount(b); return n / (float)(Grid * Grid); }

    public override void _Process(double delta)
    {
        if (G.State == null || Player.I == null) return;
        _t -= delta; if (_t > 0) return; _t = 1;
        var p = Player.I.GlobalPosition; var w = G.World;
        if (G.State.Explored == null || G.State.Explored.Length != Grid * Grid / 8) G.State.Explored = new byte[Grid * Grid / 8];
        // see further from high ground (a ridge, a tower)
        float avg = 0; for (int k = 0; k < 8; k++) { float a = k * MathF.PI / 4; avg += w.MacroHeight(p.X + MathF.Cos(a) * 600, p.Z + MathF.Sin(a) * 600); }
        float above = p.Y - avg / 8;
        float r = 260 + Math.Clamp(above * 5f, 0, 1100) * (GameWorld.I.Sky.Now.Fog > 0.6f ? 0.3f : 1f);
        Reveal(p.X, p.Z, r);
        // breadcrumbs
        var c = new Vector2(p.X, p.Z);
        if (c.DistanceTo(_lastCrumb) > 20)
        {
            var t = G.State.Trail;
            if (c.DistanceTo(_lastCrumb) > 300 && t.Count >= 3) { t.Add(-1e9f); t.Add(-1e9f); t.Add(G.State.Day); } // gap (teleport, vehicle jump)
            t.Add(p.X); t.Add(p.Z); t.Add(G.State.Day);
            _lastCrumb = c;
            int max = 3 * 6000; if (t.Count > max) t.RemoveRange(0, t.Count - max);
        }
    }

    /// <summary>Trail points to draw, depending on the setting (today / week).</summary>
    public static System.Collections.Generic.IEnumerable<(Vector2 a, Vector2 b)> TrailSegments()
    {
        if (Settings.TrailMode == 0) yield break;
        var t = G.State.Trail; int minDay = Settings.TrailMode == 1 ? G.State.Day : G.State.Day - 6;
        for (int i = 3; i + 2 < t.Count; i += 3)
        {
            if (t[i + 2] < minDay || t[i] < -1e8f || t[i - 3] < -1e8f) continue;
            yield return (new Vector2(t[i - 3], t[i - 2]), new Vector2(t[i], t[i + 1]));
        }
    }
}

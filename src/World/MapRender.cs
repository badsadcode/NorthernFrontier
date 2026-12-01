using System;
using Godot;

namespace NF;

/// <summary>Renders the territory as a topographic map image (paper, contour lines, water, roads).</summary>
public static class MapRender
{
    public static Image Render(WorldMap w, int size, bool showEverything) => RenderArea(w, 0, 0, WorldMap.Size, size, showEverything, 20f);

    /// <summary>Render the square [x0,x0+span]×[z0,z0+span] at the given pixel size and contour interval.</summary>
    public static Image RenderArea(WorldMap w, float x0, float z0, float span, int size, bool showEverything, float contourInterval)
    {
        var img = Image.CreateEmpty(size, size, false, Image.Format.Rgb8);
        float scale = span / size;
        var paper = new Color(0.91f, 0.87f, 0.76f);
        var forest = new Color(0.78f, 0.84f, 0.68f);
        var tundra = new Color(0.90f, 0.89f, 0.82f);
        var water = new Color(0.55f, 0.70f, 0.78f);
        var contour = new Color(0.62f, 0.46f, 0.32f);
        var heights = new float[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) heights[y * size + x] = w.MacroHeight(x0 + (x + 0.5f) * scale, z0 + (y + 0.5f) * scale);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float wx = x0 + (x + 0.5f) * scale, wz = z0 + (y + 0.5f) * scale;
                float h = heights[y * size + x];
                var reg = RegionInfo.Get(w.RegionAt(wx, wz));
                Color c = paper.Lerp(forest, reg.TreeDensity * 0.9f);
                if (reg.Id == RegionId.NorthernTundra) c = tundra;
                // hillshade
                float hx = heights[y * size + Math.Min(x + 1, size - 1)] - heights[y * size + Math.Max(x - 1, 0)];
                float hz = heights[Math.Min(y + 1, size - 1) * size + x] - heights[Math.Max(y - 1, 0) * size + x];
                float shade = Math.Clamp(0.5f + (-hx - hz) / (scale * 4f), 0.2f, 1f);
                c = c * (0.78f + 0.3f * shade); c.A = 1;
                if (h > 380) c = c.Lerp(new Color(0.94f, 0.94f, 0.95f), M.SmoothStep(380, 520, h) * 0.7f);
                // contours every 20 m, index every 100 m
                float ci = contourInterval;
                int b0 = (int)MathF.Floor(h / ci);
                bool line = false, index = false;
                for (int k = 0; k < 2 && !line; k++)
                {
                    int nx = Math.Min(x + 1 - k, size - 1), ny = Math.Min(y + k, size - 1);
                    int b1 = (int)MathF.Floor(heights[ny * size + nx] / ci);
                    if (b1 != b0) { line = true; index = Math.Max(b0, b1) % 5 == 0; }
                }
                if (line) c = c.Lerp(contour, index ? 0.6f : 0.3f);
                if (w.WaterLevel(wx, wz) > WorldMap.NoWater + 1 && w.WaterLevel(wx, wz) > h - 0.2f) c = water * (0.9f + 0.1f * shade);
                img.SetPixel(x, y, c);
            }
        foreach (var r in w.Roads)
        {
            var col = r.Kind == RoadKind.Road ? new Color(0.62f, 0.22f, 0.15f) : r.Kind == RoadKind.Track ? new Color(0.5f, 0.38f, 0.25f) : new Color(0.15f, 0.15f, 0.15f);
            for (int i = 0; i + 1 < r.Pts.Count; i++)
            {
                if (r.Kind == RoadKind.Track && (i / 3) % 2 == 1) continue;
                var a = r.Pts[i]; var b = r.Pts[i + 1];
                if (MathF.Max(a.x, b.x) < x0 || MathF.Min(a.x, b.x) > x0 + span || MathF.Max(a.z, b.z) < z0 || MathF.Min(a.z, b.z) > z0 + span) continue;
                int steps = (int)MathF.Ceiling(MathF.Max(MathF.Abs(b.x - a.x), MathF.Abs(b.z - a.z)) / scale) + 1;
                for (int s = 0; s <= steps; s++)
                {
                    float t = s / (float)steps;
                    int px = (int)((a.x + (b.x - a.x) * t - x0) / scale), py = (int)((a.z + (b.z - a.z) * t - z0) / scale);
                    if (px < 0 || py < 0 || px >= size || py >= size) continue;
                    img.SetPixel(px, py, col);
                    if (scale < 6 && r.Kind != RoadKind.Track) { if (px + 1 < size) img.SetPixel(px + 1, py, col); if (py + 1 < size) img.SetPixel(px, py + 1, col); }
                    if (r.Kind == RoadKind.Rail && s % 4 == 0 && py + 1 < size) img.SetPixel(px, py + 1, col);
                }
            }
        }
        if (showEverything)
        {
            foreach (var p in w.Pois) Dot(img, (p.X - x0) / scale, (p.Z - z0) / scale, 2, new Color(0.2f, 0.2f, 0.25f));
            foreach (var s in w.Settlements) Dot(img, (s.X - x0) / scale, (s.Z - z0) / scale, 5, new Color(0.7f, 0.1f, 0.1f));
        }
        return img;
    }
    public static void Dot(Image img, float cx, float cy, int r, Color c)
    {
        for (int y = -r; y <= r; y++) for (int x = -r; x <= r; x++)
            if (x * x + y * y <= r * r) { int px = (int)cx + x, py = (int)cy + y; if (px >= 0 && py >= 0 && px < img.GetWidth() && py < img.GetHeight()) img.SetPixel(px, py, c); }
    }
}

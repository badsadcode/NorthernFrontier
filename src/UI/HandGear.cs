using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>Kinds of map pins the player can drop, with their pencil colours.</summary>
public static class Pins
{
    public static readonly (string id, string label, Color col)[] Kinds =
    {
        ("animals", "Animals seen", new Color("#7a4a1c")), ("bedding", "Bedding / feeding area", new Color("#4d5a31")), ("fishing", "Fishing spot", new Color("#2a5a8a")),
        ("danger", "Danger", new Color("#b02a1a")), ("camp", "Good campsite", new Color("#6a5a2a")), ("cache", "Stash / cache", new Color("#5a3a6a")), ("note", "Note", new Color("#2c2318")),
    };
    public static Color Col(string k) => Kinds.FirstOrDefault(x => x.id == k).col is var c && c.A > 0 ? c : new Color("#2c2318");
    public static string Label(MapPin p) => string.IsNullOrWhiteSpace(p.Text) ? Kinds.FirstOrDefault(x => x.id == p.Kind).label ?? "Note" : p.Text;

    /// <summary>Pin editor: kind buttons, a short note, delete/waypoint for existing pins.</summary>
    public static void Edit(MapPin pin, bool isNew, Action done)
    {
        var (s, v) = Ui.Panel(isNew ? "New map pin" : "Map pin", new Vector2(560, 400));
        string kind = pin.Kind;
        var row = new HFlowContainer(); v.AddChild(row);
        var sel = Ui.L("Kind: " + Kinds.First(k => k.id == kind).label, 16, Ui.Faded);
        foreach (var (id, label, col) in Kinds) { var b = Ui.Btn(label, () => { kind = id; sel.Text = "Kind: " + label; }); b.AddThemeColorOverride("font_color", col); row.AddChild(b); }
        v.AddChild(sel);
        var text = new LineEdit { Text = pin.Text, PlaceholderText = "A note (optional): \"big bull at dawn\", \"bear!\"…", MaxLength = 60, CustomMinimumSize = new Vector2(0, 36) };
        v.AddChild(text);
        v.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        var foot = new HBoxContainer(); v.AddChild(foot);
        if (!isNew)
        {
            foot.AddChild(Ui.Btn("Delete", () => { G.State.Pins.Remove(pin); Ui.Close(s); done?.Invoke(); }, 100));
            foot.AddChild(Ui.Btn("Set as waypoint", () => { MapScreen.Waypoint = new Vector3(pin.X, 0, pin.Z); Ui.Close(s); done?.Invoke(); }, 160));
        }
        foot.AddChild(Ui.Spacer());
        foot.AddChild(Ui.Btn("Cancel", () => Ui.Close(s), 100));
        foot.AddChild(Ui.Btn(isNew ? "Pin it" : "Save", () =>
        {
            pin.Kind = kind; pin.Text = text.Text.Trim(); pin.Day = G.State.Day;
            if (isNew) G.State.Pins.Add(pin);
            Audio.Play("journal", -8);
            Ui.Close(s); done?.Invoke();
        }, 120));
        Ui.Push(s);
        text.GrabFocus();
    }
}

/// <summary>
/// The paper map held in front of you: a detailed local topographic map centred where you are, with the places you
/// know, your pins and a pencil arrow for you. Scroll to zoom. Doesn't pause the world — wolves don't wait.
/// </summary>
public partial class HandMap : Node3D
{
    MeshInstance3D _sheet; ImageTexture _tex; StandardMaterial3D _mat;
    Image _base; Vector2 _baseCenter; float _baseSpan; Task<Image> _job; Vector2 _jobCenter; float _jobSpan;
    public float Span = 1600; public bool Up; float _lift; double _redraw;
    const int Px = 512;

    public override void _Ready()
    {
        _mat = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.86f, 0.84f, 0.8f), CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        var k = new MeshKit();
        // a slightly curled sheet: three panels, folded
        float w = 0.44f, h = 0.44f;
        _sheet = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(w, h) }, MaterialOverride = _mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_sheet);
        var back = new MeshInstance3D { Mesh = new QuadMesh { Size = new Vector2(w + 0.02f, h + 0.02f) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#c9bb93") }, Position = new Vector3(0, 0, -0.002f) };
        AddChild(back);
        Visible = false;
    }

    public void Toggle()
    {
        if (!Inv.HasTool("map")) { GameWorld.I.Notify("You don't have a map. General stores sell them.", false); return; }
        Up = !Up;
        if (Up)
        {
            Visible = true; Audio.Play("map_open", -4); _redraw = 0;
            int shown = G.State.Stats.GetValueOrDefault("maphint");
            if (shown < 3) { G.State.Stat("maphint"); GameWorld.I.Notify($"Paper map: [{Controls.KeyName("map")}] again for the full map · mouse wheel zooms · [{Controls.KeyName("pin")}] drops a pin · [Esc] puts it away.", false); }
        }
        else Audio.Play("map_open", -10, 1.2f);
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (!Up || Ui.IsOpen) return;
        if (e is InputEventMouseButton mb && mb.Pressed && mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
        {
            Span = Math.Clamp(Span * (mb.ButtonIndex == MouseButton.WheelUp ? 0.8f : 1.25f), 500, 5000);
            _redraw = 0; GetViewport().SetInputAsHandled();
        }
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _lift = M.Approach(_lift, Up ? 1 : 0, dt * 4);
        Visible = _lift > 0.01f;
        if (!Visible || Player.I == null) return;
        // held low in the hands; tilted toward you
        Position = new Vector3(0, M.Lerp(-0.75f, -0.08f, M.SmoothStep(0, 1, _lift)), -0.5f);
        Rotation = new Vector3(-0.45f, 0, 0);
        float light = GameWorld.I != null ? M.Lerp(0.25f, 0.88f, GameWorld.I.Sky.Daylight) : 0.88f;
        if (Player.I.TorchOn) light = MathF.Max(light, 0.8f);
        _mat.AlbedoColor = new Color(light, light * 0.98f, light * 0.93f);
        var p = Player.I.GlobalPosition; var c = new Vector2(p.X, p.Z);
        // background job for the terrain under the sheet
        if (_job == null && (_base == null || (c - _baseCenter).Length() > Span * 0.2f || MathF.Abs(_baseSpan - Span) > 1))
        {
            var w = G.World; float span = Span; var cc = c; float ci = span < 1200 ? 5f : span < 2600 ? 10f : 20f;
            _jobCenter = cc; _jobSpan = span;
            _job = Task.Run(() => MapRender.RenderArea(w, cc.X - span, cc.Y - span, span * 2, Px, false, ci));
        }
        if (_job != null && _job.IsCompleted)
        {
            if (_job.IsCompletedSuccessfully) { _base = _job.Result; _baseCenter = _jobCenter; _baseSpan = _jobSpan; }
            _job = null; _redraw = 0;
        }
        _redraw -= delta;
        if (_base != null && _redraw <= 0) { _redraw = 0.25; Compose(c); }
    }

    void Compose(Vector2 me)
    {
        // crop the window of size Span centred on the player out of the base image (which covers 2·Span)
        float pxPerM = Px / (_baseSpan * 2);
        int win = (int)(Span * pxPerM);
        int ox = (int)((me.X - (_baseCenter.X - _baseSpan)) * pxPerM - win / 2f), oy = (int)((me.Y - (_baseCenter.Y - _baseSpan)) * pxPerM - win / 2f);
        var img = Image.CreateEmpty(win, win, false, Image.Format.Rgb8);
        img.Fill(new Color("#d9cfb2"));
        img.BlitRect(_base, new Rect2I(ox, oy, win, win), Vector2I.Zero);
        Vector2 W2P(float x, float z) => new((x - me.X) * pxPerM + win / 2f, (z - me.Y) * pxPerM + win / 2f);
        var st = G.State; var w = G.World;
        if (Settings.FogOfWar)
        {
            // blank paper where you haven't been (per 128 m cell, cheap)
            var paper = new Color("#d9cfb2");
            float m0x = me.X - win / 2f / pxPerM, m0z = me.Y - win / 2f / pxPerM;
            int ci0 = (int)MathF.Floor(m0x / Exploration.CellM), cj0 = (int)MathF.Floor(m0z / Exploration.CellM);
            int cells = (int)MathF.Ceiling(win / pxPerM / Exploration.CellM) + 1;
            for (int cj = cj0; cj <= cj0 + cells; cj++) for (int ci = ci0; ci <= ci0 + cells; ci++)
            {
                if (Exploration.Seen(ci, cj)) continue;
                var a = W2P(ci * Exploration.CellM, cj * Exploration.CellM);
                int x0 = Math.Max(0, (int)a.X), y0 = Math.Max(0, (int)a.Y), sz = (int)MathF.Ceiling(Exploration.CellM * pxPerM) + 1;
                int x1 = Math.Min(win, (int)a.X + sz), y1 = Math.Min(win, (int)a.Y + sz);
                if (x1 > x0 && y1 > y0)
                    for (int yy = y0; yy < y1; yy++) for (int xx = x0; xx < x1; xx++) img.SetPixel(xx, yy, img.GetPixel(xx, yy).Lerp(paper, 0.72f));
            }
        }
        foreach (var (a, b) in Exploration.TrailSegments())
        {
            var pa = W2P(a.X, a.Y); var pb = W2P(b.X, b.Y);
            if (MathF.Max(pa.X, pb.X) < 0 || MathF.Min(pa.X, pb.X) > win || MathF.Max(pa.Y, pb.Y) < 0 || MathF.Min(pa.Y, pb.Y) > win) continue;
            for (float u = 0; u <= 1; u += 0.34f) Px2(img, M.Lerp(pa.X, pb.X, u), M.Lerp(pa.Y, pb.Y, u), new Color("#a0301c"));
        }
        foreach (var s in w.Settlements) { var q = W2P(s.X, s.Z); MapRender.Dot(img, q.X, q.Y, 5, new Color("#8e3b22")); }
        foreach (var poi in w.Pois) if (st.Known.Contains(poi.Id)) { var q = W2P(poi.X, poi.Z); MapRender.Dot(img, q.X, q.Y, 3, poi.Bandits ? new Color("#9a2a1a") : new Color("#2c2318")); }
        foreach (var c in st.Camps) { var q = W2P(c.X, c.Z); MapRender.Dot(img, q.X, q.Y, 3, new Color("#4d5a31")); }
        foreach (var pin in st.Pins) { var q = W2P(pin.X, pin.Z); var col = Pins.Col(pin.Kind); for (int d = -4; d <= 4; d++) { Px2(img, q.X + d, q.Y, col); Px2(img, q.X, q.Y + d, col); } }
        foreach (var ct in st.Contracts.Where(k => k.Accepted && !k.Done && !k.Failed && (k.TX != 0 || k.TZ != 0))) { var q = W2P(ct.TX, ct.TZ); for (int a = 0; a < 24; a++) Px2(img, q.X + MathF.Cos(a / 24f * MathF.Tau) * 7, q.Y + MathF.Sin(a / 24f * MathF.Tau) * 7, new Color("#d0602a")); }
        if (MapScreen.Waypoint.HasValue) { var q = W2P(MapScreen.Waypoint.Value.X, MapScreen.Waypoint.Value.Z); for (int d = -5; d <= 5; d++) { Px2(img, q.X + d, q.Y + d, new Color("#d0902a")); Px2(img, q.X + d, q.Y - d, new Color("#d0902a")); } }
        // you: a pencil arrow
        float yaw = Player.I.Yaw; var f = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw)); var r = new Vector2(-f.Y, f.X); var o = new Vector2(win / 2f, win / 2f);
        for (float t = 0; t <= 1; t += 0.05f) { Px2(img, o.X + f.X * 9 * t - r.X * 5 * (1 - t), o.Y + f.Y * 9 * t - r.Y * 5 * (1 - t), new Color("#b02a1a")); Px2(img, o.X + f.X * 9 * t + r.X * 5 * (1 - t), o.Y + f.Y * 9 * t + r.Y * 5 * (1 - t), new Color("#b02a1a")); }
        // scale bar & north
        int bar = (int)(500 * pxPerM); for (int x = 0; x < bar; x++) { Px2(img, 12 + x, win - 12, new Color("#2c2318")); }
        if (win != Px) img.Resize(Px, Px, Image.Interpolation.Bilinear);
        if (_tex == null) { _tex = ImageTexture.CreateFromImage(img); _mat.AlbedoTexture = _tex; }
        else _tex.Update(img);
    }
    static void Px2(Image img, float x, float y, Color c) { int ix = (int)x, iy = (int)y; if (ix >= 0 && iy >= 0 && ix < img.GetWidth() - 1 && iy < img.GetHeight() - 1) { img.SetPixel(ix, iy, c); img.SetPixel(ix + 1, iy, c); } }
}

/// <summary>A real compass in the hand: the needle swings to magnetic north (the top of the map).</summary>
public partial class HandCompass : Node3D
{
    Node3D _needle; public bool Up; float _lift, _swing, _vel;

    public override void _Ready()
    {
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.5f, Metallic = 0.3f };
        var k = new MeshKit();
        k.Cylinder(Vector3.Zero, 0.012f, 0.045f, 0.045f, 20, new Color("#8a6a3a"));         // brass case
        k.Cylinder(new Vector3(0, 0.012f, 0), 0.001f, 0.04f, 0.04f, 20, new Color("#ece6d4"));  // dial
        for (int i = 0; i < 4; i++)
        {
            float a = i * MathF.PI / 2; var d = new Vector3(MathF.Sin(a), 0, -MathF.Cos(a));
            k.Box(new Vector3(0, 0.0135f, 0) + d * 0.034f, new Vector3(0.004f, 0.001f, 0.004f), i == 0 ? new Color("#b02a1a") : new Color("#2c2318"));
        }
        AddChild(new MeshInstance3D { Mesh = k.ToMesh(null, mat), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        var n = new MeshKit();
        n.Tri(new Vector3(-0.005f, 0, 0), new Vector3(0, 0, -0.033f), new Vector3(0.005f, 0, 0), new Color("#c02a1a"));
        n.Tri(new Vector3(0.005f, 0, 0), new Vector3(0, 0, 0.033f), new Vector3(-0.005f, 0, 0), new Color("#d8d8d8"));
        n.Tri(new Vector3(-0.005f, 0, 0), new Vector3(0.005f, 0, 0), new Vector3(0, 0, -0.033f), new Color("#c02a1a"));
        n.Tri(new Vector3(0.005f, 0, 0), new Vector3(-0.005f, 0, 0), new Vector3(0, 0, 0.033f), new Color("#d8d8d8"));
        _needle = new MeshInstance3D { Mesh = n.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled }), Position = new Vector3(0, 0.016f, 0) };
        AddChild(_needle);
        Visible = false;
    }

    public void Toggle()
    {
        if (!Inv.HasTool("compass")) { GameWorld.I.Notify("You don't have a compass.", false); return; }
        Up = !Up; Audio.Play("zipper", -14, 1.4f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _lift = M.Approach(_lift, Up ? 1 : 0, dt * 5);
        Visible = _lift > 0.01f;
        if (!Visible || Player.I == null) return;
        bool mapUp = GameWorld.I.HandMap?.Up ?? false;
        Position = new Vector3(mapUp ? 0.16f : 0.13f, M.Lerp(-0.5f, mapUp ? -0.17f : -0.13f, M.SmoothStep(0, 1, _lift)), -0.32f);
        Rotation = new Vector3(0.9f, 0, 0);
        // damped needle: it swings past north and settles
        float target = -Player.I.Yaw;
        float err = M.WrapAngle(target - _swing);
        _vel += err * 40 * dt; _vel *= MathF.Exp(-4 * dt);
        _swing += _vel * dt;
        _needle.Rotation = new Vector3(0, _swing, 0);
    }
}

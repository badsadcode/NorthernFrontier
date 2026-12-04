using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Minimal HUD: compass strip, condition (only when it matters), weapon info, interaction prompt, toasts,
/// location banners, binocular/scope overlays, fishing line tension, damage and cold vignettes.
/// </summary>
public partial class Hud : CanvasLayer
{
    Control _root; HudDraw _draw; Label _prompt, _track, _weapon, _status, _bannerT, _bannerS, _time;
    VBoxContainer _toasts; ColorRect _fade, _flash; Control _banner;
    float _flashA, _bannerT0 = -100;
    readonly List<(Label l, double until)> _toastList = new();

    public override void _Ready()
    {
        Layer = 5;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Ui.Theme };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect); AddChild(_root);
        _draw = new HudDraw { MouseFilter = Control.MouseFilterEnum.Ignore }; _draw.SetAnchorsPreset(Control.LayoutPreset.FullRect); _root.AddChild(_draw);
        Color light = new("#efe7d0");
        Label Mk(int size, Color c) { var l = new Label { MouseFilter = Control.MouseFilterEnum.Ignore }; l.AddThemeFontSizeOverride("font_size", size); l.AddThemeColorOverride("font_color", c); l.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.8f)); l.AddThemeConstantOverride("shadow_offset_x", 1); l.AddThemeConstantOverride("shadow_offset_y", 1); return l; }
        _prompt = Mk(19, light); _prompt.SetAnchorsPreset(Control.LayoutPreset.Center); _prompt.HorizontalAlignment = HorizontalAlignment.Center; _prompt.Position = new Vector2(-300, 60); _prompt.Size = new Vector2(600, 30); _root.AddChild(_prompt);
        _prompt.SetAnchorsPreset(Control.LayoutPreset.CenterTop); _prompt.AnchorTop = 0.5f; _prompt.AnchorBottom = 0.5f; _prompt.OffsetTop = 60; _prompt.OffsetLeft = -300; _prompt.OffsetRight = 300;
        _track = Mk(17, new Color("#f2d58a")); _track.HorizontalAlignment = HorizontalAlignment.Center; _track.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _track.AnchorLeft = 0.5f; _track.AnchorRight = 0.5f; _track.AnchorTop = 0.5f; _track.AnchorBottom = 0.5f; _track.OffsetLeft = -360; _track.OffsetRight = 360; _track.OffsetTop = 92; _root.AddChild(_track);
        _weapon = Mk(17, light); _weapon.AnchorLeft = 1; _weapon.AnchorRight = 1; _weapon.AnchorTop = 1; _weapon.AnchorBottom = 1; _weapon.OffsetLeft = -420; _weapon.OffsetRight = -24; _weapon.OffsetTop = -78; _weapon.OffsetBottom = -20; _weapon.HorizontalAlignment = HorizontalAlignment.Right; _root.AddChild(_weapon);
        _status = Mk(15, light); _status.AnchorTop = 1; _status.AnchorBottom = 1; _status.OffsetLeft = 24; _status.OffsetTop = -40; _status.OffsetBottom = -16; _root.AddChild(_status);
        _time = Mk(15, light); _time.AnchorLeft = 1; _time.AnchorRight = 1; _time.OffsetLeft = -360; _time.OffsetRight = -20; _time.OffsetTop = 14; _time.HorizontalAlignment = HorizontalAlignment.Right; _root.AddChild(_time);
        _toasts = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; _toasts.OffsetLeft = 24; _toasts.OffsetTop = 70; _toasts.CustomMinimumSize = new Vector2(520, 0); _root.AddChild(_toasts);
        _banner = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore, Modulate = new Color(1, 1, 1, 0) };
        _banner.AnchorLeft = 0.5f; _banner.AnchorRight = 0.5f; _banner.OffsetLeft = -400; _banner.OffsetRight = 400; _banner.OffsetTop = 120; _root.AddChild(_banner);
        _bannerT = Mk(40, new Color("#f4ead2")); _bannerT.HorizontalAlignment = HorizontalAlignment.Center; _banner.AddChild(_bannerT);
        _bannerS = Mk(18, new Color("#d8c9a2")); _bannerS.HorizontalAlignment = HorizontalAlignment.Center; _bannerS.AutowrapMode = TextServer.AutowrapMode.WordSmart; _banner.AddChild(_bannerS);
        _flash = new ColorRect { Color = new Color(0.6f, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Ignore }; _flash.SetAnchorsPreset(Control.LayoutPreset.FullRect); _root.AddChild(_flash);
        _fade = new ColorRect { Color = new Color(0, 0, 0, 0), MouseFilter = Control.MouseFilterEnum.Ignore }; _fade.SetAnchorsPreset(Control.LayoutPreset.FullRect); _root.AddChild(_fade);
    }

    public void Toast(string text, bool important)
    {
        var l = new Label { Text = text, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(520, 0) };
        l.AddThemeColorOverride("font_color", important ? new Color("#ffd27a") : new Color("#efe7d0"));
        l.AddThemeColorOverride("font_shadow_color", new Color(0, 0, 0, 0.85f)); l.AddThemeConstantOverride("shadow_offset_x", 1); l.AddThemeConstantOverride("shadow_offset_y", 1);
        l.AddThemeFontSizeOverride("font_size", important ? 19 : 17);
        _toasts.AddChild(l);
        _toastList.Add((l, Time.GetTicksMsec() / 1000.0 + (important ? 7 : 4.5)));
        while (_toastList.Count > 6) { _toastList[0].l.QueueFree(); _toastList.RemoveAt(0); }
    }
    bool _hitHooked;
    void OnHit(IShootable target, HitZone zone, bool killed, float dist)
    {
        HudDraw.HitT = Time.GetTicksMsec() / 1000.0; HudDraw.HitKill = killed;
        string what = target is Animal a ? (a.Legendary && a.LegendName != null ? a.LegendName : a.Def?.Name ?? "Hit") : killed ? "Down" : "Hit";
        HudDraw.HitNote = $"{what}{(killed ? " down" : "")} · {dist:0} m";
        Audio.Play("ui_click", killed ? -6 : -14, killed ? 0.7f : 1.4f);
    }
    public void Banner(string title, string sub) { _bannerT.Text = title; _bannerS.Text = sub; _bannerT0 = (float)(Time.GetTicksMsec() / 1000.0); }
    public void Flash(float dmg) { if (dmg < 0) { _flash.Color = new Color(1, 1, 1, 0.6f); _flashA = 0.6f; return; } _flash.Color = new Color(0.6f, 0, 0, 0); _flashA = MathF.Min(0.55f, 0.15f + dmg / 60f); }
    public void Fade(float to, float time) { var t = CreateTween(); t.TweenProperty(_fade, "color:a", to, time); }

    public override void _Process(double delta)
    {
        var P = Player.I; var g = GameWorld.I; var st = G.State;
        if (P == null || g == null || st == null) return;
        float dt = (float)delta; double now = Time.GetTicksMsec() / 1000.0;
        if (!_hitHooked && Ballistics.I != null) { _hitHooked = true; Ballistics.I.HitConfirmed += OnHit; }
        _root.Visible = !Ui.IsOpen || Ui.Top is not Screen || true;
        for (int i = _toastList.Count - 1; i >= 0; i--)
        {
            var (l, until) = _toastList[i];
            float a = (float)Math.Clamp(until - now, 0, 1);
            l.Modulate = new Color(1, 1, 1, a);
            if (now > until) { l.QueueFree(); _toastList.RemoveAt(i); }
        }
        float bt = (float)now - _bannerT0;
        _banner.Modulate = new Color(1, 1, 1, bt < 0.8f ? bt / 0.8f : bt < 4.5f ? 1 : MathF.Max(0, 1 - (bt - 4.5f) / 1.2f));
        _flashA = MathF.Max(0, _flashA - dt * 0.8f);
        _flash.Color = new Color(_flash.Color.R, _flash.Color.G, _flash.Color.B, _flashA);
        // prompt
        string prompt = "";
        if (P.LookAt != null) prompt = $"[{Controls.KeyName("interact")}] {P.LookAt.Prompt}";
        else { var (pp, _) = g.PlantAction(); if (pp != null) prompt = $"[{Controls.KeyName("interact")}] {pp}"; }
        if (P.InVehicle) prompt = $"[{Controls.KeyName("interact")}] Get out   W/S drive · A/D steer";
        if (g.HandMap.Up) prompt = "";
        _prompt.Text = Ui.IsOpen ? "" : prompt;
        // tracks
        _track.Text = "";
        if (!Ui.IsOpen && !P.InVehicle && P.LookAt == null)
        {
            int ti = Tracks.I?.Pick(P.Cam.GlobalPosition, -P.Cam.GlobalBasis.Z, 6f + Skills.Level("tracking") * 0.6f) ?? -1;
            if (ti >= 0) _track.Text = Tracks.I.Describe(ti);
        }
        if (P.Glassing)
        {
            var a = AnimalInView(P, 0.992f, out float d);
            string rng = P.HeldId == "rangefinder" ? (P.RangeToAim > 0 ? $"{P.RangeToAim:0} m" : "— m") : "";
            if (a != null)
            {
                string sex = a.Def.Fly ? "" : a.Male ? " (male)" : " (female)";
                string legend = a.Legendary ? $" — {a.LegendName}!" : "";
                string est = Skills.Level("hunting") >= 2 ? $", ~{MathF.Round(a.Weight / 5) * 5:0} kg" : "";
                if (a.Def.Trophy != null && a.Male && Skills.Level("hunting") >= 4) est += $", trophy est. {Wildlife.Medal(a.TrophyScore)}";
                _track.Text = $"{a.Def.Name}{sex}{legend}{est}   {(P.HeldId == "rangefinder" ? $"{d:0} m" : "")}";
            }
            else if (rng != "") _track.Text = rng;
        }
        // weapon
        var held = P.HeldStack; string wtxt = "";
        if (!string.IsNullOrEmpty(P.HeldId) && held != null)
        {
            var w = Db.Weapons.GetValueOrDefault(P.HeldId);
            if (w != null && !w.IsMelee)
            {
                string at = held.AmmoType ?? w.Ammo.FirstOrDefault();
                int spare = at == null ? 0 : Inv.Count(at);
                wtxt = $"{w.Name}  {held.Ammo}/{spare}\n{Db.Name(at)}{(w.Ammo.Length > 1 ? $"  [{Controls.KeyName("ammo_cycle")}]" : "")}  ·  condition {held.Cond * 100:0}%";
                if (P.Reloading) wtxt += "\nReloading…";
            }
            else wtxt = Db.Name(P.HeldId) + (Db.Item(P.HeldId)?.Tool == "caller" ? $"  [LMB/{Controls.KeyName("call")}] call" : "");
        }
        _weapon.Text = wtxt;
        // status: only show what needs attention
        var p = st.P; var parts = new List<string>();
        void S(string name, float v, string[] w) { if (v < 50) parts.Add($"{name}: {Survival.Status(v, w)}"); }
        if (p.Health < 70) parts.Add($"Health {p.Health:0}%");
        S("Hunger", p.Hunger, new[] { "full", "peckish", "hungry", "starving" });
        S("Thirst", p.Thirst, new[] { "fine", "thirsty", "parched", "dehydrated" });
        S("Energy", p.Energy, new[] { "rested", "tired", "exhausted", "collapsing" });
        S("Warmth", p.Warmth, new[] { "warm", "chilly", "cold", "freezing" });
        if (p.Bleeding > 0.02f) parts.Add("Bleeding!");
        if (p.Injury > 0.25f) parts.Add("Injured");
        if (st.Weather.Wet > 0.5f) parts.Add("Wet");
        float load = Inv.LoadFactor(); if (load > 1) parts.Add($"Overloaded ({Inv.Carried():0}/{Inv.Capacity():0} kg)");
        _status.Text = string.Join("   ·   ", parts);
        _status.AddThemeColorOverride("font_color", parts.Any(x => x.Contains("starv") || x.Contains("dehyd") || x.Contains("freez") || x.Contains("Bleed")) ? new Color("#ff9a7a") : new Color("#efe7d0"));
        // time & weather (only with a watch? keep it small)
        string temp = $"{g.Sky.Temperature:0}°C";
        _time.Text = $"{st.HourF:00}:{(int)(st.Minutes % 60):00}  ·  {Climate.SeasonNames[(int)g.Sky.Season]}  ·  {Climate.WeatherNames[st.Weather.Next]}  ·  {temp}";
        _draw.QueueRedraw();
    }

    public static Animal AnimalInView(Player P, float cone, out float dist)
    {
        dist = 0; Animal best = null; float bd = cone;
        var cp = P.Cam.GlobalPosition; var f = -P.Cam.GlobalBasis.Z;
        foreach (var a in Wildlife.I.Animals)
        {
            var to = a.Center - cp; float d = to.Length(); if (d > 600) continue;
            float dot = to.Normalized().Dot(f);
            if (dot > bd) { bd = dot; best = a; dist = d; }
        }
        return best;
    }
}

/// <summary>Immediate-mode drawing: compass, crosshair, scope/binocular masks, fishing gauge, vignettes.</summary>
public partial class HudDraw : Control
{
    public static double HitT = -10; public static bool HitKill; public static string HitNote = "";
    public override void _Draw()
    {
        var P = Player.I; var g = GameWorld.I; if (P == null || g == null || G.State == null || P.Dead) return;
        var size = Size; var c = size / 2; var font = ThemeDB.FallbackFont;
        var ink = new Color("#efe7d0"); var shadow = new Color(0, 0, 0, 0.6f);
        // cold vignette (frost) & low health
        float cold = M.Clamp01((30 - G.State.P.Warmth) / 30f);
        if (cold > 0) for (int i = 0; i < 6; i++) DrawRect(new Rect2(0, 0, size.X, size.Y), new Color(0.75f, 0.85f, 1f, cold * 0.035f * (6 - i)), false, 40 + i * 30);
        // binoculars / scope
        if (P.Glassing || P.Scoped || P.Framing)
        {
            float r = MathF.Min(size.X, size.Y) * (P.Scoped ? 0.47f : 0.36f);
            var col = new Color(0, 0, 0, P.Framing ? 0.35f : 1f);
            if (P.Glassing)
            {
                var l = c - new Vector2(r * 0.75f, 0); var rr = c + new Vector2(r * 0.75f, 0);
                DrawMask(size, new[] { (l, r), (rr, r) }, col);
            }
            else if (P.Scoped)
            {
                DrawMask(size, new[] { (c, r) }, col);
                DrawLine(c - new Vector2(r, 0), c - new Vector2(10, 0), Colors.Black, 2); DrawLine(c + new Vector2(10, 0), c + new Vector2(r, 0), Colors.Black, 2);
                DrawLine(c + new Vector2(0, 10), c + new Vector2(0, r), Colors.Black, 3); DrawLine(c - new Vector2(0, r * 0.6f), c - new Vector2(0, 10), Colors.Black, 1);
                for (int k = 1; k <= 4; k++) DrawLine(c + new Vector2(-6, 18 * k), c + new Vector2(6, 18 * k), Colors.Black, 1);
                DrawCircle(c, 1.5f, Colors.Black);
            }
            else
            {
                DrawRect(new Rect2(c - new Vector2(r * 1.4f, r), new Vector2(r * 2.8f, r * 2)), new Color(1, 1, 1, 0.6f), false, 2);
            }
        }
        else if (!string.IsNullOrEmpty(P.HeldId) && Db.Weapons.ContainsKey(P.HeldId) && !Ui.IsOpen && !P.InVehicle)
        {
            float s = P.Aiming ? 2 : 4;
            if (!(P.Aiming && P.FirstPerson)) { DrawCircle(c, s + 1, shadow); DrawCircle(c, s * 0.6f, ink); }
            if (P.Draw > 0) DrawArc(c, 18, -MathF.PI / 2, -MathF.PI / 2 + MathF.Tau * P.Draw, 32, ink, 2);
        }
        else if (!Ui.IsOpen && P.LookAt != null) DrawCircle(c, 3, ink);
        // hit marker: four ticks that open out and fade (red on a kill), and where/how far
        float ht = (float)(Time.GetTicksMsec() / 1000.0 - HitT);
        if (ht < 0.35f)
        {
            float a = 1 - ht / 0.35f, o = 9 + ht * 30;
            var hitCol = HitKill ? new Color(1f, 0.3f, 0.25f, a) : new Color(1, 1, 1, a);
            foreach (var d in new[] { new Vector2(1, 1), new Vector2(-1, 1), new Vector2(1, -1), new Vector2(-1, -1) })
                DrawLine(c + d * o, c + d * (o + 7), hitCol, 2);
        }
        if (ht < 1.8f && HitNote != "")
        {
            float a = M.Clamp01((1.8f - ht) / 0.5f);
            DrawString(font, c + new Vector2(24, 34) + Vector2.One, HitNote, HorizontalAlignment.Left, -1, 15, new Color(0, 0, 0, 0.7f * a));
            DrawString(font, c + new Vector2(24, 34), HitNote, HorizontalAlignment.Left, -1, 15, new Color(0.94f, 0.9f, 0.8f, a));
        }
        // breath while aiming: a thin bar under the reticle when holding or panting
        if (P.Aiming && (P.HoldingBreath || P.Gasp > 0 || P.Breath < 0.99f))
        {
            float w = 90, y = c.Y + (P.Scoped ? MathF.Min(size.X, size.Y) * 0.4f : 60);
            DrawRect(new Rect2(c.X - w / 2, y, w, 3), new Color(0, 0, 0, 0.45f));
            DrawRect(new Rect2(c.X - w / 2, y, w * P.Breath, 3), P.Gasp > 0 ? new Color(0.9f, 0.55f, 0.4f, 0.8f) : new Color(0.85f, 0.9f, 0.95f, 0.8f));
        }
        // compass (needs one)
        bool hc = GameWorld.I.HandCompass?.Up ?? false;
        if (Inv.HasTool("compass") && !Ui.IsOpen && (Settings.HudCompass == 0 || Settings.HudCompass == 1 && hc))
        {
            float w = 520, h = 26, top = 14; float x0 = c.X - w / 2;
            DrawRect(new Rect2(x0, top, w, h), new Color(0.1f, 0.09f, 0.07f, 0.45f));
            float heading = -P.Yaw; // radians, 0 = north
            float fovDeg = 140;
            for (int deg = 0; deg < 360; deg += 15)
            {
                float rel = Mathf.Wrap(deg - heading * 180 / MathF.PI, -180, 180);
                if (MathF.Abs(rel) > fovDeg / 2) continue;
                float x = c.X + rel / (fovDeg / 2) * (w / 2);
                string lab = deg switch { 0 => "N", 45 => "NE", 90 => "E", 135 => "SE", 180 => "S", 225 => "SW", 270 => "W", 315 => "NW", _ => "" };
                if (lab != "") DrawString(font, new Vector2(x - (lab.Length * 5), top + 19), lab, HorizontalAlignment.Left, -1, lab.Length == 1 ? 17 : 13, lab == "N" ? new Color("#ff8a6a") : ink);
                else DrawLine(new Vector2(x, top + 6), new Vector2(x, top + 12), ink, 1);
            }
            DrawLine(new Vector2(c.X, top - 2), new Vector2(c.X, top + 4), new Color("#ffd27a"), 2);
            // markers: waypoint, active contract targets, home
            void Mark(Vector3 wp, Color col, string label)
            {
                var d = wp - P.GlobalPosition; float b = MathF.Atan2(d.X, -d.Z) * 180 / MathF.PI;
                float rel = Mathf.Wrap(b - heading * 180 / MathF.PI, -180, 180);
                if (MathF.Abs(rel) > fovDeg / 2) return;
                float x = c.X + rel / (fovDeg / 2) * (w / 2);
                DrawColoredPolygon(new[] { new Vector2(x, top + h + 2), new Vector2(x - 6, top + h + 12), new Vector2(x + 6, top + h + 12) }, col);
                float dist = new Vector2(d.X, d.Z).Length();
                DrawString(font, new Vector2(x - 30, top + h + 26), dist > 1000 ? $"{dist / 1000:0.0} km" : $"{dist:0} m", HorizontalAlignment.Center, 60, 12, col);
            }
            if (MapScreen.Waypoint.HasValue) Mark(MapScreen.Waypoint.Value, new Color("#ffd27a"), "Waypoint");
            foreach (var ct in G.State.Contracts.Where(k => k.Accepted && !k.Done && !k.Failed && (k.TX != 0 || k.TZ != 0))) Mark(new Vector3(ct.TX, 0, ct.TZ), new Color("#ff9a6a"), ct.Title);
            // wind
            var wd = g.Sky.WindDir; float wb = MathF.Atan2(wd.X, -wd.Y) * 180 / MathF.PI;
            float wrel = Mathf.Wrap(wb - heading * 180 / MathF.PI, -180, 180);
            DrawString(font, new Vector2(x0 + w + 10, top + 19), $"Wind {(g.Sky.Now.Wind < 0.2f ? "calm" : g.Sky.Now.Wind < 0.55f ? "light" : "strong")} " + Arrow(wrel), HorizontalAlignment.Left, -1, 14, ink);
        }
        // fishing gauge
        var f = Fishing.I;
        if (f != null && f.State == Fishing.Phase.Fight)
        {
            float w = 320; var o = new Vector2(c.X - w / 2, size.Y - 150);
            DrawRect(new Rect2(o, new Vector2(w, 16)), new Color(0, 0, 0, 0.5f));
            var tc = f.Tension > 0.85f ? new Color("#e0503a") : f.Tension < 0.15f ? new Color("#c8b060") : new Color("#7ab060");
            DrawRect(new Rect2(o, new Vector2(w * M.Clamp01(f.Tension), 16)), tc);
            DrawString(font, o + new Vector2(0, -6), $"Line tension — {f.Fish.Name}", HorizontalAlignment.Left, -1, 15, ink);
            DrawRect(new Rect2(o + new Vector2(0, 26), new Vector2(w, 8)), new Color(0, 0, 0, 0.5f));
            DrawRect(new Rect2(o + new Vector2(0, 26), new Vector2(w * (1 - M.Clamp01(f.Distance)), 8)), new Color("#a0c0e0"));
            DrawString(font, o + new Vector2(0, 52), "Hold LMB to reel · release when tension is high", HorizontalAlignment.Left, -1, 13, ink);
        }
        else if (f != null && f.State == Fishing.Phase.Bite) DrawString(font, new Vector2(c.X - 60, size.Y - 150), "BITE! Click!", HorizontalAlignment.Left, -1, 26, new Color("#ffd27a"));
    }
    static string Arrow(float rel) { int i = (int)MathF.Round(Mathf.Wrap(rel, 0, 360) / 45f) % 8; return new[] { "↑", "↗", "→", "↘", "↓", "↙", "←", "↖" }[i]; }

    void DrawMask(Vector2 size, (Vector2 c, float r)[] holes, Color col)
    {
        // coarse mask: draw dark rectangles row by row except inside holes
        int step = 6;
        for (float y = 0; y < size.Y; y += step)
        {
            float cy = y + step / 2f;
            var spans = new List<(float a, float b)>();
            foreach (var (c, r) in holes) { float dy = cy - c.Y; if (MathF.Abs(dy) < r) { float hw = MathF.Sqrt(r * r - dy * dy); spans.Add((c.X - hw, c.X + hw)); } }
            spans.Sort((p, q) => p.a.CompareTo(q.a));
            float x = 0;
            foreach (var (a, b) in spans) { if (a > x) DrawRect(new Rect2(x, y, a - x, step), col); x = MathF.Max(x, b); }
            if (x < size.X) DrawRect(new Rect2(x, y, size.X - x, step), col);
        }
    }
}

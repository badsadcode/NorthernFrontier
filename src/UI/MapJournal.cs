using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>Topographic map: terrain always drawn; places appear once known. Wheel zooms, drag pans, right-click sets a waypoint.</summary>
public partial class MapScreen : Control
{
    public static Vector3? Waypoint;
    static ImageTexture _tex; static Task<Image> _render;
    float _zoom = 1; Vector2 _pan; bool _drag; Vector2 _hover;
    public static void Prepare()
    {
        if (_tex != null || _render != null) return;
        var w = G.World;
        _render = Task.Run(() => MapRender.Render(w, 1024, false));
    }
    Texture2D Tex()
    {
        if (_tex == null && _render != null && _render.IsCompleted) _tex = ImageTexture.CreateFromImage(_render.Result);
        return _tex;
    }
    public override void _Ready() { MouseFilter = MouseFilterEnum.Stop; _zoom = 2.2f; }
    bool _centered;
    float MapSize => MathF.Min(Size.X, Size.Y) * _zoom;
    Vector2 W2S(float x, float z) => _pan + new Vector2(x, z) / WorldMap.Size * MapSize;
    Vector2 S2W(Vector2 s) => (s - _pan) / MapSize * WorldMap.Size;
    void CenterOn(Vector2 w) { _pan = Size / 2 - w / WorldMap.Size * MathF.Min(Size.X, Size.Y) * _zoom; }
    public override void _GuiInput(InputEvent e)
    {
        if (e is InputEventMouseButton mb && mb.Pressed)
        {
            if (mb.ButtonIndex is MouseButton.WheelUp or MouseButton.WheelDown)
            {
                var before = S2W(mb.Position);
                _zoom = Math.Clamp(_zoom * (mb.ButtonIndex == MouseButton.WheelUp ? 1.2f : 1 / 1.2f), 0.8f, 12f);
                _pan = mb.Position - before / WorldMap.Size * MapSize;
                QueueRedraw();
            }
            if (mb.ButtonIndex == MouseButton.Right) { var w = S2W(mb.Position); Waypoint = Waypoint.HasValue && new Vector2(Waypoint.Value.X, Waypoint.Value.Z).DistanceTo(w) < 80 / _zoom * 4 ? null : new Vector3(w.X, 0, w.Y); Audio.Play("ui_click", -6); QueueRedraw(); }
        }
        if (e is InputEventMouseButton mb2 && mb2.ButtonIndex == MouseButton.Left)
        {
            if (mb2.Pressed) { _drag = true; _pressAt = mb2.Position; }
            else
            {
                _drag = false;
                if (mb2.Position.DistanceTo(_pressAt) < 5) Clicked(mb2.Position);
            }
        }
        if (e is InputEventMouseMotion mm) { if (_drag) { _pan += mm.Relative; } _hover = mm.Position; QueueRedraw(); }
    }
    Vector2 _pressAt; ImageTexture _fog; int _fogVer = -1;
    void Clicked(Vector2 at)
    {
        var hit = G.State.Pins.FirstOrDefault(p => W2S(p.X, p.Z).DistanceTo(at) < 10);
        if (hit != null) { Pins.Edit(hit, false, QueueRedraw); return; }
        var w = S2W(at);
        if (w.X < 0 || w.Y < 0 || w.X > WorldMap.Size || w.Y > WorldMap.Size) return;
        Pins.Edit(new MapPin { X = w.X, Z = w.Y, Kind = "note" }, true, QueueRedraw);
    }
    public override void _Process(double delta) { if (_tex == null) QueueRedraw(); }
    public override void _Draw()
    {
        if (!_centered && Size.X > 10) { var pp0 = Player.I.GlobalPosition; CenterOn(new Vector2(pp0.X, pp0.Z)); _centered = true; }
        var t = Tex(); var font = ThemeDB.FallbackFont;
        DrawRect(new Rect2(Vector2.Zero, Size), new Color("#cfc4a4"));
        if (t == null) { DrawString(font, Size / 2 - new Vector2(80, 0), "Drawing the map…", HorizontalAlignment.Left, -1, 20, Ui.Ink); return; }
        DrawTextureRect(t, new Rect2(_pan, new Vector2(MapSize, MapSize)), false);
        var st = G.State; var w = G.World;
        if (Settings.FogOfWar)
        {
            if (_fog == null || _fogVer != Exploration.Version)
            {
                var img = Image.CreateEmpty(Exploration.Grid, Exploration.Grid, false, Image.Format.Rgba8);
                var paper = new Color("#d9cfb2");
                for (int j = 0; j < Exploration.Grid; j++) for (int i = 0; i < Exploration.Grid; i++) img.SetPixel(i, j, Exploration.Seen(i, j) ? new Color(0, 0, 0, 0) : new Color(paper.R, paper.G, paper.B, 0.72f));
                if (_fog == null) _fog = ImageTexture.CreateFromImage(img); else _fog.Update(img);
                _fogVer = Exploration.Version;
            }
            DrawTextureRect(_fog, new Rect2(_pan, new Vector2(MapSize, MapSize)), false);
        }
        foreach (var (a, b) in Exploration.TrailSegments())
        {
            var sa = W2S(a.X, a.Y); var sb = W2S(b.X, b.Y);
            DrawLine(sa, sb, new Color(0.69f, 0.16f, 0.1f, 0.75f), 2);
        }
        var ink = new Color("#2c2318"); string hoverText = null;
        // grid (km)
        for (int k = 1; k < 16; k++) { var a = W2S(k * 1024, 0); var b = W2S(k * 1024, WorldMap.Size); DrawLine(a, b, new Color(0.3f, 0.25f, 0.2f, 0.12f)); a = W2S(0, k * 1024); b = W2S(WorldMap.Size, k * 1024); DrawLine(a, b, new Color(0.3f, 0.25f, 0.2f, 0.12f)); }
        // region names
        if (_zoom < 4)
            foreach (var r in RegionInfo.All)
            {
                var anchors = new Dictionary<RegionId, Vector2> { [RegionId.SouthernTaiga] = new(5200, 14700), [RegionId.WhitewaterValley] = new(2300, 9300), [RegionId.LakeSeverny] = new(8700, 10700), [RegionId.IronRidge] = new(3200, 4800), [RegionId.NorthernTundra] = new(7800, 1400), [RegionId.ForgottenDistrict] = new(9300, 4300), [RegionId.BlackPine] = new(13300, 13500), [RegionId.EasternHighlands] = new(14200, 7600) };
                var p = W2S(anchors[r.Id].X, anchors[r.Id].Y);
                DrawString(font, p - new Vector2(80, 0), r.Name.ToUpper(), HorizontalAlignment.Center, 160, 14, new Color(0.35f, 0.25f, 0.15f, 0.55f));
            }
        foreach (var l in w.Lakes) if (l.Main || _zoom > 2.5f) { var p = W2S(l.X, l.Z); DrawString(font, p - new Vector2(60, 0), l.Name, HorizontalAlignment.Center, 120, l.Main ? 15 : 11, new Color("#2a4a6a")); }
        foreach (var s in w.Settlements)
        {
            var p = W2S(s.X, s.Z);
            DrawRect(new Rect2(p - new Vector2(6, 6), new Vector2(12, 12)), st.VisitedTowns.Contains(s.Id) ? new Color("#8e3b22") : new Color("#6a5a4a"));
            DrawString(font, p + new Vector2(10, 5), s.Name, HorizontalAlignment.Left, -1, 16, ink);
            if (p.DistanceTo(_hover) < 12) hoverText = $"{s.Name} — {s.Blurb}\nServices: {string.Join(", ", s.Services)}";
        }
        foreach (var poi in w.Pois)
        {
            if (!st.Known.Contains(poi.Id)) continue;
            var p = W2S(poi.X, poi.Z);
            bool disc = st.Discovered.Contains(poi.Id);
            var col = poi.Bandits ? new Color("#9a2a1a") : poi.Landmark ? new Color("#2c4a6a") : new Color("#3a3020");
            if (!disc) col.A = 0.6f;
            DrawCircle(p, poi.Landmark ? 5 : 3.5f, col);
            if (_zoom > 3 || poi.Landmark && _zoom > 1.6f) DrawString(font, p + new Vector2(7, 4), poi.Name, HorizontalAlignment.Left, -1, 12, col);
            if (p.DistanceTo(_hover) < 8) hoverText = $"{poi.Name} ({(disc ? "visited" : "not visited")})" + (Lore.HasMystery(poi.Id) && st.Mystery.Count > 0 ? "" : "");
        }
        foreach (var c in st.Camps) { var p = W2S(c.X, c.Z); DrawColoredPolygon(new[] { p + new Vector2(0, -7), p + new Vector2(6, 5), p + new Vector2(-6, 5) }, new Color("#4d5a31")); if (p.DistanceTo(_hover) < 8) hoverText = c.Name; }
        if (!string.IsNullOrEmpty(st.HomeId)) { var h = Home.Position(st.HomeId); if (h.HasValue) { var p = W2S(h.Value.X, h.Value.Z); DrawRect(new Rect2(p - new Vector2(7, 7), new Vector2(14, 14)), new Color("#4d5a31"), false, 3); DrawString(font, p + new Vector2(10, -6), "Home", HorizontalAlignment.Left, -1, 14, new Color("#4d5a31")); } }
        foreach (var ct in st.Contracts.Where(k => k.Accepted && !k.Done && !k.Failed && (k.TX != 0 || k.TZ != 0))) { var p = W2S(ct.TX, ct.TZ); DrawArc(p, 10, 0, MathF.Tau, 20, new Color("#d0602a"), 2); if (p.DistanceTo(_hover) < 12) hoverText = ct.Title; }
        foreach (var pin in st.Pins)
        {
            var p = W2S(pin.X, pin.Z); var col = Pins.Col(pin.Kind);
            DrawColoredPolygon(new[] { p + new Vector2(0, -8), p + new Vector2(6, 0), p + new Vector2(0, 8), p + new Vector2(-6, 0) }, col);
            DrawPolyline(new[] { p + new Vector2(0, -8), p + new Vector2(6, 0), p + new Vector2(0, 8), p + new Vector2(-6, 0), p + new Vector2(0, -8) }, new Color("#f2ead2"), 1.5f);
            if (_zoom > 2 || p.DistanceTo(_hover) < 10) DrawString(font, p + new Vector2(9, 4), Pins.Label(pin), HorizontalAlignment.Left, -1, 13, col);
            if (p.DistanceTo(_hover) < 10) hoverText = $"{Pins.Label(pin)} (day {pin.Day}) — click to edit";
        }
        if (Waypoint.HasValue) { var p = W2S(Waypoint.Value.X, Waypoint.Value.Z); DrawLine(p + new Vector2(-8, -8), p + new Vector2(8, 8), new Color("#d0902a"), 3); DrawLine(p + new Vector2(-8, 8), p + new Vector2(8, -8), new Color("#d0902a"), 3); }
        // player
        var pp = Player.I.GlobalPosition; var ps = W2S(pp.X, pp.Z);
        float yaw = Player.I.Yaw; var f = new Vector2(-MathF.Sin(yaw), -MathF.Cos(yaw)); var rr = new Vector2(-f.Y, f.X);
        DrawColoredPolygon(new[] { ps + f * 11, ps - f * 6 + rr * 7, ps - f * 3, ps - f * 6 - rr * 7 }, new Color("#b02a1a"));
        // legend
        DrawString(font, new Vector2(12, Size.Y - 14), $"Explored {Exploration.Fraction() * 100:0}% · " + "Wheel: zoom · Drag: pan · Click: drop a pin · Right click: waypoint · Squares: settlements · Dots: places you know · Diamonds: your pins", HorizontalAlignment.Left, -1, 14, ink);
        if (hoverText != null) { var box = new Rect2(_hover + new Vector2(14, 10), new Vector2(380, 54)); DrawRect(box, new Color("#f2ead2")); DrawRect(box, ink, false, 1); DrawMultilineString(font, box.Position + new Vector2(6, 18), hoverText, HorizontalAlignment.Left, 370, 14, -1, ink); }
    }
}

public static partial class Ui
{
    public static void OpenMap()
    {
        if (!Inv.HasTool("map")) { GameWorld.I.Notify("You don't have a map. The general store sells them.", false); return; }
        MapScreen.Prepare();
        var (s, v) = Panel("Map of the territory", new Vector2(1240, 860), true);
        s.ToggleAction = "map";
        var m = new MapScreen { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, ClipContents = true };
        v.AddChild(m);
        Audio.Play("map_open", -4);
        Push(s);
    }

    public static void OpenTrophies() => OpenJournal(2);

    public static void OpenJournal(int tab = 0)
    {
        var (s, v) = Panel("Journal", new Vector2(1100, 760));
        s.ToggleAction = "journal";
        var st = G.State;
        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        v.AddChild(tabs);
        // 1. entries
        {
            var sb = new System.Text.StringBuilder();
            foreach (var e in st.Journal.AsEnumerable().Reverse())
                sb.Append($"[color=#7d6f57]{Time(e.When)}[/color]  {(e.Kind is "trophy" or "mystery" ? "[b]" : "")}{e.Text}{(e.Kind is "trophy" or "mystery" ? "[/b]" : "")}\n");
            var r = Rich(sb.ToString(), 560); r.Name = "Diary"; tabs.AddChild(r);
        }
        // 2. contracts
        {
            var box = new VBoxContainer { Name = "Contracts" };
            var active = st.Contracts.Where(c => c.Accepted && !c.Done && !c.Failed).ToList();
            if (active.Count == 0) box.AddChild(L("No active contracts. Check a settlement's contract board.", 17, Faded));
            foreach (var c in active)
            {
                box.AddChild(L(c.Title, 19, Rust));
                box.AddChild(L(c.Desc, 16, null, true));
                box.AddChild(L($"{Contracts.ProgressText(c)} · reward {Money(c.Reward)} · from {G.World.Settlements[c.Giver].Name} · due {Time(c.Deadline)}", 15, Faded, true));
                var cc = c;
                box.AddChild(Row(Btn("Abandon", () => { cc.Failed = true; G.State.AddRep(cc.Faction, -2); Close(s); OpenJournal(1); }), Spacer()));
                box.AddChild(new HSeparator());
            }
            box.AddChild(L($"Contracts completed: {st.ContractsDone}", 15, Faded));
            tabs.AddChild(Scroll(box, 560)); tabs.GetChild<Control>(tabs.GetChildCount() - 1).Name = "Contracts";
        }
        // 3. trophies
        {
            var sb = new System.Text.StringBuilder("[b]Trophy log[/b]\n");
            foreach (var t in st.Trophies.OrderByDescending(t => t.Score))
            {
                string name = t.Species.StartsWith("fish_") ? Db.Fish.GetValueOrDefault(t.Species[5..])?.Name ?? t.Species : Db.Animals.GetValueOrDefault(t.Species)?.Name ?? t.Species;
                sb.Append($"{(t.Legendary ? "★ " : "")}{name} — {t.Weight:0.0} kg{(t.Species.StartsWith("fish_") ? "" : $", score {t.Score:0.0}")} {(t.Medal != "" ? $"[color=#8e3b22]{t.Medal}[/color]" : "")} · {t.Where}, {Time(t.When)}\n");
            }
            if (st.Trophies.Count == 0) sb.Append("Nothing yet. Examine your kills to record them.\n");
            sb.Append("\n[b]Collection[/b]\n");
            foreach (var a in Db.Animals.Values) sb.Append($"{(st.Kills.ContainsKey(a.Id) ? "☑" : "☐")} {a.Name}{(st.Kills.TryGetValue(a.Id, out var n) ? $" ×{n}" : "")}   ");
            sb.Append("\n");
            foreach (var f in Db.Fish.Values) sb.Append($"{(st.Catches.ContainsKey(f.Id) ? "☑" : "☐")} {f.Name}{(st.Catches.TryGetValue(f.Id, out var n) ? $" ×{n}" : "")}   ");
            sb.Append("\n\n[b]Legends[/b]\n");
            foreach (var a in Db.Animals.Values.Where(a => a.Legend != null)) sb.Append($"{(st.Legends.Contains(a.Id) ? "★ taken" : "?")}  {a.Legend} ({a.Name}){(st.Flags.Contains("legend_hint_" + a.Id) ? " — you've heard where it roams" : "")}\n");
            var r = Rich(sb.ToString(), 560); r.Name = "Trophies"; tabs.AddChild(r);
        }
        // 4. skills & stats
        {
            var box = new VBoxContainer { Name = "Skills" };
            foreach (var sk in Skills.All)
            {
                var row = new HBoxContainer();
                var l = L($"{char.ToUpper(sk[0]) + sk[1..]}  {Skills.Level(sk)}", 18); l.CustomMinimumSize = new Vector2(180, 0); row.AddChild(l);
                row.AddChild(Bar(Skills.Frac(sk), Olive, 200)); row.AddChild(L("  " + Skills.Desc[sk], 15, Faded));
                box.AddChild(row);
            }
            box.AddChild(new HSeparator());
            int disc = st.Discovered.Count, total = G.World.Pois.Count;
            box.AddChild(L($"Places discovered: {disc} / {total}   ·   Settlements visited: {st.VisitedTowns.Count} / {G.World.Settlements.Count}   ·   Distance walked: {st.P.Distance:0.0} km   ·   Days in the north: {st.Day}", 15, Faded, true));
            box.AddChild(L($"Animals taken: {st.Kills.Values.Sum()}   ·   Fish caught: {st.Catches.Values.Sum()}   ·   Documents found: {st.Lore.Count}", 15, Faded, true));
            box.AddChild(new HSeparator());
            box.AddChild(L("Long-term goals", 18, Rust));
            void Goal(string t, bool done) => box.AddChild(L($"{(done ? "☑" : "☐")} {t}", 16, done ? Good : Ink));
            Goal("Own a home in the north", !string.IsNullOrEmpty(st.HomeId));
            Goal("Fully equip your lodge (8 upgrades)", Home.UpgradeCount() >= 8);
            Goal("Visit every settlement", st.VisitedTowns.Count >= G.World.Settlements.Count);
            Goal("Discover every landmark", G.World.Pois.Where(p => p.Landmark).All(p => st.Discovered.Contains(p.Id)));
            Goal("Take every species", Db.Animals.Keys.All(st.Kills.ContainsKey));
            Goal("Hunt down a legendary animal", st.Legends.Count > 0);
            Goal("Solve a regional mystery", st.Mystery.Values.Any(x => x >= 3));
            Goal("Become a respected hunter (Association +50)", st.RepOf("hunters") >= 50);
            Goal("Own a vehicle", st.Vehicles.Any(x => x.Owned));
            Goal("Adopt a hunting dog", st.Dog.Adopted);
            tabs.AddChild(Scroll(box, 560)); tabs.GetChild<Control>(tabs.GetChildCount() - 1).Name = "Skills & goals";
        }
        // 5. documents & mysteries
        {
            var box = new VBoxContainer();
            box.AddChild(L("Mysteries", 19, Rust));
            foreach (var (id, (title, hint)) in Lore.Mysteries)
            {
                int stage = st.Mystery.GetValueOrDefault(id);
                if (stage == 0) continue;
                int max = Lore.Docs.Values.Where(d => d.Mystery == id).Max(d => d.Stage);
                box.AddChild(L($"{title} — {(stage >= max ? "solved" : $"lead {stage}/{max}")}: {hint}", 16, stage >= max ? Good : Ink, true));
            }
            if (st.Mystery.Count == 0) box.AddChild(L("Old letters and journals in abandoned places sometimes point somewhere else…", 16, Faded, true));
            box.AddChild(new HSeparator()); box.AddChild(L("Documents", 19, Rust));
            foreach (var id in st.Lore) { if (!Lore.Docs.TryGetValue(id, out var d)) continue; var dd = d; var b = Btn(d.Title, () => ShowDoc(dd.Title, dd.Text)); b.Alignment = HorizontalAlignment.Left; box.AddChild(b); }
            tabs.AddChild(Scroll(box, 560)); tabs.GetChild<Control>(tabs.GetChildCount() - 1).Name = "Documents";
        }
        // 6. nature notes (foraging)
        {
            static string When(float a, float b)
            {
                string P(float y) { string[] n = { "summer", "autumn", "winter", "spring" }; int si = (int)y % 4; float f = y - MathF.Floor(y); return (f < 0.34f ? "early " : f > 0.66f ? "late " : "mid-") + n[si]; }
                return $"{P(a)} to {P(Math.Min(b, 3.99f))}";
            }
            var sb = new System.Text.StringBuilder("[b]What grows where[/b]  (you know more as your survival skill grows)\n\n");
            int lvl = Skills.Level("survival");
            foreach (var k in Forage.Kinds)
            {
                if (k.Id == "agaric" && lvl < 2) continue;
                string hab = k.Habitat switch { "forest" => "forest floor", "open" => "meadows and clearings", "tundra" => "tundra and high ground", "wet" => "near rivers, lakes and marshes", "pines" => "under cedars and pines", _ => "anywhere" };
                string when = string.Join(" and ", Enumerable.Range(0, k.Season.Length / 2).Select(i => When(k.Season[i * 2], k.Season[i * 2 + 1])));
                sb.Append($"[b]{Db.Name(k.Item)}[/b] — {hab}, {when}.{(k.Id == "agaric" ? " [color=#9a2a1a]Poisonous — don't eat.[/color]" : "")}\n");
            }
            sb.Append($"\nForaged so far: {st.Stats.GetValueOrDefault("foraged")} portions.");
            var r = Rich(sb.ToString(), 560); r.Name = "Nature notes"; tabs.AddChild(r);
        }
        // 7. reputation
        {
            var box = new VBoxContainer();
            foreach (var f in Factions.All)
            {
                float rep = st.RepOf(f.Id);
                var row = new HBoxContainer();
                var l = L(f.Name, 18); l.CustomMinimumSize = new Vector2(320, 0); row.AddChild(l);
                row.AddChild(L($"{Factions.Standing(rep)} ({rep:+0;-0;0})", 16, rep >= 0 ? Good : Bad));
                box.AddChild(row); box.AddChild(L(f.Blurb, 14, Faded, true));
            }
            tabs.AddChild(Scroll(box, 560)); tabs.GetChild<Control>(tabs.GetChildCount() - 1).Name = "Reputation";
        }
        tabs.CurrentTab = Math.Clamp(tab, 0, tabs.GetTabCount() - 1);
        Audio.Play("journal", -6);
        Push(s);
    }
}

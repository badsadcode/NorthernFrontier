using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

public static partial class Ui
{
    static Control _menuBg;

    public static void MainMenu()
    {
        CloseAll();
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _menuBg?.QueueFree();
        var bg = new ColorRect { Color = new Color("#1a1c1c"), MouseFilter = Control.MouseFilterEnum.Ignore };
        bg.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var tex = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered, Modulate = new Color(0.55f, 0.55f, 0.55f), MouseFilter = Control.MouseFilterEnum.Ignore };
        tex.SetAnchorsPreset(Control.LayoutPreset.FullRect); bg.AddChild(tex);
        var t = new Timer { WaitTime = 0.5, Autostart = true }; bg.AddChild(t);
        bool requested = false;
        t.Timeout += () =>
        {
            if (tex.Texture == null && Main.I.WorldReady && !requested)
            {
                requested = true;
                var w = Main.I.World;
                var task = System.Threading.Tasks.Task.Run(() => MapRender.Render(w, 768, false));
                task.ContinueWith(r => Callable.From(() => { if (GodotObject.IsInstanceValid(tex)) tex.Texture = ImageTexture.CreateFromImage(r.Result); }).CallDeferred());
            }
        };
        Root.AddChild(bg); Root.MoveChild(bg, 0);
        _menuBg = bg;
        var (s, v) = Panel("", new Vector2(460, 560), false);
        s.Closable = false;
        v.AddChild(L("NORTHERN", 52, Rust)); v.AddChild(L("FRONTIER", 52, Ink));
        v.AddChild(L("A wilderness to inhabit. Bad Ideas Works.", 15, Faded));
        v.AddChild(new HSeparator());
        void B(string text, Action a, bool enabled = true) { var b = Btn(text, a); b.CustomMinimumSize = new Vector2(0, 44); b.Disabled = !enabled; v.AddChild(b); }
        var saves = SaveSystem.List();
        if (saves.Count > 0) B($"Continue — {saves[0].Name}, day {saves[0].Day}", () => { CloseMenuBg(); Main.I.LoadGame(saves[0].Slot); });
        B("New game", () => OpenNewGame());
        B("Load game", () => OpenLoad(), saves.Count > 0);
        B("Settings", () => OpenSettings());
        B("Quit", () => Root.GetTree().Quit());
        var gen = L("", 14, Faded); v.AddChild(gen);
        var timer = new Timer { WaitTime = 0.3, Autostart = true }; s.AddChild(timer);
        timer.Timeout += () => gen.Text = Main.I.WorldReady ? "The territory is ready." : "Generating the territory: " + Main.I.GenStage + "…";
        Push(s);
    }
    public static void CloseMenuBg() { _menuBg?.QueueFree(); _menuBg = null; }

    public static void OpenNewGame()
    {
        var (s, v) = Panel("A new life in the north", new Vector2(1060, 700));
        var cols = new HBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; cols.AddThemeConstantOverride("separation", 20); v.AddChild(cols);
        var left = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }; cols.AddChild(left);
        var right = new VBoxContainer { CustomMinimumSize = new Vector2(380, 0) }; cols.AddChild(right);
        left.AddChild(L("Name", 17, Faded));
        var name = new LineEdit { Text = new[] { "Yegor", "Nadia", "Arkady", "Vera", "Mikhail", "Olga", "Stepan", "Inna" }[new Random().Next(8)], CustomMinimumSize = new Vector2(320, 36) };
        left.AddChild(name);
        left.AddChild(L("Your past", 17, Faded));
        string bg = "hunter";
        var bgDesc = L(StartingKit.Backgrounds[0].blurb, 15, null, true);
        var bgRow = new HBoxContainer();
        foreach (var (id, n, blurb) in StartingKit.Backgrounds) { var b = Btn(n, () => { bg = id; bgDesc.Text = blurb; }); bgRow.AddChild(b); }
        left.AddChild(bgRow); left.AddChild(bgDesc);
        left.AddChild(L("Difficulty", 17, Faded));
        int diff = 1;
        var dDesc = L("Normal: the north is fair but doesn't forgive carelessness.", 15, null, true);
        var dRow = new HBoxContainer();
        foreach (var (i, n, d) in new[] { (0, "Relaxed", "Relaxed: slower hunger and cold, gentler animals and bandits."), (1, "Normal", "Normal: the north is fair but doesn't forgive carelessness."), (2, "Harsh", "Harsh: hungry winters, dangerous predators, sharp-shooting bandits.") })
            dRow.AddChild(Btn(n, () => { diff = i; dDesc.Text = d; }));
        left.AddChild(dRow); left.AddChild(dDesc);
        left.AddChild(L("You can fine-tune survival, hostiles and animal aggression separately in Settings at any time.", 14, Faded, true));
        // appearance preview
        right.AddChild(L("Appearance", 17, Faded));
        var bodies = new List<string>();
        foreach (var dir in new[] { "hunters", "villagers", "workers" })
        {
            using var da = DirAccess.Open($"res://assets/characters/{dir}");
            if (da == null) continue;
            foreach (var f in da.GetFiles()) if (f.EndsWith(".glb")) bodies.Add($"res://assets/characters/{dir}/{f}");
            foreach (var f in da.GetFiles()) if (f.EndsWith(".glb.import") && !bodies.Contains($"res://assets/characters/{dir}/{f[..^7]}")) bodies.Add($"res://assets/characters/{dir}/{f[..^7]}");
        }
        bodies = bodies.Distinct().ToList();
        int bi = 0;
        var svc = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(380, 470) };
        var svp = new SubViewport { Size = new Vector2I(380, 470), TransparentBg = true, OwnWorld3D = true };
        svc.AddChild(svp); right.AddChild(svc);
        var holder = new Node3D(); svp.AddChild(holder);
        svp.AddChild(new Camera3D { Position = new Vector3(0, 1.0f, 3.1f), Fov = 40, Current = true });
        svp.AddChild(new DirectionalLight3D { Rotation = new Vector3(-0.6f, 0.5f, 0) });
        var env = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.ClearColor, AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color(0.6f, 0.6f, 0.6f) };
        svp.AddChild(new WorldEnvironment { Environment = env });
        CharacterRig rig = null;
        void Show() { rig?.QueueFree(); if (bodies.Count == 0) return; rig = CharacterRig.Create(bodies[bi]); holder.AddChild(rig); rig.Play("Idle"); }
        Show();
        var spin = new Timer { WaitTime = 0.03, Autostart = true }; s.AddChild(spin); spin.Timeout += () => holder.RotateY(0.012f);
        right.AddChild(Row(Btn("◀", () => { bi = (bi - 1 + bodies.Count) % bodies.Count; Show(); }, 60), Spacer(), L(bodies.Count > 0 ? "Choose a face" : "", 15, Faded), Spacer(), Btn("▶", () => { bi = (bi + 1) % bodies.Count; Show(); }, 60)));
        v.AddChild(Row(Spacer(), Btn("Back", () => Close(s), 110), Btn("Begin", () =>
        {
            string n = string.IsNullOrWhiteSpace(name.Text) ? "Hunter" : name.Text.Trim();
            CloseAll(); CloseMenuBg();
            Main.I.NewGame(n, bodies.Count > 0 ? bodies[bi] : "", bg, diff);
        }, 160)));
        Push(s);
    }

    public static void OpenLoad()
    {
        var (s, v) = Panel("Load game", new Vector2(760, 600));
        var list = new VBoxContainer(); v.AddChild(Scroll(list, 460));
        Action refresh = null;
        refresh = () =>
        {
            foreach (var c in list.GetChildren()) c.QueueFree();
            foreach (var m in SaveSystem.List())
            {
                var row = new HBoxContainer();
                var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
                info.AddChild(L($"{m.Name} — day {m.Day}, {m.Season}", 18));
                info.AddChild(L($"{m.Slot} · {m.Region} · {Money(m.Money)} · played {TimeSpan.FromSeconds(m.Play):hh\\:mm} · {m.Saved:g}", 14, Faded));
                row.AddChild(info);
                var mm = m;
                row.AddChild(Btn("Load", () => { CloseAll(); CloseMenuBg(); Main.I.LoadGame(mm.Slot); }, 90));
                row.AddChild(Btn("Delete", () => Choice("Delete save", $"Delete {mm.Slot}? This can't be undone.", new[] { ("Delete", (Action)(() => { SaveSystem.Delete(mm.Slot); refresh(); })), ("Keep", null) }), 90));
                list.AddChild(row); list.AddChild(new HSeparator());
            }
        };
        refresh();
        Push(s);
    }

    public static void OpenSettings()
    {
        var (s, v) = Panel("Settings", new Vector2(860, 680));
        var tabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill }; v.AddChild(tabs);
        VBoxContainer Tab(string n) { var b = new VBoxContainer { Name = n }; b.AddThemeConstantOverride("separation", 10); tabs.AddChild(b); return b; }
        void Opt(VBoxContainer t, string label, string[] opts, int cur, Action<int> set)
        {
            var ob = new OptionButton { CustomMinimumSize = new Vector2(320, 34) };
            foreach (var o in opts) ob.AddItem(o);
            ob.Selected = Math.Clamp(cur, 0, opts.Length - 1);
            ob.ItemSelected += i => { set((int)i); Settings.Save(); Settings.Apply(GameWorld.I); };
            var l = L(label, 17); l.CustomMinimumSize = new Vector2(300, 0);
            t.AddChild(Row(l, ob));
        }
        void Slide(VBoxContainer t, string label, float min, float max, float cur, Action<float> set)
        {
            var sl = new HSlider { MinValue = min, MaxValue = max, Step = (max - min) / 100, Value = cur, CustomMinimumSize = new Vector2(320, 24) };
            var l = L(label, 17); l.CustomMinimumSize = new Vector2(300, 0);
            sl.ValueChanged += x => { set((float)x); Settings.Apply(GameWorld.I); };
            sl.DragEnded += _ => Settings.Save();
            t.AddChild(Row(l, sl));
        }
        void Check(VBoxContainer t, string label, bool cur, Action<bool> set)
        {
            var cb = new CheckBox { Text = label, ButtonPressed = cur };
            cb.Toggled += x => { set(x); Settings.Save(); Settings.Apply(GameWorld.I); };
            t.AddChild(cb);
        }
        var g = Tab("Graphics");
        Opt(g, "Quality", new[] { "Low (older laptops)", "Medium", "High" }, Settings.Quality, i => Settings.Quality = i);
        Opt(g, "Window", new[] { "Windowed", "Borderless fullscreen", "Exclusive fullscreen" }, Settings.WindowMode, i => Settings.WindowMode = i);
        Opt(g, "FPS limit", new[] { "30", "60", "90", "120", "144", "Unlimited" }, Array.IndexOf(new[] { 30, 60, 90, 120, 144, 0 }, Settings.FpsLimit), i => Settings.FpsLimit = new[] { 30, 60, 90, 120, 144, 0 }[i]);
        Check(g, "V-Sync", Settings.VSync, b => Settings.VSync = b);
        Slide(g, "Field of view", 55, 100, Settings.Fov, x => Settings.Fov = x);
        Slide(g, "Render scale (lower = faster)", 0.5f, 1f, Settings.RenderScale, x => Settings.RenderScale = x);
        var a = Tab("Audio");
        Slide(a, "Master", 0, 1, Settings.VolMaster, x => Settings.VolMaster = x);
        Slide(a, "Effects", 0, 1, Settings.VolSfx, x => Settings.VolSfx = x);
        Slide(a, "Ambience", 0, 1, Settings.VolAmb, x => Settings.VolAmb = x);
        Slide(a, "Music", 0, 1, Settings.VolMusic, x => Settings.VolMusic = x);
        Slide(a, "Interface", 0, 1, Settings.VolUi, x => Settings.VolUi = x);
        Check(a, "Music enabled (sparse ambient pieces)", Settings.MusicOn, b => Settings.MusicOn = b);
        var gm = Tab("Gameplay");
        Opt(gm, "Time speed", Settings.TimeSpeedNames, Settings.TimeSpeed, i => Settings.TimeSpeed = i);
        Opt(gm, "Autosave", new[] { "Off", "Every 5 minutes", "Every 10 minutes", "Every 20 minutes" }, Array.IndexOf(new[] { 0, 5, 10, 20 }, Settings.AutosaveMinutes), i => Settings.AutosaveMinutes = new[] { 0, 5, 10, 20 }[i]);
        Check(gm, "Pause while menus are open (inventory, map, journal…)", Settings.PauseInMenus, b => Settings.PauseInMenus = b);
        Check(gm, "Pause when the window loses focus", Settings.PauseOnFocusLoss, b => Settings.PauseOnFocusLoss = b);
        Check(gm, "Show tips", Settings.ShowHints, b => Settings.ShowHints = b);
        Check(gm, "Fog of war on the map (unexplored areas stay blank)", Settings.FogOfWar, b => Settings.FogOfWar = b);
        Opt(gm, "Path trail on the map", new[] { "Off", "Today's walk", "Last 7 days" }, Settings.TrailMode, i => Settings.TrailMode = i);
        Opt(gm, "Compass strip on screen", new[] { "Always (if you carry a compass)", "Only while holding the compass (N)", "Never — use the real one" }, Settings.HudCompass, i => Settings.HudCompass = i);
        if (G.State != null)
        {
            var diffs = new[] { "Relaxed", "Normal", "Harsh" };
            Opt(gm, "Survival difficulty", diffs, G.State.DiffSurvival, i => G.State.DiffSurvival = i);
            Opt(gm, "Hostile people", diffs, G.State.DiffHostiles, i => G.State.DiffHostiles = i);
            Opt(gm, "Animal aggression", diffs, G.State.DiffAnimals, i => G.State.DiffAnimals = i);
            Opt(gm, "Season length", new[] { "3 days", "7 days", "14 days", "30 days" }, Array.IndexOf(new[] { 3, 7, 14, 30 }, G.State.SeasonDays), i => G.State.SeasonDays = new[] { 3, 7, 14, 30 }[i]);
        }
        var c = Tab("Controls");
        Slide(c, "Mouse sensitivity", 0.2f, 3f, Settings.MouseSens, x => Settings.MouseSens = x);
        Check(c, "Invert mouse Y", Settings.InvertY, b => Settings.InvertY = b);
        var sb = new System.Text.StringBuilder("[table=2]");
        foreach (var (act, _, _, lab) in Controls.Map) sb.Append($"[cell][b]{Controls.KeyName(act)}[/b]   [/cell][cell]{lab}[/cell]");
        sb.Append("[/table]");
        c.AddChild(Rich(sb.ToString(), 330));
        Push(s);
    }
}

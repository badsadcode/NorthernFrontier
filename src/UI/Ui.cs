using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Screen manager + shared look ("field journal": paper panels, ink text, rust accents).
/// Screens are plain Controls built in code. Opening one releases the mouse and (optionally) pauses the world.
/// </summary>
public static partial class Ui
{
    public static CanvasLayer Layer; public static Control Root; public static Theme Theme;
    static readonly List<Control> _stack = new();
    static Control _loading; static Func<string> _loadingText; static Label _loadingLabel;
    public static bool IsOpen => _stack.Count > 0;
    public static ulong LastClose;
    static void UpdatePause()
    {
        var tree = Root?.GetTree(); if (tree == null) return;
        tree.Paused = _stack.Count > 0 && GameWorld.I != null && GameWorld.I.Ready && Settings.PauseInMenus;
    }
    public static readonly Color Paper = new("#e9e0c7"), PaperDark = new("#d8cba8"), Ink = new("#2c2318"), Faded = new("#7d6f57"), Rust = new("#8e3b22"), Olive = new("#4d5a31"), Good = new("#3f6b2c"), Bad = new("#9a2a1a");

    public static void Init(Node host)
    {
        Layer = new CanvasLayer { Layer = 10, Name = "UiLayer", ProcessMode = Node.ProcessModeEnum.Always };
        host.AddChild(Layer);
        Theme = MakeTheme();
        Root = new Control { Name = "UiRoot", MouseFilter = Control.MouseFilterEnum.Ignore, Theme = Theme };
        Root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        Layer.AddChild(Root);
    }

    static StyleBoxFlat Box(Color bg, Color border, int bw = 2, int radius = 3, int pad = 10)
    {
        var s = new StyleBoxFlat { BgColor = bg, BorderColor = border, CornerRadiusBottomLeft = radius, CornerRadiusBottomRight = radius, CornerRadiusTopLeft = radius, CornerRadiusTopRight = radius };
        s.SetBorderWidthAll(bw); s.SetContentMarginAll(pad);
        return s;
    }
    static Theme MakeTheme()
    {
        var t = new Theme();
        t.DefaultFontSize = 17;
        t.SetStylebox("panel", "PanelContainer", Box(Paper, new Color("#7a6a4e"), 2, 4, 14));
        t.SetStylebox("panel", "Panel", Box(Paper, new Color("#7a6a4e"), 2, 4, 14));
        t.SetColor("font_color", "Label", Ink);
        t.SetStylebox("normal", "Button", Box(PaperDark, new Color("#8a7a5c"), 1, 3, 6));
        t.SetStylebox("hover", "Button", Box(new Color("#cdbb8c"), Rust, 1, 3, 6));
        t.SetStylebox("pressed", "Button", Box(new Color("#b8a272"), Rust, 2, 3, 6));
        t.SetStylebox("disabled", "Button", Box(new Color("#ddd3b8"), new Color("#b0a68c"), 1, 3, 6));
        t.SetStylebox("focus", "Button", Box(new Color(0, 0, 0, 0), Rust, 1, 3, 6));
        t.SetColor("font_color", "Button", Ink); t.SetColor("font_hover_color", "Button", Rust); t.SetColor("font_pressed_color", "Button", Ink); t.SetColor("font_disabled_color", "Button", Faded);
        t.SetStylebox("normal", "LineEdit", Box(new Color("#f4eedc"), new Color("#8a7a5c"), 1, 3, 6));
        t.SetColor("font_color", "LineEdit", Ink);
        t.SetStylebox("panel", "TabContainer", Box(Paper, new Color("#7a6a4e"), 2, 4, 10));
        t.SetStylebox("tab_selected", "TabContainer", Box(Paper, new Color("#7a6a4e"), 2, 3, 8));
        t.SetStylebox("tab_unselected", "TabContainer", Box(PaperDark, new Color("#9a8a6c"), 1, 3, 8));
        t.SetStylebox("tab_hovered", "TabContainer", Box(new Color("#cdbb8c"), Rust, 1, 3, 8));
        t.SetColor("font_selected_color", "TabContainer", Ink); t.SetColor("font_unselected_color", "TabContainer", Faded); t.SetColor("font_hovered_color", "TabContainer", Rust);
        t.SetStylebox("panel", "ItemList", Box(new Color("#f1e9d2"), new Color("#a8987a"), 1, 2, 6));
        t.SetColor("font_color", "ItemList", Ink); t.SetColor("font_selected_color", "ItemList", Rust);
        t.SetStylebox("selected", "ItemList", Box(new Color("#d6c493"), Rust, 1, 2, 2));
        t.SetStylebox("selected_focus", "ItemList", Box(new Color("#d6c493"), Rust, 1, 2, 2));
        t.SetStylebox("background", "ProgressBar", Box(new Color("#cfc3a2"), new Color("#8a7a5c"), 1, 2, 0));
        t.SetStylebox("fill", "ProgressBar", Box(Olive, Olive, 0, 2, 0));
        t.SetColor("font_color", "ProgressBar", Ink);
        t.SetColor("font_color", "CheckBox", Ink); t.SetColor("font_hover_color", "CheckBox", Rust);
        t.SetColor("font_color", "OptionButton", Ink);
        t.SetStylebox("normal", "OptionButton", Box(PaperDark, new Color("#8a7a5c"), 1, 3, 6));
        t.SetColor("default_color", "RichTextLabel", Ink);
        t.SetStylebox("normal", "RichTextLabel", Box(new Color(0, 0, 0, 0), new Color(0, 0, 0, 0), 0, 0, 4));
        t.SetStylebox("panel", "PopupMenu", Box(Paper, new Color("#7a6a4e"), 1, 3, 4));
        t.SetColor("font_color", "PopupMenu", Ink); t.SetColor("font_hover_color", "PopupMenu", Rust);
        t.SetStylebox("hover", "PopupMenu", Box(PaperDark, Rust, 1, 2, 2));
        return t;
    }

    // ------------------------------------------------------------------ stack
    public static T Push<T>(T screen) where T : Control
    {
        if (screen.GetParent() == null) Root.AddChild(screen);
        _stack.Add(screen);
        Input.MouseMode = Input.MouseModeEnum.Visible;
        Audio.Play("ui_open", -8);
        UpdatePause();
        return screen;
    }
    public static void Close(Control screen)
    {
        if (screen == null) return;
        _stack.Remove(screen);
        if (GodotObject.IsInstanceValid(screen)) screen.QueueFree();
        Audio.Play("ui_close", -10);
        LastClose = Godot.Time.GetTicksMsec();
        UpdatePause();
        if (_stack.Count == 0 && GameWorld.I != null && GameWorld.I.Ready && !(GameWorld.I.Player?.Dead ?? true)) Input.MouseMode = Input.MouseModeEnum.Captured;
    }
    public static void CloseTop() { if (_stack.Count > 0) Close(_stack[^1]); }
    public static void CloseAll() { foreach (var s in _stack.ToArray()) Close(s); }
    public static Control Top => _stack.Count > 0 ? _stack[^1] : null;

    /// <summary>A centred paper panel of the given size, wrapped in a dimmer, closed by Esc.</summary>
    public static (Screen root, VBoxContainer body) Panel(string title, Vector2 size, bool dim = true)
    {
        var s = new Screen { Name = "Screen_" + title };
        s.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        if (dim) { var bg = new ColorRect { Color = new Color(0.05f, 0.05f, 0.04f, 0.55f), MouseFilter = Control.MouseFilterEnum.Stop }; bg.SetAnchorsPreset(Control.LayoutPreset.FullRect); s.AddChild(bg); }
        var pc = new PanelContainer();
        pc.SetAnchorsPreset(Control.LayoutPreset.Center);
        pc.CustomMinimumSize = size; pc.Size = size;
        pc.Position = -size / 2;
        pc.SetAnchorsPreset(Control.LayoutPreset.Center, true);
        pc.OffsetLeft = -size.X / 2; pc.OffsetRight = size.X / 2; pc.OffsetTop = -size.Y / 2; pc.OffsetBottom = size.Y / 2;
        s.AddChild(pc);
        var v = new VBoxContainer(); v.AddThemeConstantOverride("separation", 8);
        pc.AddChild(v);
        if (!string.IsNullOrEmpty(title))
        {
            var h = new HBoxContainer(); v.AddChild(h);
            var t = L(title, 26, Rust); t.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill; h.AddChild(t);
            var x = Btn("✕", () => Close(s)); x.CustomMinimumSize = new Vector2(36, 32); h.AddChild(x);
            v.AddChild(new HSeparator());
        }
        return (s, v);
    }

    public static Label L(string text, int size = 17, Color? col = null, bool wrap = false)
    {
        var l = new Label { Text = text, AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off };
        if (size != 17) l.AddThemeFontSizeOverride("font_size", size);
        if (col.HasValue) l.AddThemeColorOverride("font_color", col.Value);
        return l;
    }
    public static Button Btn(string text, Action onClick, int minW = 0)
    {
        var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None };
        if (minW > 0) b.CustomMinimumSize = new Vector2(minW, 34);
        b.Pressed += () => { Audio.Play("ui_click", -8); onClick?.Invoke(); };
        b.MouseEntered += () => Audio.Play("ui_hover", -18);
        return b;
    }
    public static RichTextLabel Rich(string bb, int minH = 0)
    {
        var r = new RichTextLabel { BbcodeEnabled = true, Text = bb, FitContent = minH == 0, ScrollActive = minH > 0, SelectionEnabled = false };
        r.AddThemeColorOverride("default_color", Ink);
        if (minH > 0) { r.CustomMinimumSize = new Vector2(0, minH); r.SizeFlagsVertical = Control.SizeFlags.ExpandFill; }
        return r;
    }
    public static HBoxContainer Row(params Control[] items) { var h = new HBoxContainer(); h.AddThemeConstantOverride("separation", 8); foreach (var i in items) h.AddChild(i); return h; }
    public static Control Spacer() => new Control { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
    public static ScrollContainer Scroll(Control content, float minH = 300)
    {
        var sc = new ScrollContainer { CustomMinimumSize = new Vector2(0, minH), SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        content.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        sc.AddChild(content); return sc;
    }
    public static ProgressBar Bar(float v, Color fill, float w = 160)
    {
        var b = new ProgressBar { MinValue = 0, MaxValue = 1, Value = v, ShowPercentage = false, CustomMinimumSize = new Vector2(w, 12) };
        var sb = new StyleBoxFlat { BgColor = fill }; b.AddThemeStyleboxOverride("fill", sb);
        return b;
    }
    public static string Money(int r) => $"{r:N0} ₽".Replace(",", " ");
    public static string Time(double minutes) { int d = (int)(minutes / 1440) + 1; int h = (int)(minutes % 1440 / 60), m = (int)(minutes % 60); return $"Day {d}, {h:00}:{m:00}"; }

    // ------------------------------------------------------------------ simple dialogs
    public static void ShowDoc(string title, string text)
    {
        var (s, v) = Panel("", new Vector2(640, 560));
        var t = L(title, 24, Rust, true); v.AddChild(t);
        v.AddChild(new HSeparator());
        var r = Rich("[i]" + text.Replace("[", "(").Replace("]", ")") + "[/i]", 380);
        v.AddChild(r);
        v.AddChild(Row(Spacer(), Btn("Close", () => Close(s), 120)));
        Push(s);
    }

    public static void Choice(string title, string text, (string label, Action act)[] options)
    {
        var (s, v) = Panel(title, new Vector2(560, 300));
        v.AddChild(L(text, 17, null, true));
        v.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        var row = new HBoxContainer(); row.AddChild(Spacer());
        foreach (var (label, act) in options) row.AddChild(Btn(label, () => { Close(s); act?.Invoke(); }, 140));
        v.AddChild(row);
        Push(s);
    }

    public static void Loading(Func<string> text)
    {
        CloseLoading();
        _loadingText = text;
        _loading = new ColorRect { Color = new Color(0.07f, 0.08f, 0.09f), MouseFilter = Control.MouseFilterEnum.Stop };
        _loading.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        var c = new CenterContainer(); c.SetAnchorsPreset(Control.LayoutPreset.FullRect); _loading.AddChild(c);
        var v = new VBoxContainer(); c.AddChild(v);
        v.AddChild(L("NORTHERN FRONTIER", 44, new Color("#d8cfb4")));
        _loadingLabel = L(text(), 18, new Color("#a89c80")); v.AddChild(_loadingLabel);
        var tip = L(Tips[new Random().Next(Tips.Length)], 16, new Color("#7f7560"), true); tip.CustomMinimumSize = new Vector2(620, 0); v.AddChild(tip);
        Root.AddChild(_loading);
        _loading.SetProcess(true);
        var timer = new Timer { WaitTime = 0.2, Autostart = true }; _loading.AddChild(timer);
        timer.Timeout += () => { if (_loadingLabel != null && GodotObject.IsInstanceValid(_loadingLabel)) _loadingLabel.Text = _loadingText(); };
    }
    public static void CloseLoading() { if (_loading != null && GodotObject.IsInstanceValid(_loading)) _loading.QueueFree(); _loading = null; }

    static readonly string[] Tips =
    {
        "Tip: animals smell you from downwind. Check the wind in the top bar and approach into it.",
        "Tip: fresh tracks are dark and crisp. Look at a track (aim at it) to read species, age and direction.",
        "Tip: a clean shot to the heart and lungs drops game quickly. Gut shots mean a long blood trail.",
        "Tip: crouch to move quietly. Camo clothing and dusk light make you harder to see.",
        "Tip: in winter, lakes freeze. Drill through with an ice auger and fish for perch and pike.",
        "Tip: boil river water before drinking it. A campfire and a cooking pot is all you need.",
        "Tip: hunted areas recover over a few days. New hunting grounds are often the best hunting grounds.",
        "Tip: contracts are optional. Plenty of hunters live off meat, hides and the odd lucky find.",
        "Tip: smoked meat and fish keep for weeks and sell for more than fresh.",
        "Tip: Shift while aiming holds your breath and steadies the rifle.",
        "Tip: rest by a fire. Sitting and watching the snow fall is a perfectly valid way to spend an evening.",
    };

    public static void DeathScreen(string why)
    {
        var (s, v) = Panel("", new Vector2(560, 300));
        v.AddChild(L("You died.", 34, Bad));
        v.AddChild(L(why switch { "fall" => "The fall was too much.", "gunshot" => "Shot in the wilderness.", "exposure" => "The cold, the hunger, the exhaustion — the north takes the careless.", _ => $"Killed by {why}." }, 18, null, true));
        v.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        var row = Row(Spacer());
        if (SaveSystem.Exists("autosave")) row.AddChild(Btn("Load autosave", () => Main.I.LoadGame("autosave"), 160));
        if (SaveSystem.Exists("quicksave")) row.AddChild(Btn("Load quicksave", () => Main.I.LoadGame("quicksave"), 160));
        row.AddChild(Btn("Main menu", () => Main.I.QuitToMenu(), 140));
        v.AddChild(row);
        s.Closable = false;
        Push(s);
    }

    public static void OpenRest(bool sleep)
    {
        var (s, v) = Panel(sleep ? "Sleep" : "Rest / wait", new Vector2(500, 300));
        var st = G.State;
        bool canSleep = sleep || Player.I.Indoors || (GameWorld.I.Camping?.InTent(Player.I.GlobalPosition) ?? false) || Inv.HasTool("bedroll");
        v.AddChild(L(sleep || canSleep ? "Sleeping restores energy and health. You will wake if something threatens you." : "Without shelter or a sleeping bag you can only rest. Rest restores a little energy.", 16, null, true));
        int hours = 6;
        var lab = L($"{hours} hours", 22, Rust);
        var sl = new HSlider { MinValue = 1, MaxValue = 12, Value = hours, Step = 1, CustomMinimumSize = new Vector2(380, 24) };
        sl.ValueChanged += x => { hours = (int)x; lab.Text = $"{hours} hours — until {(int)((st.HourF + hours) % 24):00}:{(int)(st.Minutes % 60):00}"; };
        v.AddChild(lab); v.AddChild(sl);
        v.AddChild(new Control { SizeFlagsVertical = Control.SizeFlags.ExpandFill });
        var row = Row(Spacer());
        if (canSleep) row.AddChild(Btn("Sleep", () => { Close(s); GameWorld.I.Sleep(hours, true); }, 120));
        row.AddChild(Btn("Wait", () => { Close(s); GameWorld.I.Sleep(hours, false); }, 120));
        row.AddChild(Btn("Until morning", () => { Close(s); float h = (7 - st.HourF + 24) % 24; if (h < 1) h += 24; GameWorld.I.Sleep(MathF.Min(16, h), canSleep); }, 150));
        v.AddChild(row);
        Push(s);
    }

    public static void OpenHelp(bool welcome = false)
    {
        var (s, v) = Panel(welcome ? "Welcome to the frontier" : "Controls", new Vector2(820, 640));
        var sb = new System.Text.StringBuilder();
        if (welcome) sb.Append("[b]You've arrived in Kedrovka[/b], a hunting village in the Southern Taiga. Nobody here will tell you what to do. Hunt, fish, explore, trade, take contracts from the board — or just sit by a fire and watch the weather.\n\nA good first evening: check the [b]contract board[/b], buy a few cartridges at the hunting shop, walk into the forest, find fresh tracks and follow them.\n\n");
        sb.Append("[table=2]");
        foreach (var (a, _, _, label) in Controls.Map) sb.Append($"[cell][b]{Controls.KeyName(a)}[/b]   [/cell][cell]{label}[/cell]");
        sb.Append("[/table]\n\n[b]Hunting:[/b] hold RMB to aim or glass with binoculars (5). Read tracks by looking at them. Approach into the wind. Aim for heart and lungs, just behind the front leg. Examine a kill (E) to field dress it.\n[b]Fishing:[/b] equip a rod (6), LMB to cast at water, LMB when the float dips, then hold LMB to reel — ease off when the line tension gets high.");
        v.AddChild(Rich(sb.ToString(), 480));
        v.AddChild(Row(Spacer(), Btn(welcome ? "Into the forest" : "Close", () => Close(s), 160)));
        Push(s);
    }

    public static void OpenPause()
    {
        var (s, v) = Panel("Paused", new Vector2(420, 520));
        var st = G.State;
        v.AddChild(L($"{st.CharName} — {Time(st.Minutes)}", 16, Faded));
        void B(string t, Action a) { var b = Btn(t, a); b.CustomMinimumSize = new Vector2(0, 40); v.AddChild(b); }
        B("Resume", () => Close(s));
        B("Save game", () => { SaveSystem.Save(string.IsNullOrEmpty(st.SlotName) || st.SlotName is "autosave" or "quicksave" ? SaveSystem.NewSlotName() : st.SlotName); GameWorld.I.Notify("Game saved.", false); Close(s); });
        B("Load game", () => OpenLoad());
        B("Settings", () => OpenSettings());
        B("Controls", () => OpenHelp());
        B("Save and quit to menu", () => { SaveSystem.Save(string.IsNullOrEmpty(st.SlotName) || st.SlotName is "autosave" or "quicksave" ? SaveSystem.NewSlotName() : st.SlotName); Main.I.QuitToMenu(); });
        B("Quit to desktop", () => { SaveSystem.Save("autosave"); s.GetTree().Quit(); });
        Push(s);
    }
}

/// <summary>Base for screens: Esc (or the key that opened it) closes.</summary>
public partial class Screen : Control
{
    public bool Closable = true;
    public string ToggleAction;
    public override void _UnhandledInput(InputEvent e)
    {
        if (Ui.Top != this) return;
        if (Closable && (e.IsActionPressed("pause") || ToggleAction != null && e.IsActionPressed(ToggleAction)))
        {
            GetViewport().SetInputAsHandled();
            Ui.Close(this);
        }
    }
}

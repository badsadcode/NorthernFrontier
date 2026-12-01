using Godot;

namespace NF;

/// <summary>Input actions registered in code (keeps project.godot clean, easy to document in-game).</summary>
public static class Controls
{
    public static readonly (string action, Key key, MouseButton mouse, string label)[] Map =
    {
        ("move_forward", Key.W, 0, "Move forward"), ("move_back", Key.S, 0, "Move back"), ("move_left", Key.A, 0, "Move left"), ("move_right", Key.D, 0, "Move right"),
        ("run", Key.Shift, 0, "Run / hold breath while aiming"), ("crouch", Key.C, 0, "Crouch (toggle)"), ("jump", Key.Space, 0, "Jump / swim up"),
        ("interact", Key.E, 0, "Interact / pick up"), ("fire", 0, MouseButton.Left, "Fire / use"), ("aim", 0, MouseButton.Right, "Aim / glass"),
        ("reload", Key.R, 0, "Reload"), ("ammo_cycle", Key.T, 0, "Change ammunition"), ("light", Key.F, 0, "Flashlight"), ("call", Key.G, 0, "Use animal caller"),
        ("view", Key.V, 0, "First / third person"), ("holster", Key.X, 0, "Holster"),
        ("slot1", Key.Key1, 0, "Primary weapon"), ("slot2", Key.Key2, 0, "Secondary weapon"), ("slot3", Key.Key3, 0, "Sidearm"), ("slot4", Key.Key4, 0, "Knife / hatchet"),
        ("slot5", Key.Key5, 0, "Binoculars / rangefinder"), ("slot6", Key.Key6, 0, "Fishing rod"), ("slot7", Key.Key7, 0, "Camera"), ("slot8", Key.Key8, 0, "Caller"),
        ("inventory", Key.Tab, 0, "Inventory"), ("map", Key.M, 0, "Paper map (press again: full map)"), ("compass", Key.N, 0, "Hold compass"), ("pin", Key.P, 0, "Drop a map pin here"), ("journal", Key.J, 0, "Journal"), ("craft", Key.K, 0, "Crafting"),
        ("camp", Key.B, 0, "Camp menu"), ("rest", Key.Z, 0, "Rest / wait"), ("dog", Key.Q, 0, "Dog: follow / stay"), ("pause", Key.Escape, 0, "Pause"),
        ("quicksave", Key.F5, 0, "Quick save"), ("quickload", Key.F9, 0, "Quick load"), ("help", Key.F1, 0, "Controls"), ("hud", Key.F2, 0, "Hide HUD"),
    };

    public static void Register()
    {
        foreach (var (a, k, m, _) in Map)
        {
            if (InputMap.HasAction(a)) InputMap.EraseAction(a);
            InputMap.AddAction(a, 0.2f);
            if (k != 0) InputMap.ActionAddEvent(a, new InputEventKey { PhysicalKeycode = k });
            if (m != 0) InputMap.ActionAddEvent(a, new InputEventMouseButton { ButtonIndex = m });
        }
        // arrow keys as alternative movement
        InputMap.ActionAddEvent("move_forward", new InputEventKey { PhysicalKeycode = Key.Up });
        InputMap.ActionAddEvent("move_back", new InputEventKey { PhysicalKeycode = Key.Down });
        InputMap.ActionAddEvent("move_left", new InputEventKey { PhysicalKeycode = Key.Left });
        InputMap.ActionAddEvent("move_right", new InputEventKey { PhysicalKeycode = Key.Right });
        InputMap.ActionAddEvent("inventory", new InputEventKey { PhysicalKeycode = Key.I });
    }

    public static string KeyName(string action)
    {
        foreach (var e in InputMap.ActionGetEvents(action))
        {
            if (e is InputEventKey k) return OS.GetKeycodeString(k.PhysicalKeycode);
            if (e is InputEventMouseButton mb) return mb.ButtonIndex == MouseButton.Left ? "LMB" : mb.ButtonIndex == MouseButton.Right ? "RMB" : "Mouse";
        }
        return "?";
    }
}

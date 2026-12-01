using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Owned vehicles: an old UAZ, a snowmobile, a small motorboat. Simple arcade handling on the terrain (or water),
/// fuel, wear and a storage box. Walking stays the main way to explore; vehicles make long hauls easier.
/// </summary>
public partial class Vehicles : Node3D
{
    public record VType(string Id, string Name, string Prop, int Price, float Speed, float FuelPerKm, string Terrain, float Capacity);
    public static readonly VType[] Types =
    {
        new("uaz", "UAZ off-roader", "uaz", 65000, 15, 0.012f, "land", 120),
        new("snowmobile", "Buran snowmobile", "snowmobile", 38000, 18, 0.009f, "snow", 40),
        new("boat", "Aluminium motorboat", "boat", 26000, 11, 0.008f, "water", 80),
    };
    readonly Dictionary<string, Node3D> _nodes = new();
    public Node3D Current; VehicleState _cur; float _speed, _yaw; AudioStreamPlayer3D _engine; float _scanT;

    VType T(VehicleState v) => Types.First(t => t.Id == v.Type);

    public override void _Process(double delta)
    {
        if (G.State == null || Player.I == null) return;
        _scanT -= (float)delta;
        if (_scanT <= 0)
        {
            _scanT = 1; var p = Player.I.GlobalPosition;
            foreach (var v in G.State.Vehicles)
            {
                bool near = new Vector2(v.X - p.X, v.Z - p.Z).Length() < 400;
                if (near && !_nodes.ContainsKey(v.Id)) _nodes[v.Id] = Make(v);
                else if (!near && _nodes.ContainsKey(v.Id) && _cur != v) { _nodes[v.Id].QueueFree(); _nodes.Remove(v.Id); }
            }
        }
        if (_cur != null) Drive((float)delta);
    }

    Node3D Make(VehicleState v)
    {
        var root = new Node3D { Name = "Veh_" + v.Id }; AddChild(root);
        var body = Props.Make(T(v).Prop, Hash.Str(v.Id)); root.AddChild(body);
        var it = Interactable.Make("vehicle", $"{T(v).Name}: drive", new Vector3(2.2f, 1.6f, 4), new Vector3(0, 0.8f, 0)); it.Data["id"] = v.Id; root.AddChild(it);
        var st = Interactable.Make("container", $"{T(v).Name}: storage", new Vector3(1.6f, 1f, 0.8f), new Vector3(0, 0.8f, -1.8f)); st.Data["id"] = "veh_" + v.Id; st.Data["title"] = T(v).Name; st.Data["loot"] = "none"; root.AddChild(st);
        G.State.Containers["veh_" + v.Id] = v.Storage; G.State.Looted["veh_" + v.Id] = 1e12;
        root.GlobalPosition = new Vector3(v.X, v.Y, v.Z); root.Rotation = new Vector3(0, v.Yaw, 0);
        return root;
    }

    public void Enter(string id)
    {
        var v = G.State.Vehicles.FirstOrDefault(x => x.Id == id); if (v == null || !_nodes.ContainsKey(id)) return;
        if (!v.Owned) { GameWorld.I.Notify("That's not yours.", false); return; }
        if (v.Fuel <= 0.001f) { GameWorld.I.Notify("The tank is empty. Pour in a petrol canister (have one in your pack and try again).", false); if (Inv.Remove("petrol")) { v.Fuel = MathF.Min(1, v.Fuel + 0.25f); Audio.Play("pour"); } return; }
        if (v.Cond < 0.15f) { GameWorld.I.Notify("It won't start. Repair it with a toolbox and mechanical parts.", false); if (Inv.HasTool("toolbox") && Inv.Remove("mech_parts")) { v.Cond = 0.7f; GameWorld.I.PassTime(90); GameWorld.I.Notify("Repaired.", false); } return; }
        _cur = v; Current = _nodes[id]; _yaw = v.Yaw; _speed = 0;
        Player.I.InVehicle = true; Player.I.SelectSlot("");
        Player.I.GetNode<CollisionShape3D>("Shape").Disabled = true;
        Player.I.Rig.Visible = false;
        _engine = Audio.PlayLoop("engine_loop", Current, -6);
    }
    public void Exit()
    {
        if (_cur == null) return;
        var side = Current.GlobalBasis.X * 2.2f;
        var p = Current.GlobalPosition + side; p.Y = G.World.GroundHeight(p.X, p.Z) + 0.3f;
        Player.I.GetNode<CollisionShape3D>("Shape").Disabled = false;
        Player.I.InVehicle = false; Player.I.Rig.Visible = true;
        Player.I.Teleport(p, Player.I.Yaw);
        Persist(); if (_engine != null) Audio.StopLoop(_engine); _engine = null;
        _cur = null; Current = null;
    }
    public void Persist() { foreach (var v in G.State.Vehicles) if (_nodes.TryGetValue(v.Id, out var n) && IsInstanceValid(n)) { v.X = n.GlobalPosition.X; v.Y = n.GlobalPosition.Y; v.Z = n.GlobalPosition.Z; v.Yaw = n.Rotation.Y; } }

    void Drive(float dt)
    {
        var t = T(_cur); var W = G.World; var n = Current;
        float throttle = Input.GetAxis("move_back", "move_forward"), steer = Input.GetAxis("move_right", "move_left");
        if (Ui.IsOpen) { throttle = 0; steer = 0; }
        var p = n.GlobalPosition;
        float snow = GameWorld.I.SnowCover; bool water = W.WaterLevel(p.X, p.Z) > WorldMap.NoWater + 1 && W.WaterDepth(p.X, p.Z) > 0.4f && !GameWorld.I.Water.Frozen;
        float maxSp = t.Speed * (t.Terrain == "snow" ? (snow > 0.4f || GameWorld.I.Water.Frozen && water ? 1 : 0.25f) : t.Terrain == "water" ? (water ? 1 : 0.05f) : water ? 0.1f : 1);
        if (_cur.Fuel <= 0) maxSp = 0;
        maxSp *= 0.5f + 0.5f * _cur.Cond;
        _speed = M.Approach(_speed, throttle * maxSp * (throttle < 0 ? 0.4f : 1), dt * (MathF.Abs(throttle) > 0.1f ? 6 : 4));
        _yaw += steer * dt * 1.4f * M.Clamp01(MathF.Abs(_speed) / 3) * MathF.Sign(_speed);
        var fwd = new Vector3(MathF.Sin(_yaw), 0, MathF.Cos(_yaw));
        var np = p + fwd * _speed * dt;
        // obstacles: tree trunks and buildings
        var space = GetWorld3D().DirectSpaceState;
        var q = PhysicsRayQueryParameters3D.Create(p + Vector3.Up * 0.9f, p + Vector3.Up * 0.9f + fwd * MathF.Sign(_speed) * (2.4f + MathF.Abs(_speed) * dt), 1);
        var hit = space.IntersectRay(q);
        if (hit.Count > 0 && !(hit["collider"].AsGodotObject() is StaticBody3D sb && sb.Name.ToString().StartsWith("Ground"))) { if (MathF.Abs(_speed) > 8) { _cur.Cond -= 0.05f; Audio.Play3D("impact_metal", p, 0); } _speed = 0; np = p; }
        float gy = t.Terrain == "water" && water ? W.WaterLevel(np.X, np.Z) : W.GroundHeight(np.X, np.Z);
        if (t.Terrain != "water" && W.WaterLevel(np.X, np.Z) > gy && GameWorld.I.Water.Frozen) gy = W.WaterLevel(np.X, np.Z);
        if (!W.InBounds(np.X, np.Z, 300)) np = p;
        np.Y = M.Lerp(p.Y, gy, M.Clamp01(dt * 10));
        n.GlobalPosition = np;
        // tilt with the ground
        float hf = W.GroundHeight(np.X + fwd.X * 1.6f, np.Z + fwd.Z * 1.6f), hb = W.GroundHeight(np.X - fwd.X * 1.6f, np.Z - fwd.Z * 1.6f);
        float pitch = t.Terrain == "water" ? MathF.Sin(Time.GetTicksMsec() / 600f) * 0.03f : -MathF.Atan2(hf - hb, 3.2f);
        n.Rotation = new Vector3(pitch, _yaw, 0);
        _cur.Fuel = MathF.Max(0, _cur.Fuel - MathF.Abs(_speed) * dt / 1000f * t.FuelPerKm * 20);
        if (_engine != null) _engine.PitchScale = 0.7f + MathF.Abs(_speed) / t.Speed * 0.9f;
        Player.I.GlobalPosition = np + Vector3.Up * 0.6f;
        GameWorld.I.Terrain.Focus = np;
        if (_cur.Fuel <= 0 && MathF.Abs(_speed) < 0.1f && Time.GetTicksMsec() % 3000 < 20) GameWorld.I.Notify("Out of fuel.", false);
    }

    public static void OpenDealer(int sid)
    {
        var (s, v) = Ui.Panel("Vehicles for sale", new Vector2(720, 460));
        v.AddChild(Ui.L("\"Not new. Not pretty. They start, mostly.\"", 16, null, true));
        foreach (var t in Types)
        {
            var tt = t;
            bool own = G.State.Vehicles.Any(x => x.Type == t.Id && x.Owned);
            v.AddChild(Ui.Row(Ui.L($"{t.Name} — {Ui.Money(t.Price)}  ({(t.Terrain == "land" ? "roads and tracks" : t.Terrain == "snow" ? "snow and ice only" : "rivers and lakes")}, carries {t.Capacity} kg)", 16, null, true), Ui.Spacer(), own ? Ui.L("Owned", 16, Ui.Good) : Ui.Btn("Buy", () =>
            {
                var st = G.State;
                if (st.P.Money < tt.Price) { GameWorld.I.Notify("You can't afford it.", false); return; }
                st.P.Money -= tt.Price;
                var town = G.World.Settlements[sid];
                var spot = new Vector3(town.X + 14, 0, town.Z + 10);
                if (tt.Terrain == "water") { var wp = Wildlife.I.NearestWater(new Vector3(town.X, 0, town.Z), 600); if (wp.HasValue) spot = wp.Value; }
                spot.Y = G.World.GroundHeight(spot.X, spot.Z);
                st.Vehicles.Add(new VehicleState { Id = $"v{(long)st.Minutes}", Type = tt.Id, X = spot.X, Y = spot.Y, Z = spot.Z, Fuel = 0.8f, Cond = 0.85f, Owned = true });
                st.Log($"Bought a {tt.Name.ToLower()}.", "home");
                GameWorld.I.Notify($"Your {tt.Name} is parked nearby. Press E on it to drive.", true);
                Ui.Close(s);
            }, 90)));
        }
        Ui.Push(s);
    }
}

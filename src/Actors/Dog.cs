using System;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// The optional hunting dog (a West Siberian Laika from BadZoo). Follows or stays, scents game and points toward it,
/// barks at danger, follows blood trails to wounded animals and fetches small game. No hunger meter to babysit.
/// </summary>
public partial class Dog : Node3D
{
    Node3D _model; AnimationPlayer _anim; string _clip = "";
    float _senseT, _barkT, _yaw; Vector3 _vel; Vector3? _task; string _taskKind; Animal _fetch;
    bool _spawned;
    DogState D => G.State.Dog;

    public override void _Process(double delta)
    {
        if (G.State == null || Player.I == null) return;
        if (!D.Adopted || D.Mode == 2 && !NearHome()) { if (_spawned) Despawn(); return; }
        if (!_spawned) Spawn();
        float dt = (float)delta;
        var P = Player.I; var pos = GlobalPosition; var W = G.World;
        Vector3 goal = pos; float speed = 0;
        if (_task.HasValue)
        {
            goal = _task.Value; speed = 7;
            if (pos.DistanceTo(goal) < 2.5f)
            {
                if (_taskKind == "fetch" && _fetch != null && IsInstanceValid(_fetch)) { _taskKind = "return"; _task = P.GlobalPosition; }
                else if (_taskKind == "return") { if (_fetch != null && IsInstanceValid(_fetch)) { var c = Wildlife.I.Carcass(_fetch.CarcassId); if (c != null) { c.X = pos.X; c.Z = pos.Z; c.Y = W.GroundHeight(pos.X, pos.Z); } _fetch.GlobalPosition = new Vector3(pos.X, W.GroundHeight(pos.X, pos.Z), pos.Z); } GameWorld.I.Notify($"{D.Name} drops the bird at your feet.", false); _fetch = null; _task = null; }
                else { Bark(); _task = null; }
            }
            if (_taskKind == "fetch" && _fetch != null && IsInstanceValid(_fetch)) _task = _fetch.GlobalPosition;
            if (_taskKind == "return") { _task = P.GlobalPosition; if (_fetch != null && IsInstanceValid(_fetch)) _fetch.GlobalPosition = pos + new Vector3(0, 0.3f, 0); }
        }
        else if (D.Mode == 0)
        {
            float d = pos.DistanceTo(P.GlobalPosition);
            if (d > 90) { GlobalPosition = P.GlobalPosition - P.Facing * 3; return; }
            if (d > 4.5f) { goal = P.GlobalPosition - P.Facing * 2.5f + P.Facing.Cross(Vector3.Up) * 1.5f; speed = d > 15 ? 7f : P.Speed > 2 ? 4.5f : 1.8f; }
        }
        var to = goal - pos; to.Y = 0;
        var dir = to.Length() > 0.5f ? to.Normalized() : Vector3.Zero;
        _vel = _vel.Lerp(dir * speed, M.Clamp01(dt * 5));
        var np = pos + _vel * dt; np.Y = M.Lerp(pos.Y, W.GroundHeight(np.X, np.Z), M.Clamp01(dt * 12));
        if (W.WaterDepth(np.X, np.Z) > 1f && !(GameWorld.I.Water.Frozen)) np = pos;
        GlobalPosition = np;
        if (_vel.Length() > 0.2f) _yaw = _yaw + M.WrapAngle(MathF.Atan2(_vel.X, _vel.Z) - _yaw) * M.Clamp01(dt * 6);
        Rotation = new Vector3(0, _yaw, 0);
        float sp = _vel.Length();
        Play(sp > 4 ? "Gallop" : sp > 2 ? "Trot" : sp > 0.2f ? "Walk" : D.Mode == 1 ? "Sit" : "Idle", sp);
        _senseT -= dt; _barkT -= dt;
        if (_senseT <= 0) { _senseT = 4; Sense(); }
        // fetch freshly killed small game
        if (_task == null && D.Mode == 0)
            foreach (var a in Wildlife.I.Animals)
                if (!a.Alive && a.Def.Class == 1 && a.CarcassId != null && a.GlobalPosition.DistanceTo(P.GlobalPosition) is > 6 and < 90 && Wildlife.I.Carcass(a.CarcassId)?.MeatLeft > 0 && !(a.GetMeta("fetched", false).AsBool()))
                { a.SetMeta("fetched", true); _fetch = a; _taskKind = "fetch"; _task = a.GlobalPosition; break; }
    }

    void Sense()
    {
        var P = Player.I; var pos = GlobalPosition;
        // danger first
        if (People.I.HostileNear(pos, 90) || Wildlife.I.Animals.Any(a => a.Alive && a.Def.Role == "predator" && a.GlobalPosition.DistanceTo(pos) < 70))
        {
            if (_barkT <= 0) { Bark(); _barkT = 12; GameWorld.I.Notify($"{D.Name} growls — something dangerous nearby.", true); }
            return;
        }
        if (D.Mode != 0) return;
        // scent game downwind
        var a = Wildlife.I.Animals.Where(x => x.Alive && !x.Def.Fly && x.State != AState.Flee && x.GlobalPosition.DistanceTo(pos) < 160 + Skills.Level("tracking") * 10).OrderBy(x => x.GlobalPosition.DistanceTo(pos)).FirstOrDefault();
        if (a != null && _barkT <= 0)
        {
            _barkT = 40;
            var dir = (a.GlobalPosition - P.GlobalPosition).Normalized();
            GameWorld.I.Notify($"{D.Name} freezes and points {Tracks.Compass(dir)} — she's scented {(Skills.Level("tracking") >= 2 ? "a " + a.Def.Name.ToLower() : "something")}.", false);
            Audio.Play3D("dog_whine", pos, -6);
            _yaw = MathF.Atan2(dir.X, dir.Z);
        }
    }
    void Bark() => Audio.Play3D("dog_bark", GlobalPosition + Vector3.Up * 0.5f, 0);

    void Play(string clip, float speed)
    {
        if (_anim == null || !_anim.HasAnimation(clip)) return;
        if (_clip != clip) { _anim.Play(clip, 0.2); _clip = clip; }
        _anim.SpeedScale = speed > 0.2f ? Math.Clamp(speed / (clip == "Gallop" ? 4.2f : clip == "Trot" ? 1.4f : 0.4f), 0.6f, 2f) : 1;
    }

    void Spawn()
    {
        _model = GD.Load<PackedScene>("res://assets/animals/laika.glb").Instantiate<Node3D>();
        AddChild(_model);
        _anim = _model.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
        if (_anim != null) foreach (var n in _anim.GetAnimationList()) _anim.GetAnimation(n).LoopMode = n is "Idle" or "Walk" or "Trot" or "Gallop" or "Sit" or "Sleep" or "Eat" ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        var it = Interactable.Make("npc_dog", D.Name, new Vector3(0.6f, 0.8f, 1f), new Vector3(0, 0.4f, 0)); AddChild(it);
        GlobalPosition = D.X != 0 && D.Mode != 0 ? new Vector3(D.X, D.Y, D.Z) : Player.I.GlobalPosition - Player.I.Facing * 2;
        _spawned = true;
    }
    void Despawn() { _model?.QueueFree(); foreach (var c in GetChildren()) c.QueueFree(); _spawned = false; }
    bool NearHome() { var h = Home.Position(G.State.HomeId ?? ""); return h.HasValue && h.Value.DistanceTo(Player.I.GlobalPosition) < 250; }

    public void Persist() { if (_spawned) { D.X = GlobalPosition.X; D.Y = GlobalPosition.Y; D.Z = GlobalPosition.Z; } }

    public void Command()
    {
        if (!D.Adopted) return;
        if (D.Mode == 2) { D.Mode = 0; GameWorld.I.Notify($"{D.Name} comes along.", false); return; }
        D.Mode = D.Mode == 0 ? 1 : 0;
        if (D.Mode == 1) Persist();
        Audio.Play("whistle", -6);
        GameWorld.I.Notify(D.Mode == 0 ? $"{D.Name}: follow." : $"{D.Name}: stay.", false);
    }
    public void SendHome() { D.Mode = 2; var h = Home.Position(G.State.HomeId); if (h.HasValue) { D.X = h.Value.X; D.Y = h.Value.Y; D.Z = h.Value.Z; } GameWorld.I.Notify($"{D.Name} trots off home. Fetch her from the kennel any time.", false); }

    /// <summary>Follow the blood trail of the nearest wounded animal.</summary>
    public void Track()
    {
        var a = Wildlife.I.Animals.Where(x => x.Bleed > 0 || x.Wounded || !x.Alive && x.CarcassId != null && Wildlife.I.Carcass(x.CarcassId)?.Player == true).OrderBy(x => x.GlobalPosition.DistanceTo(GlobalPosition)).FirstOrDefault();
        if (a == null) { GameWorld.I.Notify($"{D.Name} sniffs around but finds no blood.", false); return; }
        _task = a.GlobalPosition; _taskKind = "track"; GameWorld.I.Notify($"{D.Name} puts her nose down and sets off {Tracks.Compass((a.GlobalPosition - Player.I.GlobalPosition).Normalized())}.", false);
    }

    public static void Adopt(string name)
    {
        var d = G.State.Dog; d.Adopted = true; d.Name = name; d.Mode = 0;
        G.State.Log($"Adopted a Laika puppy. Named her {name}.", "home");
    }
}

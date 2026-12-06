using System;
using System.Collections.Generic;
using System.Text.Json;
using Godot;

namespace NF;

public enum AState { Graze, Wander, Rest, Drink, Alert, Flee, Investigate, Charge, Hunt, Feed, Dead, Fly, Swim }

/// <summary>
/// One animal. Lightweight: no physics body, walks on the terrain height function, steers around water and cliffs.
/// Senses the player (and NPCs) by hearing, sight and smell (with the wind), lives in groups, keeps a daily rhythm,
/// flees, defends itself, hunts, bleeds and dies. Leaves tracks while the player is near.
/// </summary>
public partial class Animal : Node3D, IShootable
{
    public AnimalDef Def; public int Group; public Animal Leader; public bool Legendary; public string LegendName;
    public float Weight, Hp, MaxHp, Bleed; public AState State = AState.Graze; public float StateT;
    public Vector3 Goal; public Vector3 Threat; public float Alertness; public float Speed;
    public bool Male; public float TrophyScore;
    public Animal Prey; public float AttackCd;
    Node3D _model; AnimationPlayer _anim; string _clip = "";
    Dictionary<string, float> _clipSpeed;
    float _senseT, _trackT, _soundT, _snapT = 3, _yaw, _height, _length;
    public Vector3 Vel;
    Rng _r;
    static readonly Dictionary<string, PackedScene> _scenes = new();
    static readonly Dictionary<string, Dictionary<string, float>> _speeds = new();
    public string CarcassId;

    // ---- wounds (worst one so far decides how the animal behaves; see TakeHit)
    public enum Wound { None, Leg, Muscle, Gut, Neck, Vital }
    public Wound WoundKind { get; private set; }
    public bool Wounded => Alive && WoundKind != Wound.None;
    float _deathRun;            // heart/lung or neck: seconds of flat-out running left before it drops
    bool _bedded;               // a gut- or leg-shot animal lying up in cover; it holds until pushed
    Vector3 _woundAt;           // where it was hit (it beds down some way from here)
    float _bedAfter;            // how far it runs before lying down
    float _woundT;              // seconds since the worst wound
    object _lastShooter;        // credited if it dies later from the wound
    float _jolt, _joltV, _kick; // procedural reaction on the model: hop and nose-down kick (springs)
    float _gait;                // stride phase for the limp

    public Vector3 Center => GlobalPosition + new Vector3(0, _height * 0.6f, 0);
    public float Radius => MathF.Max(_length, _height) * 0.8f + 0.3f;
    public bool Alive => State != AState.Dead;
    public bool Bird => Def.Fly;
    public float Height => _height;
    public float Length => _length;
    public bool Bedded => _bedded;
    public bool DeathRunning => _deathRun > 0;

    public static Animal Spawn(AnimalDef def, Vector3 pos, uint seed, bool legendary = false)
    {
        var a = new Animal { Def = def, Name = def.Id, _r = new Rng(seed) };
        a.Legendary = legendary;
        float t = a._r.F();
        a.Male = a._r.Chance(0.5f);
        a.Weight = M.Lerp(def.WMin, def.WMax, MathF.Pow(t, 1.4f)) * (legendary ? 1.35f : 1f) * (a.Male ? 1f : 0.85f);
        float scale = MathF.Pow(a.Weight / ((def.WMin + def.WMax) * 0.5f), 1f / 3f) * (legendary ? 1.1f : 1f);
        a.MaxHp = a.Hp = def.Hp * MathF.Pow(a.Weight / ((def.WMin + def.WMax) * 0.5f), 0.6f);
        string path = $"res://assets/animals/{def.Model}.glb";
        if (!_scenes.TryGetValue(path, out var ps)) _scenes[path] = ps = GD.Load<PackedScene>(path);
        a._model = ps.Instantiate<Node3D>();
        a._model.Scale = Vector3.One * scale;
        a.AddChild(a._model);
        a._anim = a._model.GetNodeOrNull<AnimationPlayer>("AnimationPlayer");
        if (a._anim != null)
            foreach (var n in a._anim.GetAnimationList())
            {
                var an = a._anim.GetAnimation(n);
                an.LoopMode = n is "Idle" or "Walk" or "Trot" or "Gallop" or "Eat" or "Sit" or "Sleep" or "Fly" or "Glide" or "Run" or "Hop" or "Swim" ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            }
        a._clipSpeed = ClipSpeeds(def.Model);
        // size from the mesh
        var aabb = new Aabb();
        bool first = true;
        foreach (var mi in a._model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var m = (MeshInstance3D)mi; var bb = m.GetAabb();
            if (first) { aabb = bb; first = false; } else aabb = aabb.Merge(bb);
        }
        a._height = MathF.Max(0.2f, aabb.Size.Y * scale); a._length = MathF.Max(0.2f, aabb.Size.Z * scale);
        // trophy score (antlers/size)
        a.TrophyScore = MathF.Round((a.Weight / def.WMax) * 100f * (0.8f + a._r.F() * 0.4f) * (legendary ? 1.4f : 1f), 1);
        a.Position = pos;
        a._yaw = a._r.Range(0, MathF.Tau);
        return a;
    }

    static Dictionary<string, float> ClipSpeeds(string model)
    {
        if (_speeds.TryGetValue(model, out var d)) return d;
        d = new();
        try
        {
            using var f = FileAccess.Open($"res://assets/animals/{model}.glb", FileAccess.ModeFlags.Read);
            if (f != null)
            {
                f.Seek(12); uint len = f.Get32(); f.Seek(20);
                var json = System.Text.Encoding.UTF8.GetString(f.GetBuffer(len));
                using var doc = JsonDocument.Parse(json);
                foreach (var an in doc.RootElement.GetProperty("animations").EnumerateArray())
                {
                    float sp = 0;
                    if (an.TryGetProperty("extras", out var ex) && ex.TryGetProperty("speed", out var s)) sp = s.GetSingle();
                    d[an.GetProperty("name").GetString()] = sp;
                }
            }
        }
        catch (Exception e) { GD.PushWarning($"[Animal] clip speeds {model}: {e.Message}"); }
        _speeds[model] = d;
        return d;
    }

    public override void _Ready() { Ballistics.I?.Targets.Add(this); Rotation = new Vector3(0, _yaw, 0); }
    public override void _ExitTree() { Ballistics.I?.Targets.Remove(this); }

    void Play(string clip, float speed = 0)
    {
        if (_anim == null) return;
        if (!_anim.HasAnimation(clip))
        {
            clip = clip switch { "Trot" => _anim.HasAnimation("Run") ? "Run" : "Walk", "Gallop" => _anim.HasAnimation("Run") ? "Run" : "Walk", "Run" => "Gallop", "Fly" => "Run", "Swim" => "Walk", _ => "Idle" };
            if (!_anim.HasAnimation(clip)) return;
        }
        if (_clip != clip) { _anim.Play(clip, 0.25); _clip = clip; }
        float cs = _clipSpeed.GetValueOrDefault(clip, 0) * _model.Scale.X;
        _anim.SpeedScale = cs > 0.01f && speed > 0 ? Math.Clamp(speed / cs, 0.5f, 2.4f) : 1f;
    }

    // ------------------------------------------------------------------ brain
    public void Think(float dt, Wildlife w)
    {
        if (State == AState.Dead) return;
        if (Prey != null && !IsInstanceValid(Prey)) Prey = null;
        if (Leader != null && !IsInstanceValid(Leader)) Leader = null;
        StateT -= dt; AttackCd -= dt;
        var P = Player.I; var W = G.World;
        var pos = GlobalPosition;
        float dist = P != null ? pos.DistanceTo(P.GlobalPosition) : 9999;
        // a heart/lung or neck hit: it runs flat out for a few seconds, then drops
        if (_deathRun > 0)
        {
            _deathRun -= dt;
            if (State != AState.Flee) { State = AState.Flee; StateT = 5; }
            if (_deathRun <= 0) { Die(w, _lastShooter); return; }
        }
        // bleeding out: harder while running; a leg or shoulder wound slowly clots
        if (Bleed > 0)
        {
            _woundT += dt;
            bool moving = Speed > Def.Walk * 1.2f;
            Hp -= Bleed * dt * 3f * (moving ? 1.5f : 1f);
            if (WoundKind is Wound.Leg or Wound.Muscle && !moving) Bleed = MathF.Max(0, Bleed - dt * (WoundKind == Wound.Leg ? 0.012f : 0.006f));
            _trackT -= dt;
            if (_trackT <= 0 && dist < 300 && (moving || _woundT < 3))
            {
                // the trail says what kind of hit it was (Tracks.Describe): frothy bright for lungs, dark for the gut,
                // sparse drops for a leg; heavier and closer together the worse it bleeds
                var (gap, size, sub) = WoundKind switch
                {
                    Wound.Vital => (0.35f, 0.5f, Tracks.BloodBright),
                    Wound.Neck => (0.4f, 0.55f, Tracks.BloodBright),
                    Wound.Gut => (1.7f, 0.24f, Tracks.BloodDark),
                    Wound.Leg => (1.1f, 0.16f, Tracks.BloodDrops),
                    _ => (0.8f, 0.3f, Tracks.BloodPlain),
                };
                _trackT = gap / MathF.Max(0.4f, MathF.Min(1.5f, Bleed * 1.5f));
                Tracks.I?.Add(pos, TrackKind.Blood, Vel, MathF.Min(0.6f, size * (0.7f + Bleed * 0.4f)), Def.Id, moving, 0, sub);
            }
            if (Hp <= 0) { Die(w, _lastShooter); return; }
        }
        // a wounded animal lying up holds tight until you come too close, then crashes off again (bleeding harder);
        // the patient hunter waits, and finds it dead in its bed
        if (_bedded)
        {
            float push = P != null && P.Crouching ? 24f : 42f;
            if (dist < push)
            {
                _bedded = false;
                Tracks.I?.Add(pos, TrackKind.Bed, Vel, MathF.Max(0.5f, _length * 0.8f), Def.Id, false, 0, Tracks.BloodPlain);
                Bleed *= 1.35f;
                _bedAfter = _r.Range(120, 220); _woundAt = pos;
                Flee(P.GlobalPosition, w);
                StateT = 30;
            }
            Move(dt, W, P, dist);
            return;
        }
        _senseT -= dt;
        if (_senseT <= 0) { _senseT = 0.3f; Sense(w, P, dist); }
        Alertness = MathF.Max(0, Alertness - dt * 0.05f);
        float hour = G.State.HourF;
        bool active = IsActiveHour(hour);
        switch (State)
        {
            case AState.Feed when Feeding != null:
                if (GlobalPosition.DistanceTo(new Vector3(Feeding.X, Feeding.Y, Feeding.Z)) < 3.5f) Feeding.MeatLeft = MathF.Max(0, Feeding.MeatLeft - dt * Def.Class * 0.004f);
                if (StateT <= 0 || Feeding.MeatLeft <= 0.5f) { Feeding = null; PickIdle(active, w); }
                break;
            case AState.Graze: case AState.Wander: case AState.Rest: case AState.Drink: case AState.Feed:
                if (Leader != null && Leader.Alive && Leader.State == AState.Flee) { Flee(Leader.Threat, w); break; }
                if (StateT <= 0) PickIdle(active, w);
                break;
            case AState.Alert:
                if (StateT <= 0) { if (Alertness > 0.7f) Flee(Threat, w); else PickIdle(active, w); }
                break;
            case AState.Flee:
                if (Wounded && WoundKind is Wound.Gut or Wound.Leg or Wound.Muscle && Bleed > 0.05f && _deathRun <= 0 && (pos.DistanceTo(_woundAt) > _bedAfter || StateT <= 0) && !Bird)
                { State = AState.Rest; StateT = 1e9f; _bedded = true; Vel = Vector3.Zero; break; }
                if (StateT <= 0 || pos.DistanceTo(Threat) > 260) { State = AState.Alert; StateT = 4; Alertness = 0.6f; }
                break;
            case AState.Investigate:
                if (StateT <= 0 || pos.DistanceTo(Goal) < 4) { State = AState.Alert; StateT = 5; }
                break;
            case AState.Charge:
                if (P == null || P.Dead || StateT <= 0) { Flee(pos + (pos - (P?.GlobalPosition ?? pos)), w); break; }
                Goal = P.GlobalPosition;
                if (dist < 2.2f + _length * 0.5f && AttackCd <= 0)
                {
                    AttackCd = 1.5f; Play("Attack");
                    float dmg = Def.Attack * (G.State.DiffAnimals switch { 0 => 0.55f, 2 => 1.4f, _ => 1f }) * (Legendary ? 1.3f : 1);
                    P.Damage(dmg * (1f - Inv.Armor() * 0.5f), Def.Name);
                    if (dmg > 15) G.State.P.Bleeding = MathF.Min(1, G.State.P.Bleeding + 0.25f);
                    Audio.Play3D(Def.Id == "bear" ? "call_bear" : Def.Id == "wolf" ? "call_wolf_growl" : "animal_hit", pos, 0);
                    // after a mauling most animals break off
                    if (Def.Temper != "aggressive" || _r.Chance(0.35f)) { Flee(P.GlobalPosition, w); StateT = 12; }
                }
                break;
            case AState.Hunt:
                if (Prey == null || !Prey.Alive || StateT <= 0) { if (Prey != null && !Prey.Alive && IsInstanceValid(Prey)) { State = AState.Feed; StateT = 120; Goal = Prey.GlobalPosition; } else PickIdle(active, w); Prey = null; break; }
                Goal = Prey.GlobalPosition;
                if (pos.DistanceTo(Goal) < 2.5f && AttackCd <= 0) { AttackCd = 1.2f; Play("Attack"); Prey.Hp -= Def.Attack * 2.2f; Prey.Bleed = MathF.Max(Prey.Bleed, 0.5f); if (Prey.Hp <= 0) Prey.Die(w, this); }
                break;
            case AState.Fly:
                if (StateT <= 0) { w.Remove(this); return; }
                break;
        }
        Move(dt, W, P, dist);
    }

    public static bool Rut => GameWorld.I != null && GameWorld.I.Sky.YearF is > 1.1f and < 1.75f;
    public bool Rutting => Rut && Male && Def.Id is "reddeer" or "moose" or "reindeer" or "roedeer";
    public static bool HungryBears => GameWorld.I != null && GameWorld.I.Sky.YearF is > 3.0f and < 3.45f or > 1.0f and < 1.9f;
    public CarcassState Feeding;

    bool IsActiveHour(float h) => Def.Active switch
    {
        "day" => h > 6 && h < 20,
        "night" => h < 6 || h > 19,
        "dusk_night" => h < 7 || h > 17,
        _ => h is > 4 and < 10 or > 16 and < 22, // dawn_dusk
    };

    void PickIdle(bool active, Wildlife w)
    {
        var W = G.World; var p = GlobalPosition;
        if (Leader != null && Leader.Alive)
        {
            // follow the leader loosely
            State = Leader.State is AState.Rest ? AState.Rest : _r.Chance(0.5f) ? AState.Graze : AState.Wander;
            Goal = Leader.GlobalPosition + new Vector3(_r.Range(-9, 9), 0, _r.Range(-9, 9));
            StateT = _r.Range(4, 10);
            return;
        }
        float roll = _r.F();
        if (Bird && Def.Swim && W.WaterLevel(p.X, p.Z) > WorldMap.NoWater + 1) { State = AState.Swim; Goal = p + new Vector3(_r.Range(-15, 15), 0, _r.Range(-15, 15)); StateT = _r.Range(6, 15); return; }
        if (!active && roll < 0.55f) { State = AState.Rest; StateT = _r.Range(30, 90); if (_r.Chance(0.4f)) Tracks.I?.Add(p, TrackKind.Bed, Vel, MathF.Max(0.5f, _length * 0.8f), Def.Id); return; }
        if (roll < 0.12f && !Bird)
        {
            // head for water
            var wp = w.NearestWater(p, 220);
            if (wp.HasValue) { State = AState.Drink; Goal = wp.Value; StateT = 60; return; }
        }
        if (roll < 0.55f) { State = AState.Graze; StateT = _r.Range(6, 20); if (_r.Chance(0.25f)) Tracks.I?.Add(p, TrackKind.Feeding, Vel, 0.8f, Def.Id); if (_r.Chance(0.08f)) Tracks.I?.Add(p, TrackKind.Droppings, Vel, 0.35f, Def.Id); }
        else
        {
            State = AState.Wander; StateT = _r.Range(10, 30);
            // wander within home range, nudged by habitat
            var h = w.HomeOf(this);
            Goal = h + new Vector3(_r.Range(-140, 140), 0, _r.Range(-140, 140));
        }
        // predators look for prey
        if ((Def.Role == "predator" || Def.Id == "fox") && active && _r.Chance(0.35f))
        {
            var prey = w.FindPrey(this, 180);
            if (prey != null) { Prey = prey; State = AState.Hunt; StateT = 40; }
        }
        // the occasional call
        if (_r.Chance(Def.Id is "wolf" ? (active ? 0.12f : 0.05f) : Rutting ? 0.35f : 0.06f) && Player.I != null && GlobalPosition.DistanceTo(Player.I.GlobalPosition) < 900) Call();
    }

    public void Call()
    {
        string id = Def.Id switch { "wolf" => "call_wolf_howl", "moose" => "call_moose", "reddeer" => "call_reddeer", "roedeer" => "call_roedeer", "reindeer" => "call_reindeer", "boar" => "call_boar", "bear" => "call_bear", "fox" => "call_fox", "lynx" => "call_lynx", "beaver" => "call_beaver_slap", "duck" => "call_duck", "goose" => "call_goose", "grouse" => "call_grouse", "capercaillie" => "call_capercaillie", _ => null };
        if (id != null) Audio.Play3D(id, GlobalPosition + Vector3.Up, Legendary ? 3 : 0, Legendary ? 0.85f : 1f, 900);
        if (Def.Id == "wolf") Wildlife.I?.WolfChorus(GlobalPosition);
    }

    void Sense(Wildlife w, Player P, float dist)
    {
        if (P == null || P.Dead) return;
        if (State is AState.Charge or AState.Fly) return;
        var pp = P.GlobalPosition; var me = GlobalPosition;
        float aggro = G.State.DiffAnimals switch { 0 => 0.5f, 2 => 1.5f, _ => 1f };
        float stim = 0;
        // hearing
        float hear = P.NoiseRadius * (Def.Hear / 140f);
        if (dist < hear) stim += 0.35f * (1 - dist / hear) + 0.15f;
        // sight (forest blocks, darkness reduces)
        float cover = Foliage.ForestDensity(G.World, (pp.X + me.X) / 2, (pp.Z + me.Z) / 2);
        float see = Def.Sight * P.Visibility * (1f - cover * 0.55f);
        if (dist < see) stim += 0.4f * (1 - dist / see) + 0.1f;
        // smell: player upwind of the animal
        var sky = GameWorld.I?.Sky;
        if (sky != null && G.State.Minutes > P.ScentUntil)
        {
            var wind = new Vector3(sky.WindDir.X, 0, sky.WindDir.Y);
            var toMe = (me - pp); toMe.Y = 0; float dl = toMe.Length();
            if (dl > 0.1f && toMe.Dot(wind) / dl > 0.8f && dist < Def.Smell * (0.6f + sky.Now.Wind * 0.6f)) stim += 0.8f;
        }
        else if (dist < Def.Smell * 0.15f) stim += 0.3f;
        if (stim <= 0) return;
        if (Rutting) stim *= 0.65f;
        if (Def.Id == "bear" && Feeding != null) stim *= 1.5f;
        Alertness = MathF.Min(1, Alertness + stim);
        Threat = pp;
        // reactions by temperament
        bool wounded = Hp < MaxHp * 0.6f;
        if (Def.Id == "bear" && (HungryBears || Feeding != null)) aggro *= Feeding != null ? 2.2f : 1.4f;
        if (Def.Temper == "aggressive" && Def.Id == "bear" && (dist < 28 * aggro && (wounded || Alertness > 0.9f) || dist < 10) && _r.Chance(0.6f * aggro)) { Charge(); return; }
        if (Def.Temper == "aggressive" && Def.Id == "wolf" && w.PackSize(this) >= 3 && G.State.HourF is > 21 or < 5 && Climate.SeasonOf(GameWorld.I.Sky.YearF) == Season.Winter && _r.Chance(0.25f * aggro)) { Charge(); return; }
        if (Def.Id == "wolf" && wounded && dist < 12 && _r.Chance(0.5f * aggro)) { Charge(); return; }
        if (Def.Temper == "defensive" && (wounded && dist < 22 || dist < 9) && _r.Chance(0.45f * aggro)) { Charge(); return; }
        if (Def.Id == "moose" && Male && Climate.SeasonOf(GameWorld.I.Sky.YearF) == Season.Autumn && dist < 18 && _r.Chance(0.3f * aggro)) { Charge(); return; }
        if (Alertness > 0.75f || dist < 14) Flee(pp, w);
        else if (State != AState.Flee && State != AState.Alert) { State = AState.Alert; StateT = _r.Range(3, 8); if (_r.Chance(0.3f)) Call(); }
    }

    void Charge()
    {
        State = AState.Charge; StateT = 14;
        if (Def.Id == "bear") Audio.Play3D("call_bear", GlobalPosition, 3);
        else if (Def.Id == "wolf") Audio.Play3D("call_wolf_growl", GlobalPosition, 2);
        else if (Def.Id == "boar") Audio.Play3D("call_boar", GlobalPosition, 2);
        else if (Def.Id == "moose") Audio.Play3D("call_moose", GlobalPosition, 2);
        GameWorld.I?.Notify(Def.Name + " charges!", true);
    }

    public void Flee(Vector3 from, Wildlife w)
    {
        if (State == AState.Dead || State == AState.Charge && Def.Temper == "aggressive" && Hp > MaxHp * 0.4f) return;
        Threat = from; Feeding = null; _bedded = false;
        if (Bird && !Def.Swim || Bird && _r.Chance(0.8f)) { State = AState.Fly; StateT = 9; Audio.Play3D("wingflap", GlobalPosition, 0); var d = (GlobalPosition - from); d.Y = 0; Goal = GlobalPosition + d.Normalized() * 400 + new Vector3(0, 60, 0); return; }
        if (State != AState.Flee && _r.Chance(0.4f)) Call();
        State = AState.Flee; StateT = _r.Range(12, 25);
        var away = GlobalPosition - from; away.Y = 0;
        if (away.LengthSquared() < 0.01f) away = Vector3.Forward;
        away = away.Normalized().Rotated(Vector3.Up, _r.Range(-0.5f, 0.5f));
        Goal = GlobalPosition + away * 300;
        // tell the group
        w.AlarmGroup(this, from);
    }

    public void Lure(Vector3 to)
    {
        if (State is AState.Flee or AState.Charge or AState.Dead or AState.Fly) return;
        if (Rutting) Alertness *= 0.5f;
        State = AState.Investigate; Goal = to + new Vector3(_r.Range(-25, 25), 0, _r.Range(-25, 25)); StateT = 70;
        if (_r.Chance(0.6f)) Call();
    }

    void Move(float dt, WorldMap W, Player P, float dist)
    {
        var pos = GlobalPosition;
        float speed = State switch
        {
            AState.Flee => Def.Run * (_deathRun > 0 ? 1.1f : WoundKind switch { Wound.Gut => 0.55f, Wound.Leg => 0.62f, Wound.Muscle => 0.8f, _ => Bleed > 0 ? 0.75f : 1f }),
            AState.Charge => Def.Run * 0.95f,
            AState.Hunt => Def.Run * 0.9f,
            AState.Wander or AState.Drink or AState.Investigate => Def.Walk,
            AState.Swim => Def.Walk * 0.5f,
            AState.Fly => Def.Run,
            _ => 0f,
        };
        if (State == AState.Graze && _r.Chance(0.01f)) Goal = pos + new Vector3(_r.Range(-4, 4), 0, _r.Range(-4, 4));
        if (State == AState.Graze) speed = pos.DistanceTo(Goal) > 1 ? Def.Walk * 0.5f : 0;
        if (State == AState.Feed) speed = pos.DistanceTo(Goal) > 2 ? Def.Walk : 0;
        var to = Goal - pos; to.Y = 0;
        float d = to.Length();
        if (State == AState.Fly)
        {
            var dir3 = (Goal - pos).Normalized();
            GlobalPosition = pos + dir3 * speed * dt;
            Play("Fly", speed);
            Rotation = new Vector3(0, MathF.Atan2(dir3.X, dir3.Z), 0);
            return;
        }
        Vector3 dir = d > 0.5f ? to / d : Vector3.Zero;
        // steering: avoid water (non-swimmers), cliffs and the world edge
        if (dir != Vector3.Zero && speed > 0)
        {
            var ahead = pos + dir * 6;
            bool bad = !Def.Swim && W.WaterDepth(ahead.X, ahead.Z) > 0.6f && !(GameWorld.I?.Water?.Frozen ?? false)
                       || MathF.Abs(W.GroundHeight(ahead.X, ahead.Z) - W.GroundHeight(pos.X, pos.Z)) > 4.5f
                       || !W.InBounds(ahead.X, ahead.Z, 400);
            if (bad)
            {
                for (int k = 1; k <= 6; k++)
                {
                    float ang = (k % 2 == 0 ? 1 : -1) * k * 0.45f;
                    var nd = dir.Rotated(Vector3.Up, ang); var a2 = pos + nd * 6;
                    if (!((!Def.Swim && W.WaterDepth(a2.X, a2.Z) > 0.6f) || MathF.Abs(W.GroundHeight(a2.X, a2.Z) - W.GroundHeight(pos.X, pos.Z)) > 4.5f || !W.InBounds(a2.X, a2.Z, 400))) { dir = nd; break; }
                    if (k == 6) { dir = -dir; Goal = pos - to; }
                }
            }
        }
        var target = dir * speed;
        Vel = Vel.Lerp(target, M.Clamp01(dt * (State == AState.Flee || State == AState.Charge ? 4f : 2f)));
        Speed = Vel.Length();
        var np = pos + Vel * dt;
        float gy = W.GroundHeight(np.X, np.Z);
        float wl = W.WaterLevel(np.X, np.Z);
        if (wl > gy && !(GameWorld.I?.Water?.Frozen ?? false) && Def.Swim) gy = MathF.Max(gy, wl - (Bird ? 0.05f : _height * 0.6f));
        np.Y = M.Lerp(pos.Y, gy, M.Clamp01(dt * 12));
        GlobalPosition = np;
        if (Speed > 0.15f)
        {
            float targetYaw = MathF.Atan2(Vel.X, Vel.Z);
            _yaw = LerpAngle(_yaw, targetYaw, M.Clamp01(dt * 5));
        }
        else if (State is AState.Alert or AState.Investigate && P != null)
        {
            var tp = Threat - pos; _yaw = LerpAngle(_yaw, MathF.Atan2(tp.X, tp.Z), M.Clamp01(dt * 3));
        }
        Rotation = new Vector3(0, _yaw, 0);
        ReactPose(dt);
        // animation
        string clip = Speed < 0.12f ? State switch { AState.Graze or AState.Drink or AState.Feed => "Eat", AState.Rest => (_r.Chance(0.5f) ? "Sleep" : "Sit"), _ => "Idle" }
            : Speed > Def.Run * 0.55f ? "Gallop" : Speed > Def.Walk * 1.6f ? "Trot" : "Walk";
        if (State == AState.Rest && _clip is "Sleep" or "Sit") clip = _clip;
        if (Bird && Speed > 0.12f) clip = Speed > Def.Walk * 2 ? "Run" : "Walk";
        if (_clip is "Attack" or "Hit" && _anim != null && _anim.IsPlaying() && _anim.CurrentAnimationPosition < _anim.CurrentAnimationLength - 0.1f) { }
        else Play(clip, Speed);
        // tracks
        if (dist < 160 && Speed > 0.3f && !Bird)
        {
            _trackT -= dt * Speed;
            if (_trackT <= 0)
            {
                _trackT = MathF.Max(0.8f, _length * 0.9f);
                Tracks.I?.Add(pos, Def.Track == "paw" ? TrackKind.Paw : TrackKind.Hoof, Vel, Math.Clamp(Def.Class * 0.07f + 0.05f, 0.08f, 0.36f), Def.Id, Speed > Def.Walk * 2);
            }
        }
        // the forest gives them away: twigs snap, brush rustles (you hear them before you see them)
        if (!Bird && Speed > 0.25f && dist is > 15 and < 110 && Def.Class >= 2)
        {
            _snapT -= dt;
            if (_snapT <= 0)
            {
                bool running = Speed > Def.Walk * 2;
                _snapT = running ? _r.Range(0.6f, 1.6f) : _r.Range(4f, 12f) / MathF.Max(0.3f, Def.Class * 0.4f);
                float f = Foliage.ForestDensity(G.World, pos.X, pos.Z);
                if (f > 0.15f || running) Audio.Play3D(running && _r.Chance(0.5f) ? "brush_rustle" : "twig_snap", pos + Vector3.Up * 0.3f, -8 + Def.Class * 2, _r.Range(0.85f, 1.15f), 140);
            }
        }
        // hoofbeats when running nearby
        _soundT -= dt;
        if (Speed > Def.Run * 0.5f && dist < 70 && _soundT <= 0 && !Bird) { _soundT = 0.35f; Audio.Play3D("hoof_run", pos, -10 + Def.Class * 2, 1, 120); }
        if (_anim != null) _anim.Active = dist < 260;
    }

    static float LerpAngle(float a, float b, float t) { float d = M.WrapAngle(b - a); return a + d * t; }

    // ------------------------------------------------------------------ damage
    public float Raycast(Vector3 from, Vector3 dir, float maxD, out HitZone zone)
    {
        var b = GlobalBasis; var p = GlobalPosition;
        float h = _height, l = _length;
        Vector3 L(float x, float y, float z) => p + b * new Vector3(x, y, z);
        float r = MathF.Max(0.08f, MathF.Min(h, l) * 0.22f);
        if (Bird) return Ballistics.RaySpheres(from, dir, maxD, new[] { (L(0, h * 0.5f, 0), MathF.Max(0.12f, h * 0.4f), HitZone.Vitals) }, out zone);
        return Ballistics.RaySpheres(from, dir, maxD, new[]
        {
            (L(0, h * 0.58f, l * 0.2f), r * 0.85f, HitZone.Vitals),
            (L(0, h * 0.6f, l * 0.05f), r * 1.35f, HitZone.Body),
            (L(0, h * 0.62f, -l * 0.25f), r * 1.3f, HitZone.Body),
            (L(0, h * 0.82f, l * 0.42f), r * 0.6f, HitZone.Neck),
            (L(0, h * 0.9f, l * 0.52f), r * 0.55f, HitZone.Head),
            (L(0, h * 0.25f, l * 0.25f), r * 0.6f, HitZone.Leg),
            (L(0, h * 0.25f, -l * 0.3f), r * 0.6f, HitZone.Leg),
        }, out zone);
    }

    public void TakeHit(HitInfo h)
    {
        if (State == AState.Dead) return;
        float mult = h.Zone switch { HitZone.Head => 3f, HitZone.Vitals => 2.4f, HitZone.Neck => 1.7f, HitZone.Leg => 0.45f, _ => 0.8f };
        float dmg = h.Damage * mult;
        if (h.AmmoClass < Def.Class - 1) dmg *= 0.35f;     // too light a calibre: wounds, rarely kills
        if (h.AmmoClass > Def.Class + 2) dmg *= 1.0f;       // overkill damages meat (handled at harvest)
        Hp -= dmg;
        Effects.Blood(h.Point, h.Dir);
        if (_r.Chance(0.5f)) Audio.Play3D("animal_hit", GlobalPosition, -2);
        var w = Wildlife.I;
        _overkill = h.AmmoClass > Def.Class + 2;
        _hitZone = h.Zone;
        _lastShooter = h.Shooter ?? _lastShooter;
        if (Hp <= 0) { Die(w, h.Shooter); return; }
        // what kind of wound: the body sphere splits into shoulder (front) and gut (back) by where the bullet went in
        var local = GlobalBasis.Inverse() * (h.Point - GlobalPosition);
        var wound = h.Zone switch
        {
            HitZone.Vitals => Wound.Vital, HitZone.Neck => Wound.Neck, HitZone.Leg => Wound.Leg, HitZone.Head => Wound.Muscle,
            _ => local.Z < -_length * 0.08f ? Wound.Gut : Wound.Muscle,
        };
        if (Bird) wound = Wound.Muscle;
        bool worse = wound > WoundKind;
        if (worse) { WoundKind = wound; _woundT = 0; }
        _woundAt = GlobalPosition;
        _bedAfter = WoundKind switch { Wound.Gut => _r.Range(70, 150), Wound.Leg => _r.Range(250, 450), _ => _r.Range(150, 280) };
        // bleeding: lethal hits drain fast; a gut wound kills slowly (minutes) but surely; legs and shoulders may clot
        float bleedTo = WoundKind switch
        {
            Wound.Vital or Wound.Neck => 1.5f,
            Wound.Gut => MathF.Max(Hp / (3f * _r.Range(160f, 300f)), 0.05f),   // dead in ~3-5 minutes lying still
            Wound.Leg => 0.15f + dmg / MaxHp * 0.4f,
            _ => 0.1f + dmg / MaxHp * 0.7f,
        };
        Bleed = MathF.Min(1.5f, MathF.Max(Bleed, bleedTo));
        // heart/lungs: a kick and a short flat-out run before it drops; the neck sooner; strong animals go further
        if (wound is Wound.Vital or Wound.Neck && _deathRun <= 0)
            _deathRun = (wound == Wound.Neck ? _r.Range(2f, 5f) : _r.Range(4f, 9f)) * (Def.Class >= 4 ? 1.5f : 1f) * (Legendary ? 1.4f : 1f);
        // the body tells you where you hit it: a mule kick for the heart, a hunch for the gut, a stumble for a leg
        if (wound == Wound.Vital) { _joltV = 2.6f; _kick = 0.35f; Play("Jump"); }
        else if (wound == Wound.Leg) { _joltV = -1.6f; _kick = -0.2f; Play("Hit"); }
        else { _joltV = 1.0f; _kick = 0.2f; Play("Hit"); }
        // the spot where it stood: hair and blood that says what kind of hit it was
        Tracks.I?.Add(GlobalPosition, TrackKind.Blood, h.Dir, 0.45f, Def.Id, false, 0,
            wound is Wound.Vital or Wound.Neck ? Tracks.BloodBright : wound == Wound.Gut ? Tracks.BloodDark : wound == Wound.Leg ? Tracks.BloodDrops : Tracks.BloodPlain);
        _bedded = false;
        if (h.Shooter is Player && (Def.Temper == "aggressive" || Def.Temper == "defensive" && _r.Chance(0.4f)) && GlobalPosition.DistanceTo(Player.I.GlobalPosition) < 45) Charge();
        else Flee(h.Shooter is Node3D n ? n.GlobalPosition : h.Point - h.Dir * 10, w);
    }
    bool _overkill; HitZone _hitZone;

    /// <summary>The body language of a wound, on top of the walk cycle: the hit's hop and kick settle on springs; a
    /// gut-shot animal goes hunched, a leg-shot one bobs and rolls on the bad leg in time with its stride.</summary>
    void ReactPose(float dt)
    {
        if (_model == null) return;
        const float w = 9f;
        _joltV += (-w * w * _jolt - 2 * w * _joltV) * dt; _jolt += _joltV * dt;
        _kick = M.Lerp(_kick, 0, M.Clamp01(dt * 3.5f));
        float hunch = WoundKind == Wound.Gut && Alive ? 0.13f : WoundKind == Wound.Muscle && Bleed > 0.3f ? 0.05f : 0f;
        float y = _jolt * _height * 0.12f, roll = 0;
        if (WoundKind == Wound.Leg && Alive && Speed > 0.2f)
        {
            _gait += dt * Speed / MathF.Max(0.6f, _length * 0.9f) * MathF.Tau;
            float limp = MathF.Max(0, MathF.Sin(_gait));
            y -= limp * _height * 0.05f; roll = limp * 0.07f;
        }
        if (_bedded) y -= _height * 0.25f;   // lying low in its bed
        _model.Position = new Vector3(0, y, 0);
        _model.Rotation = new Vector3(_kick + hunch, 0, roll);
    }

    public void Die(Wildlife w, object killer)
    {
        if (State == AState.Dead) return;
        State = AState.Dead; Vel = Vector3.Zero; Bleed = 0; _deathRun = 0; _bedded = false;
        if (_model != null) { _model.Position = Vector3.Zero; _model.Rotation = Vector3.Zero; }
        if (_anim != null) { _anim.Active = true; Play("Death"); }
        Audio.Play3D("animal_death", GlobalPosition, -4);
        if (Bird && GlobalPosition.Y > G.World.GroundHeight(GlobalPosition.X, GlobalPosition.Z) + 1)
        {
            var t = CreateTween(); var gp = GlobalPosition; float gy = G.World.GroundHeight(gp.X, gp.Z);
            float wl = G.World.WaterLevel(gp.X, gp.Z); gy = MathF.Max(gy, wl);
            t.TweenProperty(this, "global_position", new Vector3(gp.X, gy, gp.Z), 1.2f).SetEase(Tween.EaseType.In);
        }
        w?.OnDeath(this, killer, _hitZone, _overkill);
    }

    /// <summary>Show as a carcass straight away (restored from a save).</summary>
    public void PoseDead()
    {
        State = AState.Dead;
        if (_anim != null && _anim.HasAnimation("Death")) { _anim.Play("Death"); _anim.Seek(_anim.GetAnimation("Death").Length - 0.01f, true); _anim.Pause(); }
    }
}

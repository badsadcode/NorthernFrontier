using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace NF;

public enum NState { Idle, Wander, Travel, Sit, Combat, Flee, Surrender, Dead, Follow, Wounded }

/// <summary>
/// A person: villager, trader, hunter, traveller, militiaman or Jackal. Walks on the ground (or floors near the
/// player), chats, travels the roads, and fights with cover, bursts, reloads, retreats and surrender.
/// </summary>
public partial class Npc : Node3D, IShootable
{
    public string Id, NpcName, Faction, Role, Service; public int Settlement = -1;
    public float Hp = 100, MaxHp = 100; public NState State = NState.Idle; public float StateT;
    public Vector3 Home, Goal; public List<Vector3> Route; int _routeI;
    public IShootable Target; public bool Hostile, Named; public string Bounty; public string Greeting;
    public CharacterRig Rig; public WeaponDef Weapon; Node3D _gun;
    int _ammo; float _fireT, _reloadT, _thinkT, _lookT, _yaw, _speed, _coverT, _burst; Vector3 _cover; bool _hasCover;
    public Interactable Talk; Rng _r;
    public bool Alive => State != NState.Dead;
    public Vector3 Center => GlobalPosition + new Vector3(0, State == NState.Sit ? 0.6f : 1.0f, 0);
    public float Radius => 1.1f;
    public float Accuracy = 1f;
    public string Contract; // contract id this npc belongs to
    public Vector3 Vel;

    public static Npc Create(string id, string faction, string role, string body, string weapon, uint seed)
    {
        var n = new Npc { Id = id, Faction = faction, Role = role, Name = id, _r = new Rng(seed) };
        n.NpcName = Factions.Name(n._r, faction == "jackals");
        n.Rig = CharacterRig.Create(body);
        n.AddChild(n.Rig);
        if (weapon != null && Db.Weapons.TryGetValue(weapon, out var w)) { n.Weapon = w; n._ammo = w.Mag; n._gun = WeaponModels.Make(weapon); n.Rig.Hold(n._gun, w.Model, w.Kind); }
        n.Hostile = Factions.HostileToPlayer(faction);
        n.Talk = Interactable.Make("npc", "Talk to " + n.NpcName, new Vector3(0.7f, 1.8f, 0.7f), new Vector3(0, 0.9f, 0));
        n.Talk.Data["id"] = id;
        n.AddChild(n.Talk);
        n.Accuracy = G.State.DiffHostiles switch { 0 => 0.6f, 2 => 1.35f, _ => 1f };
        return n;
    }

    public override void _Ready() { Ballistics.I?.Targets.Add(this); _yaw = Rotation.Y; }
    public override void _ExitTree() { Ballistics.I?.Targets.Remove(this); }

    public void Think(float dt, People pm)
    {
        if (State == NState.Dead) return;
        StateT -= dt; _thinkT -= dt; _fireT -= dt; _coverT -= dt;
        var P = Player.I;
        float dist = P != null ? GlobalPosition.DistanceTo(P.GlobalPosition) : 9999;
        Rig.SetActive(dist < 140);
        Rig.Visible = dist < 600;
        if (_thinkT <= 0) { _thinkT = 0.35f; Perceive(pm, P, dist); }
        if (_reloadT > 0) { _reloadT -= dt; if (_reloadT <= 0) _ammo = Weapon?.Mag ?? 0; }
        switch (State)
        {
            case NState.Idle:
                if (StateT <= 0) Idle(pm);
                Goal = GlobalPosition;
                break;
            case NState.Wander:
                if (StateT <= 0 || GlobalPosition.DistanceTo(Goal) < 1.2f) { State = NState.Idle; StateT = _r.Range(4, 12); }
                break;
            case NState.Travel:
                if (Route != null && _routeI < Route.Count)
                {
                    Goal = Route[_routeI];
                    if (new Vector2(GlobalPosition.X - Goal.X, GlobalPosition.Z - Goal.Z).Length() < 3) _routeI++;
                }
                else { pm.Arrived(this); }
                break;
            case NState.Sit: if (StateT <= 0) { State = NState.Idle; StateT = 3; } break;
            case NState.Combat: Combat(dt, pm); break;
            case NState.Flee:
                if (StateT <= 0) { State = NState.Idle; StateT = 10; Target = null; }
                break;
            case NState.Follow:
                if (P != null && dist > 4) Goal = P.GlobalPosition - P.Facing * 2.5f; else Goal = GlobalPosition;
                break;
            case NState.Surrender: case NState.Wounded: Goal = GlobalPosition; break;
        }
        Move(dt, dist);
    }

    void Idle(People pm)
    {
        if (Role is "trader" or "guard") { StateT = _r.Range(6, 15); return; }
        float roll = _r.F();
        if (roll < 0.45f) { State = NState.Wander; Goal = Home + new Vector3(_r.Range(-10, 10), 0, _r.Range(-10, 10)); StateT = 25; }
        else if (roll < 0.6f && Role != "bandit") { State = NState.Sit; StateT = _r.Range(15, 40); }
        else StateT = _r.Range(5, 14);
    }

    void Perceive(People pm, Player P, float dist)
    {
        if (State is NState.Surrender or NState.Wounded or NState.Dead) return;
        // friendly people raise a hand when you come close
        if (!Hostile && P != null && dist < 8 && State is NState.Idle && _lookT <= 0) { _lookT = 20; if (_r.Chance(0.3f)) Rig.Restart("Wave"); }
        _lookT -= 0.35f;
        if (Weapon == null && State != NState.Flee)
        {
            // unarmed: run from fights
            if (pm.Danger(GlobalPosition) > 0.5f && Role != "trader") { State = NState.Flee; StateT = 20; var away = GlobalPosition - (P?.GlobalPosition ?? GlobalPosition); Goal = GlobalPosition + away.Normalized() * 60; }
            return;
        }
        if (Target is GodotObject tg && !IsInstanceValid(tg)) Target = null;
        if (State == NState.Combat && Target != null && Target.Alive) return;
        // pick a target: hostile to player, or enemies of my faction nearby
        IShootable best = null; float bd = 1e9f;
        if (Hostile && P != null && !P.Dead && !P.InVehicle)
        {
            float sight = 70 * P.Visibility * (Role == "merc" ? 1.3f : 1f);
            if (dist < sight || dist < P.NoiseRadius * 1.5f || dist < 12) { best = P; bd = dist; }
        }
        foreach (var o in pm.Npcs)
        {
            if (o == this || !o.Alive || !Enemies(Faction, o.Faction)) continue;
            float d = o.GlobalPosition.DistanceTo(GlobalPosition);
            if (d < 75 && d < bd) { bd = d; best = o; }
        }
        // predators threatening us
        if (best == null && Weapon != null)
            foreach (var a in Wildlife.I.Animals)
                if (a.Alive && a.State == AState.Charge && a.GlobalPosition.DistanceTo(GlobalPosition) < 40) { best = a; break; }
        if (best != null) { Target = best; State = NState.Combat; StateT = 60; if (best == P && Hostile) pm.Alert(this); }
    }

    public static bool Enemies(string a, string b) => a != b && (a == "jackals" || b == "jackals") && !(a == "mercs" && b == "jackals" || a == "jackals" && b == "mercs");

    public void Provoke(IShootable by)
    {
        if (State is NState.Dead) return;
        if (by is Player && !Hostile)
        {
            // shooting a friendly turns them (and their friends) against you
            Hostile = true; G.State.AddRep(Faction, -25);
            GameWorld.I.Notify($"{NpcName} is now hostile!", true);
        }
        if (Weapon == null || State == NState.Surrender) { State = NState.Flee; StateT = 25; var away = GlobalPosition - ((by as Node3D)?.GlobalPosition ?? GlobalPosition); Goal = GlobalPosition + away.Normalized() * 80; return; }
        Target = by; State = NState.Combat; StateT = 60;
    }

    void Combat(float dt, People pm)
    {
        if (Target is GodotObject go && !IsInstanceValid(go)) Target = null;
        if (Target == null || !Target.Alive || StateT <= 0) { State = NState.Idle; StateT = 6; Target = null; Rig.Upper(null); return; }
        var me = GlobalPosition; var tp = Target.Center;
        float d = me.DistanceTo(tp);
        // retreat when hurt
        if (Hp < MaxHp * 0.3f)
        {
            if (_r.Chance(0.004f) && Target is Player && Role == "bandit" && !Named) { Surrender(); return; }
            if (_r.Chance(0.01f)) { State = NState.Flee; StateT = 30; Goal = me + (me - tp).Normalized() * 120; Rig.Upper(null); return; }
        }
        // cover: a tree trunk on our side of the target
        if (_coverT <= 0)
        {
            _coverT = _r.Range(4, 9); _hasCover = false;
            var dirToT = (tp - me); dirToT.Y = 0; dirToT = dirToT.Normalized();
            float bestS = 1e9f;
            foreach (var pl in GameWorld.I.Terrain.PlantsNear(me, 14))
            {
                if (!Foliage.IsTree[(int)pl.Kind] && pl.Kind != Flora.Boulder) continue;
                var spot = pl.Pos - dirToT * 0.9f;
                float s = spot.DistanceTo(me) + MathF.Abs(spot.DistanceTo(tp) - M.Clamp01(1) * 25) * 0.3f;
                if (s < bestS) { bestS = s; _cover = spot; _hasCover = true; }
            }
        }
        float want = Weapon != null && Weapon.Kind is "shotgun" or "smg" ? 12 : Weapon?.Kind == "pistol" ? 15 : 28;
        if (_hasCover && _cover.DistanceTo(me) > 0.8f && _cover.DistanceTo(tp) > 6) Goal = _cover;
        else if (d > want + 10) Goal = me + (tp - me).Normalized() * 6;
        else if (d < want * 0.5f && !_hasCover) Goal = me - (tp - me).Normalized() * 4;
        else Goal = me;
        // face & shoot
        var look = tp - me; _yaw = MathF.Atan2(look.X, look.Z);
        Rig.Upper("RifleAim");
        Rig.Aim.Pitch = MathF.Atan2(look.Y - 0.6f, new Vector2(look.X, look.Z).Length()); Rig.Aim.Weight = 1;
        Rig.AimDir = (tp - (me + new Vector3(0, 1.45f, 0))).Normalized(); Rig.Raise = M.Approach(Rig.Raise, 1, dt * 4);
        if (Weapon != null && _reloadT <= 0 && _fireT <= 0 && d < (Weapon.Kind is "shotgun" ? 45 : Weapon.Kind is "pistol" or "smg" ? 60 : 160))
        {
            if (_ammo <= 0) { _reloadT = Weapon.Reload + 0.6f; Audio.Play3D("reload", me, -6); return; }
            if (!LineOfSight(tp)) { _fireT = 0.6f; return; }
            Fire(tp, d);
        }
    }

    bool LineOfSight(Vector3 tp)
    {
        var space = GetWorld3D().DirectSpaceState;
        var from = GlobalPosition + new Vector3(0, 1.5f, 0);
        var q = PhysicsRayQueryParameters3D.Create(from, tp, 1);
        var r = space.IntersectRay(q);
        return r.Count == 0 || ((Vector3)r["position"]).DistanceTo(tp) < 1.2f;
    }

    void Fire(Vector3 tp, float d)
    {
        var w = Weapon; _ammo--;
        bool auto = w.Action == "auto";
        _burst = auto ? (_burst <= 0 ? _r.Range(3, 7) : _burst - 1) : 0;
        _fireT = auto && _burst > 0 ? 60f / w.Rpm : _r.Range(0.9f, 2.4f) * (w.Action is "bolt" ? 1.6f : 1f);
        var from = GlobalPosition + new Vector3(0, 1.45f, 0) + (tp - GlobalPosition).Normalized() * 0.6f;
        float moving = Target is Player pl && pl.Speed > 2 ? 1.6f : 1f;
        float spreadDeg = (2.2f + d * 0.035f) * moving / Accuracy;
        var dir = (tp - from).Normalized();
        var ad = Db.Ammo.GetValueOrDefault(w.Ammo.FirstOrDefault() ?? "", new AmmoDef { Energy = 40, Class = 2 });
        int pellets = Math.Max(1, ad.Pellets);
        for (int i = 0; i < pellets; i++)
        {
            float s = (pellets > 1 ? ad.Spread : spreadDeg) * MathF.PI / 180f;
            var side = dir.Cross(Vector3.Up); side = side.LengthSquared() > 1e-6f ? side.Normalized() : Vector3.Right;
            var dd = dir.Rotated(Vector3.Up, _r.Gauss() * s * 0.5f).Rotated(side, _r.Gauss() * s * 0.5f);
            Ballistics.I.Fire(from, dd, w.Velocity, ad.Energy * w.Damage, ad.Class, w.Ammo.FirstOrDefault(), this);
        }
        string snd = w.Kind == "shotgun" ? "shot_shotgun" : w.Kind == "pistol" ? "shot_pistol" : w.Kind == "smg" ? "shot_smg" : ad.Class >= 4 ? "shot_rifle_big" : "shot_rifle";
        Audio.Play3D(snd, from, 0, 0.95f + _r.F() * 0.1f, 2500);
        Ballistics.I.ReportShot(GlobalPosition, this, w.Noise);
        if (Player.I != null && Target == Player.I && Player.I.Center.DistanceTo(from + dir * Player.I.Center.DistanceTo(from)) < 3) Audio.Play3D("bullet_whiz", Player.I.Center + Vector3.Up * 0.5f, -6);
    }

    public void Surrender()
    {
        State = NState.Surrender; Target = null; Rig.Upper(null); Rig.Play("SurrenderKneelIdle");
        Talk.Prompt = $"{NpcName} (surrendered)";
        GameWorld.I.Notify($"{NpcName} drops to his knees: \"Don't shoot!\"", true);
    }

    void Move(float dt, float distToPlayer)
    {
        var pos = GlobalPosition;
        var to = Goal - pos; to.Y = 0; float d = to.Length();
        float sp = State switch { NState.Combat => 3.4f, NState.Flee => 4.6f, NState.Travel => 1.5f, NState.Follow => d > 8 ? 3.6f : 1.6f, NState.Wander => 1.2f, _ => 0 };
        if (d < 0.4f) sp = 0;
        var dir = d > 0.01f ? to / d : Vector3.Zero;
        Vel = Vel.Lerp(dir * sp, M.Clamp01(dt * 6));
        _speed = Vel.Length();
        var np = pos + Vel * dt;
        var W = G.World;
        if (!W.InBounds(np.X, np.Z, 300)) np = pos;
        // floors (only near the player, where buildings have collision)
        float gy = W.GroundHeight(np.X, np.Z);
        if (distToPlayer < 160)
        {
            var space = GetWorld3D().DirectSpaceState;
            var q = PhysicsRayQueryParameters3D.Create(np + new Vector3(0, 1.2f, 0), np + new Vector3(0, -3f, 0), 1);
            var r = space.IntersectRay(q);
            if (r.Count > 0) gy = ((Vector3)r["position"]).Y;
            // don't walk into walls
            if (_speed > 0.1f)
            {
                var q2 = PhysicsRayQueryParameters3D.Create(pos + new Vector3(0, 1.0f, 0), pos + new Vector3(0, 1.0f, 0) + dir * 0.7f, 1);
                if (space.IntersectRay(q2).Count > 0) { np = pos; Vel = Vel.Rotated(Vector3.Up, 1.2f); if (State == NState.Wander) StateT = 0; }
            }
        }
        if (W.WaterDepth(np.X, np.Z) > 1.0f && !(GameWorld.I?.Water?.Frozen ?? false)) { np = pos; Vel = -Vel; }
        np.Y = M.Lerp(pos.Y, gy, M.Clamp01(dt * 14));
        GlobalPosition = np;
        if (_speed > 0.2f && State != NState.Combat) _yaw = LerpAngle(_yaw, MathF.Atan2(Vel.X, Vel.Z), M.Clamp01(dt * 6));
        else if (State == NState.Idle && Player.I != null && distToPlayer < 6 && !Hostile) { var tp = Player.I.GlobalPosition - pos; _yaw = LerpAngle(_yaw, MathF.Atan2(tp.X, tp.Z), M.Clamp01(dt * 3)); }
        Rotation = new Vector3(0, _yaw, 0);
        // animation
        string clip = State switch
        {
            NState.Sit => "SitGround", NState.Surrender => "SurrenderKneelIdle", NState.Wounded => "SitGround",
            _ => _speed > 3.2f ? "Run" : _speed > 0.25f ? "Walk" : State == NState.Combat ? "Crouch" : Role switch { "trader" => "Idle", "guard" => "CrossArms", "bandit" => "HandsInPockets", _ => (GameWorld.I?.Sky.Temperature < -5 ? "WarmHands" : "Idle") },
        };
        if (_speed > 0.25f && State == NState.Combat && _speed < 3.2f) clip = "Walk";
        Rig.Play(clip, _speed > 0.25f ? Math.Clamp(_speed / CharacterRig.ClipSpeed.GetValueOrDefault(clip, 1.5f), 0.6f, 1.6f) : 1);
        if (State != NState.Combat) { Rig.Raise = M.Approach(Rig.Raise, 0, dt * 2); Rig.AimDir = GlobalBasis.Z; Rig.Aim.Weight = M.Approach(Rig.Aim.Weight, 0, dt * 3); if (Weapon != null) Rig.Upper(Role is "bandit" or "guard" or "merc" ? "RifleReady" : null); }
    }
    static float LerpAngle(float a, float b, float t) => a + M.WrapAngle(b - a) * t;

    public float Raycast(Vector3 from, Vector3 dir, float maxD, out HitZone zone)
    {
        var p = GlobalPosition; float h = State is NState.Sit or NState.Surrender or NState.Wounded ? 1.0f : 1.7f;
        return Ballistics.RaySpheres(from, dir, maxD, new[] { (p + new Vector3(0, h - 0.12f, 0), 0.14f, HitZone.Head), (p + new Vector3(0, h * 0.72f, 0), 0.25f, HitZone.Vitals), (p + new Vector3(0, h * 0.48f, 0), 0.24f, HitZone.Body), (p + new Vector3(0, 0.4f, 0), 0.2f, HitZone.Leg) }, out zone);
    }
    public void TakeHit(HitInfo h)
    {
        if (State == NState.Dead) return;
        float mult = h.Zone switch { HitZone.Head => 3.5f, HitZone.Vitals => 1.6f, HitZone.Leg => 0.6f, _ => 1f };
        Hp -= h.Damage * mult * (Role == "merc" ? 0.7f : 1f);
        Effects.Blood(h.Point, h.Dir);
        if (Hp <= 0) { Die(h.Shooter); return; }
        Audio.Play3D("hurt", GlobalPosition + Vector3.Up, -4, 0.85f);
        if (h.Shooter is IShootable s && s != this) Provoke(s);
        if (State != NState.Combat) Rig.Restart("HitTorsoFront");
    }
    public event Action<Npc, object> Died;
    public void Die(object killer)
    {
        State = NState.Dead; Rig.Upper(null); Rig.SetActive(true);
        Rig.Play(_r.Pick(new[] { "DeathForward", "DeathBackward", "DeathCrumple" }));
        Audio.Play3D("body_fall", GlobalPosition, -4);
        Talk.Kind = "container"; Talk.Prompt = $"Search {NpcName}";
        Talk.Data["id"] = "body_" + Id + "_" + (long)G.State.Minutes; Talk.Data["loot"] = Faction == "jackals" ? "bandit" : Faction == "militia" || Faction == "mercs" ? "military" : "cabin"; Talk.Data["title"] = NpcName;
        // their weapon goes into the body's container
        var items = Loot.Open(Talk.Str("id"), Talk.Str("loot"));
        if (Weapon != null) { var ws = new ItemStack(Weapon.Id) { Cond = _r.Range(0.3f, 0.8f), AmmoType = Weapon.Ammo.FirstOrDefault() }; items.Add(ws); if (ws.AmmoType != null) Inv.AddTo(items, new ItemStack(ws.AmmoType, _r.Range(3, 15))); }
        Rig.Hold(null, null, null); _gun = null;
        Died?.Invoke(this, killer);
    }
}

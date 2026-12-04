using System;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// The player: walking, running, crouching, swimming; third-person and first-person cameras; aiming with iron sights
/// and scopes; binoculars, rangefinder and camera; firing and reloading every weapon type; interaction; and the
/// noise/visibility/scent signals animals and people react to.
/// </summary>
public partial class Player : CharacterBody3D, IShootable
{
    public static Player I;
    public CharacterRig Rig;
    Node3D _yawN, _pitchN; SpringArm3D _arm; public Camera3D Cam; Node3D _vm; SpotLight3D _torch;
    public float Yaw, Pitch;
    public bool FirstPerson, Crouching, Aiming, Swimming, Running, Indoors, Elevated, Dead, InVehicle;
    public float Speed; public Vector3 Facing = Vector3.Forward;
    public float NoiseRadius, Visibility = 1f; // what animals/NPCs perceive
    public float ScentUntil;                   // game minute scent cover expires
    public string HeldId = "";                 // item id in hand
    Node3D _held; WeaponDef _wd; Vector2 _swayOff; float _cooldown, _cycle, _reloadT, _draw, _recoil, _sway, _breath = 1, _bob, _stepDist, _fallStart; bool _reloading, _wasAir;
    float _reloadTotal = 1f;
    public float Draw => _draw; public bool Reloading => _reloading;
    // feel (springs and timers; tuned after DeadRecon's walker and BalticDrive's on-foot weapons)
    float _eye = 1.62f, _eyeVel;          // camera height: critically damped spring (crouch, landing dip)
    float _kickP, _kickY;                 // springy part of recoil (radians), decays back to zero
    float _coyote, _jumpBuf;              // jump grace after leaving an edge / pressed just before landing
    float _stride, _roll, _sprintFov;     // head bob phase, strafe tilt, sprint FOV kick
    float _gasp; bool _holding;           // hold breath while aiming: the longer you hold, the longer you pant
    Vector2 _vmLag;                       // viewmodel lags the mouse
    Vector3 _vmKickPos, _vmKickRot;       // viewmodel recoil, position and rotation decay separately
    public float Breath => _breath; public bool HoldingBreath => _holding; public float Gasp => _gasp;
    const float StepHeight = 0.42f;
    public bool DevTrigger;               // dev screenshots (--fire): pull the trigger once
    public Interactable LookAt; public float LookDist;
    public Vector3 AimPoint; public float RangeToAim;
    public float Fov = 72f; float _fovNow = 72f;
    public float MouseSens = 0.0025f; public bool InvertY;
    public float ZoomNow => Fov / _fovNow;
    public bool Glassing => Aiming && (HeldId == "binoculars" || HeldId == "rangefinder");
    public bool Framing => Aiming && HeldId == "camera";
    public bool Scoped => Aiming && _wd != null && _wd.Zoom > 1.5f && FirstPerson;
    public bool ControlsLocked; // UI open
    public Action<string> Toast = _ => { };

    public Vector3 Center => GlobalPosition + new Vector3(0, Crouching ? 0.6f : 0.95f, 0);
    public float Radius => 1.1f;
    public bool Alive => !Dead;

    public static Player Create(string body)
    {
        var p = new Player { Name = "Player", CollisionLayer = 2, CollisionMask = 1, FloorMaxAngle = Mathf.DegToRad(48), FloorSnapLength = 0.5f, SafeMargin = 0.02f };
        p.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.32f, Height = 1.75f }, Position = new Vector3(0, 0.875f, 0), Name = "Shape" });
        p.Rig = CharacterRig.Create(string.IsNullOrEmpty(body) ? "res://assets/characters/hunters/001_hunter-mesh.glb" : body);
        p.AddChild(p.Rig);
        p._yawN = new Node3D { Name = "CamYaw", Position = new Vector3(0, 1.62f, 0) }; p.AddChild(p._yawN);
        p._pitchN = new Node3D { Name = "CamPitch" }; p._yawN.AddChild(p._pitchN);
        p._arm = new SpringArm3D { SpringLength = 3.0f, Position = new Vector3(0.55f, 0.05f, 0), CollisionMask = 1, Margin = 0.2f };
        p._arm.AddExcludedObject(p.GetRid());
        p._pitchN.AddChild(p._arm);
        p.Cam = new Camera3D { Name = "Camera", Fov = 72, Near = 0.05f, Far = 9000, Current = true };
        p._arm.AddChild(p.Cam);
        p._vm = new Node3D { Name = "ViewModel" }; p.Cam.AddChild(p._vm);
        p._torch = new SpotLight3D { LightEnergy = 3.2f, SpotRange = 38, SpotAngle = 28, Visible = false, ShadowEnabled = true, LightColor = new Color(1f, 0.95f, 0.85f), Position = new Vector3(0.15f, -0.1f, 0) };
        p.Cam.AddChild(p._torch);
        p.SetMeta("player", true);
        return p;
    }

    public override void _Ready() { I = this; Ballistics.I?.Targets.Add(this); }
    public override void _ExitTree() { Ballistics.I?.Targets.Remove(this); if (I == this) I = null; }

    public void Teleport(Vector3 p, float yaw)
    {
        GlobalPosition = p; Velocity = Vector3.Zero; Yaw = yaw; _fallStart = p.Y;

    }

    // ------------------------------------------------------------------ input
    public override void _UnhandledInput(InputEvent e)
    {
        if (Dead || ControlsLocked) return;
        if (e is InputEventMouseMotion mm && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            float z = Aiming ? 1f / MathF.Max(1, ZoomNow) : 1f;
            Yaw -= mm.Relative.X * MouseSens * z;
            Pitch -= mm.Relative.Y * MouseSens * z * (InvertY ? -1 : 1);
            Pitch = Math.Clamp(Pitch, -1.45f, 1.35f);
            _vmLag = new Vector2(Math.Clamp(_vmLag.X - mm.Relative.X * 0.0006f, -0.06f, 0.06f), Math.Clamp(_vmLag.Y + mm.Relative.Y * 0.0006f, -0.06f, 0.06f));
        }
        if (e.IsActionPressed("view")) { FirstPerson = !FirstPerson; RefreshHeld(); }
        if (e.IsActionPressed("crouch") && !Swimming) Crouching = !Crouching;
        if (e.IsActionPressed("light")) ToggleLight();
        if (e.IsActionPressed("reload")) StartReload();
        if (e.IsActionPressed("ammo_cycle")) CycleAmmo();
        if (e.IsActionPressed("holster")) SelectSlot("");
        for (int i = 1; i <= 8; i++) if (e.IsActionPressed("slot" + i)) SelectHotkey(i);
        if (e.IsActionPressed("call")) UseCaller();
        if (e.IsActionPressed("interact") && LookAt != null) GameWorld.I.Interact(LookAt);
    }

    void ToggleLight()
    {
        if (!Inv.HasTool("flashlight")) { Toast("You have no flashlight."); return; }
        if (!_torch.Visible && Inv.Count("batteries") <= 0 && G.State.Flags.Contains("torch_dead")) { Toast("The flashlight needs batteries."); return; }
        _torch.Visible = !_torch.Visible;
        Audio.Play("ui_click", -10);
    }
    public bool TorchOn => _torch.Visible;

    // ------------------------------------------------------------------ held items
    public void SelectHotkey(int k)
    {
        switch (k)
        {
            case 1: SelectSlot("primary"); break;
            case 2: SelectSlot("secondary"); break;
            case 3: SelectSlot("sidearm"); break;
            case 4: SelectSlot("melee"); break;
            case 5: SelectTool(Inv.HasTool("rangefinder") && HeldId == "binoculars" ? "rangefinder" : Inv.HasTool("binoculars") ? "binoculars" : "rangefinder"); break;
            case 6: SelectTool(Inv.FindTool("rod")?.Id); break;
            case 7: SelectTool("camera"); break;
            case 8: SelectTool(Inv.FindTool("caller")?.Id); break;
        }
    }
    public void SelectSlot(string slot)
    {
        if (Swimming && slot != "") return;
        var P = G.State.P;
        if (slot == "" || Inv.Equipped(slot) == null || P.ActiveSlot == slot && HeldId != "") { P.ActiveSlot = ""; HeldId = ""; }
        else { P.ActiveSlot = slot; HeldId = Inv.Equipped(slot).Id; }
        _reloading = false; _draw = 0;
        RefreshHeld();
        if (HeldId != "") Audio.Play("equip", -8);
    }
    public void SelectTool(string id)
    {
        if (string.IsNullOrEmpty(id) || Inv.Count(id) <= 0) { Toast("You don't carry that."); return; }
        G.State.P.ActiveSlot = "tool";
        HeldId = HeldId == id ? "" : id;
        RefreshHeld();
        if (HeldId != "") { Audio.Play("equip", -10); var d = Db.Item(HeldId); if (d?.Tool == "caller") Toast($"{d.Name}: press {Controls.KeyName("call")} or LMB to call."); }
    }
    public ItemStack HeldStack => G.State.P.ActiveSlot is "primary" or "secondary" or "sidearm" or "melee" ? Inv.Equipped(G.State.P.ActiveSlot) : G.State.P.Inv.FirstOrDefault(s => s.Id == HeldId);

    public void RefreshHeld()
    {
        if (_held != null && _held == Rig.Held) Rig.Hold(null, null, null); else _held?.QueueFree();
        _held = null;
        _wd = Db.Weapons.TryGetValue(HeldId ?? "", out var w) ? w : HeldId == "knife" ? Db.Weapons["knife_w"] : HeldId == "hatchet" ? Db.Weapons["hatchet_w"] : null;
        if (string.IsNullOrEmpty(HeldId) || HeldId is "binoculars" or "rangefinder" || Db.Item(HeldId)?.Tool == "caller") { Rig.Attach("Socket_RightHand_Weapon", null); return; }
        var n = WeaponModels.Make(HeldId);
        if (FirstPerson)
        {
            _vm.AddChild(n);
            ViewModelFx.Apply(n);
            Rig.Attach("Socket_RightHand_Weapon", null);
        }
        else
        {
            bool tool = _wd == null || _wd.IsMelee;
            if (tool) { Rig.Attach("Socket_RightHand_Tool", n); n.Position = Vector3.Zero; }
            else Rig.Hold(n, _wd.Model, _wd.Kind); // both hands on the gun via IK, using BadGun's grip/support/shoulder sockets
        }
        _held = n;
    }

    // ------------------------------------------------------------------ frame
    // Movement runs at the display frame rate (not the 60 Hz physics tick) so the camera, body and held weapon move in
    // lock-step. Ticking movement at 60 Hz while rendering at 144 Hz made aiming look twitchy.
    void Move(double delta)
    {
        float dt = (float)Math.Min(delta, 0.05);
        var W = G.World;
        if (Dead) { Velocity = new Vector3(0, Velocity.Y - 9.8f * dt, 0); MoveAndSlide(); return; }
        if (InVehicle) return;
        var gp = GlobalPosition;
        float ground = W.GroundHeight(gp.X, gp.Z);
        float waterLvl = W.WaterLevel(gp.X, gp.Z);
        bool iceOK = GameWorld.I?.Water?.Frozen == true;
        float depth = waterLvl > WorldMap.NoWater + 1 && !iceOK ? waterLvl - ground : 0;
        bool wasSwim = Swimming;
        Swimming = depth > 1.35f && gp.Y < waterLvl - 0.9f;
        if (Swimming && !wasSwim) { Crouching = false; if (HeldId != "") SelectSlot(""); Audio.Play3D("splash", gp, -2); G.State.Weather.Wet = 1; }

        // input
        var inp = ControlsLocked ? Vector2.Zero : Input.GetVector("move_left", "move_right", "move_forward", "move_back");
        var basis = new Basis(Vector3.Up, Yaw);
        var fwd = -basis.Z; var right = basis.X;
        var wish = (right * inp.X - fwd * inp.Y); wish.Y = 0;
        if (wish.LengthSquared() > 1) wish = wish.Normalized();
        bool wantAim = !ControlsLocked && Input.IsActionPressed("aim") && !Swimming && HeldId != "" && (_wd != null && !_wd.IsMelee || Glassing || HeldId is "binoculars" or "rangefinder" or "camera");
        Aiming = wantAim && !_reloading;
        Running = !ControlsLocked && Input.IsActionPressed("run") && !Aiming && inp.Y < 0.3f && G.State.P.Energy > 3 && !Crouching;
        float load = Inv.LoadFactor();
        float speed = Swimming ? 1.3f : Crouching ? 1.15f : Running ? 4.6f : 1.75f;
        if (Aiming) speed = MathF.Min(speed, 1.0f);
        if (load > 1) speed *= MathF.Max(0.35f, 1.6f - load * 0.6f);
        float injury = G.State.P.Injury;
        if (injury > 0.3f) speed *= 1f - injury * 0.4f;
        if (Swimming) speed *= 1f;
        if (W.WaterDepth(gp.X, gp.Z) > 0.4f && !Swimming && !iceOK) speed *= 0.6f;
        float snow = GameWorld.I?.SnowCover ?? 0;
        speed *= 1f - snow * 0.12f;
        var v = Velocity;
        var hv = new Vector3(v.X, 0, v.Z);
        var target = wish * speed;
        // constant-rate acceleration: quick to start, a touch quicker to stop, little steering in the air
        bool grounded = IsOnFloor() || Swimming;
        float accel = !grounded ? 3f : target.LengthSquared() < 0.01f ? 16f : hv.Dot(target) < 0 ? 22f : 12f;
        hv = hv.MoveToward(target, accel * dt);
        if (Swimming)
        {
            float surf = waterLvl - 1.25f;
            v.Y = M.Lerp(v.Y, (surf - gp.Y) * 3f + (Input.IsActionPressed("jump") ? 1.5f : 0), M.Clamp01(5 * dt));
        }
        else
        {
            if (!ControlsLocked && Input.IsActionJustPressed("jump")) _jumpBuf = 0.12f;
            _jumpBuf -= dt;
            if (IsOnFloor())
            {
                if (_wasAir)
                {
                    float fall = _fallStart - gp.Y;
                    if (fall > 4.5f) { Damage((fall - 4.5f) * 9f, "fall"); if (fall > 7) G.State.P.Injury = MathF.Min(1, G.State.P.Injury + 0.4f); }
                    if (fall > 0.4f) { Audio.Play("jump_land", -8); _eyeVel -= MathF.Min(2.6f, 0.9f + fall * 0.45f); } // knees bend on landing
                }
                _wasAir = false; _fallStart = gp.Y; _coyote = 0.12f;
                v.Y = -0.5f;
            }
            else
            {
                if (!_wasAir) _fallStart = gp.Y; _wasAir = true;
                _fallStart = MathF.Max(_fallStart, gp.Y);
                _coyote -= dt;
                v.Y -= 13f * dt;
            }
            // jump: a press just before landing still counts, and so does one just after walking off an edge
            if (_jumpBuf > 0 && _coyote > 0 && G.State.P.Energy > 2 && !ControlsLocked)
            {
                v.Y = 4.6f; Crouching = false; G.State.P.Energy -= 0.2f; _jumpBuf = 0; _coyote = 0; _wasAir = true; _fallStart = gp.Y;
            }
        }
        v.X = hv.X; v.Z = hv.Z;
        Velocity = v;
        if (!Swimming) StepUp(hv);
        MoveAndSlide();
        // safety: never fall through the terrain if a chunk isn't ready yet
        var np = GlobalPosition;
        float gh = W.GroundHeight(np.X, np.Z);
        if (np.Y < gh - 0.6f) { np.Y = gh + 0.05f; GlobalPosition = np; Velocity = new Vector3(Velocity.X, 0, Velocity.Z); }
        // world rim
        float m = 260f;
        if (!W.InBounds(np.X, np.Z, m)) { GlobalPosition = new Vector3(Math.Clamp(np.X, m, WorldMap.Size - m), np.Y, Math.Clamp(np.Z, m, WorldMap.Size - m)); }
        Speed = new Vector3(Velocity.X, 0, Velocity.Z).Length();
        Elevated = np.Y - gh > 2.5f && IsOnFloor();
        Indoors = CheckRoof();
        // footsteps
        if (IsOnFloor() || Swimming)
        {
            _stepDist += Speed * dt;
            float stride = Running ? 1.5f : Crouching ? 0.75f : 0.85f;
            if (_stepDist > stride)
            {
                _stepDist = 0;
                string surf = Swimming || W.WaterDepth(np.X, np.Z) > 0.15f && !iceOK ? "water" : GetSlideCollisionCount() > 0 && GetLastSlideCollision().GetCollider() is Node n && !n.Name.ToString().StartsWith("Ground") ? "wood" : snow > 0.5f ? "snow" : W.DirtAt(np.X, np.Z) > 0.4f ? "gravel" : W.RockAt(np.X, np.Z) > 0.7f ? "rock" : "grass";
                Audio.Footstep(np, surf, Running ? 1f : Crouching ? 0.3f : 0.6f);
                G.State.P.Distance += stride / 1000f;
                if (!Swimming && !Indoors && snow > 0.3f) Tracks.I?.Add(np, TrackKind.Boot, Facing, 0.7f, "player");
            }
        }
        // perception signals
        float baseNoise = Swimming ? 18 : Speed < 0.2f ? 0 : Crouching ? 5 : Running ? 38 : 13;
        baseNoise *= 1f + Inv.Noise() * 2f;
        if (GameWorld.I != null && GameWorld.I.Sky.Now.Wind > 0.6f) baseNoise *= 0.7f;
        NoiseRadius = baseNoise;
        float vis = Crouching ? 0.5f : 1f;
        if (Speed > 0.3f) vis *= Running ? 1.5f : 1.15f;
        vis *= 1f - Inv.Camo();
        if (GameWorld.I != null) vis *= M.Lerp(0.35f, 1f, GameWorld.I.Sky.Daylight);
        if (TorchOn) vis = MathF.Max(vis, 1.2f);
        if (Elevated) vis *= 0.45f;
        Visibility = vis;
    }

    /// <summary>Walk up steps, porch boards and kerbs instead of stopping dead (after BalticDrive's walker).</summary>
    void StepUp(Vector3 flat)
    {
        if (!IsOnFloor() || flat.LengthSquared() < 0.25f) return;
        var ahead = flat.Normalized() * 0.3f; var t = GlobalTransform; var hit = new KinematicCollision3D();
        if (!TestMove(t, ahead, hit) || MathF.Abs(hit.GetNormal().Y) > 0.4f) return; // nothing upright in the way
        var up = Vector3.Up * StepHeight;
        if (TestMove(t, up)) return;                     // no headroom
        if (TestMove(t.Translated(up), ahead)) return;   // still blocked higher up: a wall, not a step
        GlobalPosition += up;                            // floor snap settles it
    }

    bool CheckRoof()
    {
        var space = GetWorld3D().DirectSpaceState;
        var from = GlobalPosition + new Vector3(0, 1.9f, 0);
        var q = PhysicsRayQueryParameters3D.Create(from, from + new Vector3(0, 12, 0), 1);
        q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        var r = space.IntersectRay(q);
        return r.Count > 0;
    }

    public override void _Process(double delta)
    {
        if (IsPhysicsProcessing()) Move(delta);
        float dt = (float)delta;
        if (Dead) return;
        // camera rig
        float sway = 0;
        // hold breath (run key while aiming): about 4 s; letting go after a long hold leaves you panting
        bool wantHold = Aiming && _wd != null && !_wd.IsMelee && Input.IsActionPressed("run") && _gasp <= 0;
        if (_holding && (!wantHold || _breath <= 0.05f)) { _holding = false; _gasp = 0.8f + 2.6f * (1f - _breath); }
        else if (!_holding && wantHold && _breath > 0.2f) _holding = true;
        _breath = M.Clamp01(_breath + (_holding ? -dt / 4f : _gasp > 0 ? 0 : dt / 4f));
        _gasp = MathF.Max(0, _gasp - dt);
        if (Aiming && _wd != null && !_wd.IsMelee)
        {
            float pant = M.Clamp01(_gasp / 1.5f);
            _sway += dt * (1f + 1.6f * pant) * (_holding ? 0.4f : 1f);
            float amp = 0.0034f * (1f - Skills.Level("shooting") * 0.05f) * (Crouching ? 0.55f : 1f) * (1 + MathF.Min(Speed / 2f, 2.5f)) * (1 + 2.2f * pant)
                * (1 + (100 - G.State.P.Energy) / 100f) * (GameWorld.I?.Shivering == true ? 2.5f : 1f) * (_holding ? 0.12f : 1f);
            if (Inv.Equipped("hands")?.Id == "gloves_shooting") amp *= 0.8f;
            // figure-eight drift (an offset on top of the view, so the bullet goes where the sway points)
            var target = new Vector2(MathF.Sin(0.9f * _sway) + 0.35f * MathF.Sin(2.3f * _sway + 1f), 0.7f * MathF.Sin(1.8f * _sway + 0.5f) + 0.3f * MathF.Sin(0.55f * _sway)) * amp;
            _swayOff = _swayOff.Lerp(target, M.Clamp01(dt * 8));
        }
        else _swayOff = _swayOff.Lerp(Vector2.Zero, M.Clamp01(dt * 4));
        // recoil: the springy part settles back in about a quarter of a second
        float spring = MathF.Exp(-dt * 14f);
        _kickP *= spring; _kickY *= spring;
        _recoil = M.Approach(_recoil, 0, dt * 2.5f);
        bool fp = FirstPerson || Glassing || Framing || Scoped;
        // eye height: critically damped spring, so crouching and landing ease in and settle instead of stopping dead
        float camH = Crouching ? 1.05f : Swimming ? 0.25f : 1.62f;
        const float ew = 10f;
        _eyeVel += (ew * ew * (camH - _eye) - 2 * ew * _eyeVel) * dt; _eye += _eyeVel * dt;
        // head bob from distance walked (first person only, small, none while aiming) and a slight lean into strafes
        bool onGround = IsOnFloor() && !Swimming;
        float bobAmt = fp && onGround && !Aiming ? M.Clamp01(Speed / 4.5f) : 0;
        _stride += Speed * dt / (Running ? 2.4f : Crouching ? 1.3f : 1.6f) * MathF.Tau;
        float bobY = MathF.Abs(MathF.Sin(_stride)) * 0.028f * bobAmt - 0.014f * bobAmt;
        float bobX = MathF.Cos(_stride) * 0.018f * bobAmt;
        var lv = new Basis(Vector3.Up, Yaw).Inverse() * Velocity;
        _roll = M.Lerp(_roll, fp && !Aiming ? Math.Clamp(-lv.X * 0.0045f, -0.025f, 0.025f) : 0, M.Clamp01(dt * 6));
        _yawN.Position = new Vector3(bobX, _eye + bobY, 0);
        _yawN.Rotation = new Vector3(0, Yaw + _swayOff.X + _kickY, 0); sway = _swayOff.Y;
        _pitchN.Rotation = new Vector3(Pitch + _kickP + sway, 0, _roll);
        if (fp) { _arm.SpringLength = 0; _arm.Position = new Vector3(0, 0, -0.18f); }
        else { _arm.SpringLength = M.Lerp(_arm.SpringLength, Aiming ? 1.3f : 3.0f, M.Clamp01(dt * 8)); _arm.Position = new Vector3(Aiming ? 0.5f : 0.55f, 0.05f, 0); }
        Rig.Visible = !fp;
        float zoom = 1;
        if (Aiming)
        {
            if (Glassing) zoom = HeldId == "rangefinder" ? 6 : 7;
            else if (Framing) zoom = 2.5f;
            else if (_wd != null) zoom = fp ? MathF.Max(1.25f, _wd.Zoom) : 1.3f;
        }
        // a few degrees wider while sprinting: speed you can feel
        _sprintFov = M.Lerp(_sprintFov, Running && Speed > 3.5f ? 5f : 0f, M.Clamp01(dt * 4));
        _fovNow = M.Lerp(_fovNow, Fov / zoom + (Aiming ? 0 : _sprintFov), M.Clamp01(dt * 12));
        Cam.Fov = _fovNow;
        // body facing
        var mv = new Vector3(Velocity.X, 0, Velocity.Z);
        var camF = -new Basis(Vector3.Up, Yaw).Z;
        if (Aiming || fp || HeldId != "" && _wd != null && !_wd.IsMelee && Input.IsActionPressed("fire")) Facing = Facing.Slerp(camF, M.Clamp01(dt * 14)).Normalized();
        else if (mv.LengthSquared() > 0.05f) Facing = Facing.Slerp(mv.Normalized(), M.Clamp01(dt * 9)).Normalized();
        Rig.Rotation = new Vector3(0, MathF.Atan2(Facing.X, Facing.Z), 0);
        if (Rig.Held != null)
        {
            var chestP = GlobalPosition + new Vector3(0, Crouching ? 1.0f : 1.4f, 0);
            Rig.AimDir = (AimPoint - chestP).Normalized();
            bool raised = Aiming || _wd != null && Input.IsActionPressed("fire") && !ControlsLocked || _cooldown > -0.4f && _cooldown < 60;
            Rig.Raise = M.Approach(Rig.Raise, raised && !_reloading ? 1 : 0, dt * 5);
        }
        Rig.Aim.Pitch = Pitch; Rig.Aim.Weight = M.Approach(Rig.Aim.Weight, Aiming && _wd != null && !_wd.IsMelee ? 1 : 0, dt * 5);
        AnimateBody();
        UpdateViewModel(dt);
        UpdateLook();
        UpdateWeapon(dt);
    }

    void AnimateBody()
    {
        float sp = Speed;
        string c; float scale = 1;
        if (Swimming) { c = "Swim"; }
        else if (!IsOnFloor() && Velocity.Y < -3) c = "Fall";
        else if (Crouching) { c = sp > 0.2f ? "CrouchWalk" : "Crouch"; if (sp > 0.2f) scale = sp / CharacterRig.ClipSpeed["CrouchWalk"]; }
        else if (sp < 0.2f) c = G.State.P.Energy < 20 ? "IdleTired" : (GameWorld.I?.Shivering == true ? "WarmHands" : "Idle");
        else
        {
            var mv = new Vector3(Velocity.X, 0, Velocity.Z).Normalized();
            float back = mv.Dot(Facing);
            if (Aiming && back < -0.3f) c = "WalkBackward";
            else if (G.State.P.Injury > 0.5f) c = "WalkInjured";
            else c = sp > 5.2f ? "Sprint" : sp > 2.6f ? "Run" : "Walk";
            scale = sp / (CharacterRig.ClipSpeed.TryGetValue(c, out var cs0) ? cs0 : 1.5f);
        }
        if (_action != null && Time.GetTicksMsec() / 1000.0 < _actionUntil && sp < 0.3f) c = _action;
        Rig.Play(c, Math.Clamp(scale, 0.6f, 1.6f));
        string up = null;
        if (_wd != null && !_wd.IsMelee && !Swimming)
        {
            if (_wd.IsBow) up = Aiming || _draw > 0 ? "BowShoot" : "RifleReady";
            else up = Aiming || Input.IsActionPressed("fire") ? "RifleAim" : "RifleReady";
        }
        else if (Db.Item(HeldId)?.Tool == "rod") up = Fishing.I != null && Fishing.I.Active ? "FishIdle" : null;
        else if (Glassing || Framing) up = "Point";
        Rig.Upper(up);
    }
    string _action; double _actionUntil;
    /// <summary>Play a full-body action clip for a few seconds (eating, crafting, searching).</summary>
    public void Act(string clip, float seconds) { _action = clip; _actionUntil = Time.GetTicksMsec() / 1000.0 + seconds; Rig.Restart(clip); }

    void UpdateViewModel(float dt)
    {
        if (_held == null || !FirstPerson || _held.GetParent() != _vm) return;
        _held.Visible = !Scoped && !Glassing;
        var model = _wd?.Model;
        Transform3D t;
        if (_wd == null || _wd.IsMelee)
            t = new Transform3D(new Basis(Vector3.Up, MathF.PI).Rotated(Vector3.Right, -0.5f), new Vector3(0.28f, -0.28f, -0.45f));
        else if (Aiming)
        {
            var b = new Basis(Vector3.Up, MathF.PI);
            var ads = WeaponModels.Ads(model);
            t = new Transform3D(b, -(b * ads) + new Vector3(0, 0, -0.16f));
        }
        else
        {
            var b = new Basis(Vector3.Up, MathF.PI + 0.06f);
            t = new Transform3D(b, new Vector3(0.2f, -0.22f, -0.32f));
        }
        // figure-eight bob, mouse-lag sway (yaw and roll into the turn), recoil kick, bolt/pump cycle and reload dip
        float aimK = Aiming ? 1f : 0f;
        _bob += dt * Speed * 2.1f;
        float bobAmt = (IsOnFloor() ? 1 : 0) * M.Lerp(1f, 0.25f, aimK) * Math.Clamp(Speed / 4.2f, 0, 1.5f);
        _vmLag = _vmLag.Lerp(Vector2.Zero, 1f - MathF.Exp(-8f * dt));
        _vmKickPos = _vmKickPos.Lerp(Vector3.Zero, 1f - MathF.Exp(-14f * dt));
        _vmKickRot = _vmKickRot.Lerp(Vector3.Zero, 1f - MathF.Exp(-11f * dt));
        float swayK = M.Lerp(1f, 0.35f, aimK);
        var offs = new Vector3(MathF.Cos(_bob) * 0.012f, -MathF.Abs(MathF.Sin(_bob)) * 0.014f, 0) * bobAmt + new Vector3(_vmLag.X, _vmLag.Y, 0) * swayK + _vmKickPos;
        var rot = new Vector3(_vmKickRot.X, _vmKickRot.Y + _vmLag.X * 2f * swayK, _vmKickRot.Z - _vmLag.X * 3f * swayK);
        if (_wd != null && _cycle > 0 && _wd.Action is "bolt" or "pump" or "lever")
        {
            float len = _wd.Action == "bolt" ? 0.85f : 0.5f;
            float k = MathF.Sin(M.Clamp01(1f - _cycle / len) * MathF.PI);      // rifle rolls and drops off the cheek to work the action
            offs += new Vector3(0.05f, -0.09f, 0.03f) * k * (Aiming ? 0.6f : 1f);
            rot += new Vector3(0.05f, 0, 0.3f) * k;
        }
        if (_reloading && _wd != null)
        {
            float k = MathF.Sin(M.Clamp01(_reloadT / MathF.Max(0.3f, _reloadTotal)) * MathF.PI);
            offs += new Vector3(-0.04f, -0.11f, 0.03f) * k; rot += new Vector3(0.18f, 0.05f, 0.35f) * k;
        }
        t.Origin += offs;
        t.Basis = t.Basis * Basis.FromEuler(rot);
        _held.Transform = _held.Transform.InterpolateWith(t, M.Clamp01(dt * 22));
        ViewModelFx.Update(_held, Cam);
    }

    void UpdateLook()
    {
        var space = GetWorld3D().DirectSpaceState;
        var from = Cam.GlobalPosition; var dir = -Cam.GlobalBasis.Z;
        var q = PhysicsRayQueryParameters3D.Create(from, from + dir * 600f, 1 | Interactable.Layer);
        q.Exclude = new Godot.Collections.Array<Rid> { GetRid() };
        q.CollideWithAreas = false;
        var r = space.IntersectRay(q);
        AimPoint = r.Count > 0 ? (Vector3)r["position"] : from + dir * 600f;
        RangeToAim = r.Count > 0 ? from.DistanceTo(AimPoint) : -1;
        LookAt = null;
        if (r.Count > 0 && r["collider"].AsGodotObject() is Interactable it)
        {
            float d = GlobalPosition.DistanceTo(AimPoint);
            if (d < 2.8f) { LookAt = it; LookDist = d; }
        }
        if (LookAt == null)
        {
            // wider net for nearby interactables (carcasses, gathering spots) when looking roughly at them
            var q2 = PhysicsRayQueryParameters3D.Create(from, from + dir * 4.5f, Interactable.Layer);
            var r2 = space.IntersectRay(q2);
            if (r2.Count > 0 && r2["collider"].AsGodotObject() is Interactable it2 && GlobalPosition.DistanceTo((Vector3)r2["position"]) < 3f) LookAt = it2;
        }
    }

    // ------------------------------------------------------------------ weapons
    void UpdateWeapon(float dt)
    {
        _cooldown -= dt; _cycle -= dt;
        if (_reloading)
        {
            _reloadT -= dt;
            if (_reloadT <= 0) FinishReload();
            return;
        }
        if (ControlsLocked || Swimming || (GameWorld.I?.HandMap?.Up ?? false)) return;
        var held = HeldStack;
        var item = Db.Item(HeldId);
        if (item?.Tool == "caller" && Input.IsActionJustPressed("fire")) { UseCaller(); return; }
        if (HeldId == "camera" && Framing && Input.IsActionJustPressed("fire")) { GameWorld.I.TakePhoto(); return; }
        if (item?.Tool == "rod") { if (Input.IsActionJustPressed("fire")) Fishing.I?.Cast(); return; }
        if (_wd == null || held == null) return;
        if (_wd.IsMelee)
        {
            if (Input.IsActionJustPressed("fire") && _cooldown <= 0) { _cooldown = 0.7f; Melee(); }
            return;
        }
        if (_wd.IsBow && _wd.Action == "bow")
        {
            if (Input.IsActionPressed("fire") && held.Ammo > 0 || Input.IsActionPressed("fire") && Inv.Count("arrow") > 0)
            {
                if (held.Ammo <= 0) { if (Inv.Remove("arrow")) { held.Ammo = 1; held.AmmoType = "arrow"; } }
                _draw = M.Clamp01(_draw + dt / 0.9f);
            }
            else if (_draw > 0)
            {
                if (_draw > 0.25f && held.Ammo > 0) FireShot(held, _draw);
                _draw = 0;
            }
            return;
        }
        bool auto = _wd.Action == "auto";
        bool trigger = (auto ? Input.IsActionPressed("fire") : Input.IsActionJustPressed("fire")) || DevTrigger;
        DevTrigger = false;
        if (trigger && _cooldown <= 0 && _cycle <= 0)
        {
            if (held.Ammo <= 0) { Audio.Play("dry_fire", -4); _cooldown = 0.3f; if (!auto) StartReload(); return; }
            FireShot(held, 1);
        }
    }

    void FireShot(ItemStack held, float power)
    {
        var w = _wd;
        string ammoId = held.AmmoType ?? w.Ammo.FirstOrDefault();
        var ad = Db.Ammo.TryGetValue(ammoId ?? "", out var a) ? a : new AmmoDef { Energy = 50, Class = 2 };
        held.Ammo--;
        _cooldown = 60f / MathF.Max(1, w.Rpm);
        if (w.Action is "bolt" or "pump" or "lever") _cycle = w.Action == "bolt" ? 0.85f : 0.5f;
        float skill = 1f - Skills.Level("shooting") * 0.04f;
        float spread = w.Spread * (Aiming ? (FirstPerson ? 0.35f : 0.6f) : 1.8f) * (Speed > 0.3f ? 2.2f : 1) * (Crouching ? 0.75f : 1) * skill;
        if (ad.Pellets > 1) spread = MathF.Max(spread, 0.3f);
        var origin = Cam.GlobalPosition + -Cam.GlobalBasis.Z * 0.4f;
        if (!FirstPerson && _held != null) origin = _held.GlobalTransform * WeaponModels.Muzzle(w.Model);
        var aimDir = (AimPoint - origin).Normalized();
        if (FirstPerson) aimDir = -Cam.GlobalBasis.Z;
        var rng = new Rng((uint)Time.GetTicksUsec());
        int pellets = Math.Max(1, ad.Pellets);
        float vel = w.Velocity * (w.IsBow ? 0.45f + 0.55f * power : 1f);
        for (int i = 0; i < pellets; i++)
        {
            float s = (pellets > 1 ? ad.Spread : spread) * MathF.PI / 180f;
            var d = aimDir.Rotated(Cam.GlobalBasis.X.Normalized(), rng.Gauss() * s * 0.5f).Rotated(Cam.GlobalBasis.Y.Normalized(), rng.Gauss() * s * 0.5f).Normalized();
            Ballistics.I.Fire(origin, d, vel, ad.Energy * w.Damage * (w.IsBow ? power : 1), ad.Class, ammoId, this, w.IsBow || w.Kind == "bow", ad.Flare);
        }
        held.Cond = MathF.Max(0, held.Cond - 0.0015f);
        if (held.Cond < 0.25f && rng.Chance(0.08f)) { Toast("Your weapon jammed! Reload to clear it."); held.Ammo = Math.Max(0, held.Ammo); _cycle = 2; }
        // recoil: about a third stays (you bring the gun back down), the rest springs back; less when aimed or crouched
        float steady = (Crouching ? 0.75f : 1f) * (Aiming ? 0.6f : 1f);
        float kick = w.Recoil * 0.035f * steady;   // Mosin (1.2): about 2.4° from the hip
        float kickYaw = (rng.F() - 0.5f) * kick * 0.6f;
        Pitch = Math.Clamp(Pitch + kick * 0.35f, -1.45f, 1.35f); Yaw += kickYaw * 0.4f;
        _kickP += kick * 0.65f; _kickY += kickYaw * 0.6f;
        _recoil += w.Recoil * (Crouching ? 0.7f : 1f);
        _vmKickPos += new Vector3(0, 0.008f, MathF.Min(0.11f, 0.025f + w.Recoil * 0.018f)) * (w.IsBow ? 0.2f : 1f);
        _vmKickRot += new Vector3(MathF.Min(0.22f, kick * 2.2f + 0.03f), 0, (rng.F() - 0.5f) * 0.06f) * (w.IsBow ? 0.2f : 1f);
        if (!w.IsBow && !ad.Flare)
        {
            // at the real muzzle (first person too: the viewmodel sits under the camera), a touch in front of it
            var muzzle = _held != null ? _held.GlobalTransform * WeaponModels.Muzzle(w.Model) : origin;
            Effects.MuzzleFlash(muzzle + aimDir * 0.06f, w.Kind == "pistol" ? 0.7f : w.Kind == "shotgun" ? 1.3f : 1f);
        }
        if (!w.IsBow && w.Noise > 400) GunEcho(w);
        string snd = w.IsBow ? "bow_release" : w.Id == "crossbow" ? "crossbow" : ad.Flare ? "flare" : ammoId == "ammo_22lr" ? "shot_22" : w.Kind == "shotgun" ? "shot_shotgun" : w.Kind == "pistol" ? "shot_pistol" : w.Kind == "smg" ? "shot_smg" : ad.Class >= 4 ? "shot_rifle_big" : "shot_rifle";
        Audio.Play(snd, 0, 0.95f + rng.F() * 0.1f);
        if (w.Action is "bolt") GetTree().CreateTimer(0.35f).Timeout += () => Audio.Play("bolt_cycle", -6);
        if (w.Action is "pump") GetTree().CreateTimer(0.3f).Timeout += () => Audio.Play("pump", -6);
        Ballistics.I.ReportShot(GlobalPosition, this, w.Noise);
        if (!w.IsBow && _held != null) Effects.Puff(origin + aimDir * 0.3f, aimDir, new Color(0.75f, 0.72f, 0.68f), 6, 0.06f);
        Skills.Gain("shooting", 0.4f);
        G.State.Stat("shots");
    }

    /// <summary>The shot rolling back off the hills: a delayed low rumble, later in open country, sooner in thick forest.</summary>
    void GunEcho(WeaponDef w)
    {
        var p = GlobalPosition;
        float forest = Foliage.ForestDensity(G.World, p.X, p.Z);
        float delay = M.Lerp(0.55f, 0.25f, M.Clamp01(forest)) + GD.Randf() * 0.15f;
        float vol = -13f + (w.Kind == "shotgun" || w.Recoil > 1.3f ? 3f : 0f) - (w.Kind == "pistol" ? 5f : 0f) - (Indoors ? 8f : 0f);
        GetTree().CreateTimer(delay).Timeout += () => Audio.Play("shot_roll", vol, 0.92f + GD.Randf() * 0.12f);
    }

    void Melee()
    {
        Audio.Play("knife_cut", -6);
        Rig.Restart("AxeChop"); _action = "AxeChop"; _actionUntil = Time.GetTicksMsec() / 1000.0 + 0.6;
        var from = Center + Facing * 0.3f;
        foreach (var t in Ballistics.I.Targets.ToArray())
        {
            if (t == this || !t.Alive) continue;
            if (t.Center.DistanceTo(from) < t.Radius + 1.2f)
                t.TakeHit(new HitInfo { Damage = 28 * (_wd?.Damage ?? 0.5f), Zone = HitZone.Body, Point = t.Center, Dir = Facing, AmmoClass = 2, Melee = true, Shooter = this });
        }
        // chopping firewood
        if (HeldId == "hatchet") GameWorld.I.TryChop(this);
    }

    public void StartReload()
    {
        var held = HeldStack;
        if (_wd == null || _wd.IsMelee || _wd.IsBow && _wd.Action == "bow" || held == null || _reloading) return;
        string ammo = held.AmmoType ?? _wd.Ammo.FirstOrDefault(a => Inv.Count(a) > 0);
        if (ammo == null || Inv.Count(ammo) <= 0) { Toast("No ammunition for this weapon."); Audio.Play("dry_fire", -6); return; }
        if (held.Ammo >= _wd.Mag && held.AmmoType == ammo) return;
        held.AmmoType = ammo;
        _reloading = true;
        _reloadT = _wd.Action is "pump" or "lever" or "revolver" ? _wd.Reload * Math.Min(_wd.Mag - held.Ammo, Inv.Count(ammo)) * 0.35f + 0.4f : _wd.Reload;
        _reloadT *= 1f - Skills.Level("shooting") * 0.03f;
        _reloadTotal = _reloadT;
        Audio.Play("reload", -4);
    }
    void FinishReload()
    {
        _reloading = false;
        var held = HeldStack; if (held == null || _wd == null) return;
        string ammo = held.AmmoType;
        int need = _wd.Mag - held.Ammo;
        int have = Inv.Count(ammo);
        int take = Math.Min(need, have);
        Inv.Remove(ammo, take);
        held.Ammo += take;
        if (_wd.Action is "bolt" or "pump" or "lever") Audio.Play("bolt_cycle", -6);
    }
    void CycleAmmo()
    {
        var held = HeldStack; if (_wd == null || held == null || _wd.Ammo.Length < 2) return;
        int i = Array.IndexOf(_wd.Ammo, held.AmmoType);
        for (int k = 1; k <= _wd.Ammo.Length; k++)
        {
            string next = _wd.Ammo[(i + k + _wd.Ammo.Length) % _wd.Ammo.Length];
            if (Inv.Count(next) > 0 || next == held.AmmoType)
            {
                if (next == held.AmmoType) return;
                // unload current rounds back into the bag
                if (held.Ammo > 0 && held.AmmoType != null) Inv.Add(held.AmmoType, held.Ammo);
                held.Ammo = 0; held.AmmoType = next;
                Toast($"Ammunition: {Db.Name(next)}");
                StartReload(); return;
            }
        }
        Toast("No other ammunition for this weapon.");
    }

    void UseCaller()
    {
        var item = Db.Item(HeldId);
        if (item?.Tool != "caller") { var c = Inv.FindTool("caller"); if (c == null) return; item = Db.Item(c.Id); }
        if (_cooldown > 0) return;
        _cooldown = 2.5f;
        Audio.Play(item.Id, -2);
        Wildlife.I?.OnCaller(GlobalPosition, item.Calls?.Split(',') ?? Array.Empty<string>());
        Skills.Gain("hunting", 0.2f);
    }

    // ------------------------------------------------------------------ damage
    public float Raycast(Vector3 from, Vector3 dir, float maxD, out HitZone zone)
    {
        var p = GlobalPosition; float h = Crouching ? 1.1f : 1.7f;
        return Ballistics.RaySpheres(from, dir, maxD, new[] { (p + new Vector3(0, h - 0.1f, 0), 0.13f, HitZone.Head), (p + new Vector3(0, h * 0.72f, 0), 0.26f, HitZone.Vitals), (p + new Vector3(0, h * 0.45f, 0), 0.24f, HitZone.Body), (p + new Vector3(0, 0.35f, 0), 0.2f, HitZone.Leg) }, out zone);
    }
    public void TakeHit(HitInfo h)
    {
        float mult = h.Zone switch { HitZone.Head => 2.2f, HitZone.Vitals => 1.3f, HitZone.Leg => 0.6f, _ => 1f };
        float dmg = h.Damage * 0.5f * mult * (1f - Inv.Armor()) * (G.State.DiffHostiles switch { 0 => 0.6f, 2 => 1.3f, _ => 1f });
        Damage(dmg, h.Melee ? "attack" : "gunshot");
        if (dmg > 12) G.State.P.Bleeding = MathF.Min(1, G.State.P.Bleeding + dmg / 80f);
        if (h.Zone == HitZone.Leg) G.State.P.Injury = MathF.Min(1, G.State.P.Injury + 0.3f);
    }
    public event Action<float, string> Hurt;
    public void Damage(float amt, string why)
    {
        if (Dead) return;
        G.State.P.Health -= amt;
        Hurt?.Invoke(amt, why);
        Audio.Play("hurt", -4, 0.9f + GD.Randf() * 0.2f);
        if (G.State.P.Health <= 0) Die(why);
    }
    public event Action<string> Died;
    void Die(string why)
    {
        Dead = true; G.State.P.Health = 0;
        Rig.Upper(null); Rig.Play("DeathForward");
        FirstPerson = false; Rig.Visible = true;
        Died?.Invoke(why);
    }
    public void Revive() { Dead = false; Rig.Play("Idle"); }
}

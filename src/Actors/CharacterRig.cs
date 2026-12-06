using System;
using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>
/// A BadCharacters body driven by the shared clip library (assets/characters/anims.glb).
/// Two layers: a full-body base (locomotion and actions) and an upper-body override (aiming, fishing...)
/// blended with a bone filter, plus an aim modifier that bends the spine toward the look pitch.
/// </summary>
public partial class CharacterRig : Node3D
{
    public static readonly string[] BaseClips =
    {
        "Idle", "Walk", "Run", "Sprint", "Jump", "Fall", "FallLand", "Crouch", "CrouchWalk", "WalkBackward", "StrafeLeft", "StrafeRight",
        "SitGround", "SitIdle", "Sleep", "Talk", "CrossArms", "Listen", "HandsInPockets", "IdleTired", "WarmHands", "AxeChop", "FishCast", "FishIdle", "FishReel",
        "SearchLow", "StirPot", "BandageArm", "Drink", "Eat", "DeathForward", "DeathBackward", "DeathCrumple", "HitTorsoFront", "HitTorsoBack", "Surrender",
        "SurrenderKneelIdle", "Swim", "Point", "Wave", "CatchBreath", "LeanWall", "Craft", "ShovelDig", "Hammer", "CarryBagWalk", "WalkInjured", "Stretch",
        "Yawn", "CheckWatch", "ScratchHead", "Shrug", "RifleAim", "RifleReady", "BowShoot",
    };
    public static readonly string[] UpperClips = { "RifleAim", "RifleReady", "BowShoot", "FishIdle", "FishReel", "FishCast", "Point", "Drink", "Eat", "Wave", "SearchLow" };
    static readonly HashSet<string> Looping = new()
    {
        "Idle", "Walk", "Run", "Sprint", "Crouch", "CrouchWalk", "WalkBackward", "StrafeLeft", "StrafeRight", "RifleAim", "RifleReady", "SitGround", "SitIdle",
        "Sleep", "Talk", "CrossArms", "Listen", "HandsInPockets", "IdleTired", "WarmHands", "AxeChop", "FishIdle", "FishReel", "SearchLow", "StirPot", "Swim",
        "LeanWall", "Craft", "ShovelDig", "Hammer", "CarryBagWalk", "WalkInjured", "SurrenderKneelIdle", "Fall",
    };
    static readonly string[] UpperBones = { "Spine", "Chest", "UpperChest", "Neck", "Head", "LeftShoulder", "LeftUpperArm", "LeftLowerArm", "LeftHand", "LeftThumbProximal", "RightShoulder", "RightUpperArm", "RightLowerArm", "RightHand", "RightThumbProximal" };
    /// <summary>Forward speed (m/s) each locomotion clip was authored for.</summary>
    public static readonly Dictionary<string, float> ClipSpeed = new() { ["Walk"] = 1.45f, ["Run"] = 3.6f, ["Sprint"] = 5.6f, ["CrouchWalk"] = 1.1f, ["WalkBackward"] = 1.2f, ["StrafeLeft"] = 1.4f, ["StrafeRight"] = 1.4f, ["CarryBagWalk"] = 1.3f, ["WalkInjured"] = 0.9f, ["Swim"] = 1.2f };

    static AnimationLibrary _lib;
    public Skeleton3D Skel;
    public AnimationPlayer Player;
    public AnimationTree Tree;
    public AimModifier Aim;
    public string Current = "";
    public string CurrentUpper = "";
    float _upperW, _upperTarget;
    Node3D _body;
    public MeshInstance3D Mesh;

    static AnimationLibrary Library()
    {
        if (_lib != null) return _lib;
        var scene = GD.Load<PackedScene>("res://assets/characters/anims.glb").Instantiate();
        var ap = scene.GetNode<AnimationPlayer>("AnimationPlayer");
        _lib = new AnimationLibrary();
        foreach (var name in ap.GetAnimationList())
        {
            var a = ap.GetAnimation(name);
            a.LoopMode = Looping.Contains(name) ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
            _lib.AddAnimation(name, a);
        }
        scene.QueueFree();
        return _lib;
    }

    public static CharacterRig Create(string glb)
    {
        var rig = new CharacterRig { Name = "Rig" };
        var ps = GD.Load<PackedScene>(glb);
        rig._body = ps.Instantiate<Node3D>();
        rig.AddChild(rig._body);
        rig.Skel = rig._body.GetNode<Skeleton3D>("Skeleton3D");
        foreach (var c in rig.Skel.GetChildren()) if (c is MeshInstance3D mi) rig.Mesh = mi;
        rig.Player = new AnimationPlayer { Name = "Anim" };
        rig._body.AddChild(rig.Player);
        rig.Player.AddAnimationLibrary("", Library());
        rig.BuildTree();
        rig.Aim = new AimModifier { Name = "Aim" };
        rig.Skel.AddChild(rig.Aim);
        return rig;
    }

    void BuildTree()
    {
        var bt = new AnimationNodeBlendTree();
        var baseT = new AnimationNodeTransition { XfadeTime = 0.22f };
        foreach (var c in BaseClips) { baseT.AddInput(c); }
        bt.AddNode("base", baseT);
        for (int i = 0; i < BaseClips.Length; i++)
        {
            var an = new AnimationNodeAnimation { Animation = BaseClips[i] };
            bt.AddNode("b_" + BaseClips[i], an);
            bt.ConnectNode("base", i, "b_" + BaseClips[i]);
        }
        var speed = new AnimationNodeTimeScale();
        bt.AddNode("speed", speed);
        bt.ConnectNode("speed", 0, "base");
        var upT = new AnimationNodeTransition { XfadeTime = 0.18f };
        foreach (var c in UpperClips) upT.AddInput(c);
        bt.AddNode("upper", upT);
        for (int i = 0; i < UpperClips.Length; i++)
        {
            bt.AddNode("u_" + UpperClips[i], new AnimationNodeAnimation { Animation = UpperClips[i] });
            bt.ConnectNode("upper", i, "u_" + UpperClips[i]);
        }
        var blend = new AnimationNodeBlend2 { FilterEnabled = true };
        foreach (var b in UpperBones) blend.SetFilterPath("Skeleton3D:" + b, true);
        bt.AddNode("layer", blend);
        bt.ConnectNode("layer", 0, "speed");
        bt.ConnectNode("layer", 1, "upper");
        bt.ConnectNode("output", 0, "layer");
        Tree = new AnimationTree { TreeRoot = bt, Name = "Tree" };
        _body.AddChild(Tree);
        Tree.AnimPlayer = Tree.GetPathTo(Player);
        Tree.Set("parameters/speed/scale", 1.0f);
        Tree.Active = true;
        Play("Idle");
    }

    /// <summary>Switch the full-body clip (cross-faded). Speed scales playback (match locomotion to velocity).</summary>
    public void Play(string clip, float speed = 1f)
    {
        if (Tree == null) return;
        if (clip != Current)
        {
            Tree.Set("parameters/base/transition_request", clip);
            Current = clip;
        }
        Tree.Set("parameters/speed/scale", speed);
    }
    /// <summary>Restart a one-shot clip even if it's already current.</summary>
    public void Restart(string clip)
    {
        Current = "";
        Tree.Set("parameters/base/transition_request", clip == "Idle" ? "Walk" : "Idle");
        Play(clip);
    }

    /// <summary>Upper-body override, or null to release it.</summary>
    public void Upper(string clip)
    {
        if (clip == null) { _upperTarget = 0; return; }
        _upperTarget = 1;
        if (clip != CurrentUpper) { Tree.Set("parameters/upper/transition_request", clip); CurrentUpper = clip; }
    }

    public override void _Process(double delta)
    {
        _upperW = M.Approach(_upperW, _upperTarget, (float)delta * 6f);
        Tree?.Set("parameters/layer/blend_amount", _upperW);
    }

    public Node3D Socket(string name) => FindChild(name, true, false) as Node3D;

    /// <summary>Attach a node (weapon, tool) to a socket, replacing whatever was there.</summary>
    public void Attach(string socket, Node3D item)
    {
        var s = Socket(socket);
        if (s == null) { GD.PushWarning($"[Rig] no socket {socket}"); return; }
        foreach (var c in s.GetChildren()) if (c is Node3D n && n.Name.ToString().StartsWith("Held")) n.QueueFree();
        if (item == null) return;
        item.Name = "Held" + item.Name;
        s.AddChild(item);
    }

    // ------------------------------------------------------------------ holding weapons (both hands, IK)
    public Node3D Held; string _heldModel; string _heldKind;
    /// <summary>World direction the weapon should point (aim), and 0..1 how raised it is (0 = carried at the ready).</summary>
    public Vector3 AimDir = Vector3.Forward; public float Raise;
    TwoBoneIK3D _ik; Node3D _tgtR, _tgtL, _poleR, _poleL;
    int _bShoulderR = -2, _bShoulderL, _bChest;

    /// <summary>Hold a BadGun weapon with both hands: butt in the right shoulder pocket (SOCKET_Shoulder), right hand on
    /// the grip (origin), left hand on SOCKET_Hand_Support. Pistols are held out two-handed; bows in the left hand.</summary>
    public void Hold(Node3D weapon, string model, string kind)
    {
        if (Held != null && IsInstanceValid(Held)) Held.QueueFree();
        Held = weapon; _heldModel = model; _heldKind = kind;
        if (weapon == null) { if (_ik != null) _ik.Active = false; return; }
        AddChild(weapon);
        weapon.TopLevel = true;
        if (_ik == null)
        {
            _tgtR = new Node3D { Name = "IkR", TopLevel = true }; _tgtL = new Node3D { Name = "IkL", TopLevel = true };
            _poleR = new Node3D { Name = "PoleR", TopLevel = true }; _poleL = new Node3D { Name = "PoleL", TopLevel = true };
            AddChild(_tgtR); AddChild(_tgtL); AddChild(_poleR); AddChild(_poleL);
            // the hold is computed inside the skeleton update (after AnimationTree + AimModifier, before the IK), so it
            // always reads this frame's final spine pose; reading bones from _Process alternated between the
            // animated and the aimed pose and made the weapon twitch
            Skel.AddChild(new HoldModifier { Name = "Hold", Rig = this });
            _ik = new TwoBoneIK3D { Name = "ArmsIK" };
            Skel.AddChild(_ik);
            _ik.SettingCount = 2;
            _ik.SetRootBoneName(0, "RightUpperArm"); _ik.SetMiddleBoneName(0, "RightLowerArm"); _ik.SetEndBoneName(0, "RightHand");
            _ik.SetRootBoneName(1, "LeftUpperArm"); _ik.SetMiddleBoneName(1, "LeftLowerArm"); _ik.SetEndBoneName(1, "LeftHand");
            _ik.SetTargetNode(0, _ik.GetPathTo(_tgtR)); _ik.SetTargetNode(1, _ik.GetPathTo(_tgtL));
            _ik.SetPoleNode(0, _ik.GetPathTo(_poleR)); _ik.SetPoleNode(1, _ik.GetPathTo(_poleL));
        }
        _ik.Active = true;
    }

    Vector3 BoneWorld(int b) => Skel.GlobalTransform * Skel.GetBoneGlobalPose(b).Origin;

    Vector3 _aimS;
    internal void UpdateHold(float dt)
    {
        if (Held == null || !IsInstanceValid(Held) || !Visible) return;
        if (_bShoulderR == -2) { _bShoulderR = Skel.FindBone("RightUpperArm"); _bShoulderL = Skel.FindBone("LeftUpperArm"); _bChest = Skel.FindBone("UpperChest"); }
        if (_bShoulderR < 0) return;
        var gb = GlobalBasis.Orthonormalized();
        var fwd = gb.Z; var right = -gb.X; var up = Vector3.Up;   // BadCharacters face +Z, their left is +X
        var shR = BoneWorld(_bShoulderR); var shL = BoneWorld(_bShoulderL); var chest = BoneWorld(_bChest);
        var aimRaw = AimDir.LengthSquared() > 0.01f ? AimDir.Normalized() : fwd;
        // light smoothing: the aim ray can jump between near and far hits (grass, branches)
        var aimL = _aimS.Lerp(aimRaw, M.Clamp01(dt * 30f));
        _aimS = _aimS.LengthSquared() < 0.5f || aimL.LengthSquared() < 0.01f ? aimRaw : aimL.Normalized();   // (Lerp: Slerp throws on near-parallel or opposite vectors)
        var aim = _aimS;
        Basis wb; Vector3 origin;
        if (_heldKind == "bow")
        {
            // bow held out in the left hand, string hand drawn back to the right cheek
            var dir = fwd.Lerp(aim, Raise).Normalized();
            if (Raise < 0.5f) dir = (dir - up * 0.6f).Normalized();
            wb = Basis.LookingAt(-dir, up); // weapon +Z = dir
            origin = shL + dir * (0.35f + 0.25f * Raise) - up * (0.05f + 0.25f * (1 - Raise));
            _tgtL.GlobalPosition = origin; _tgtR.GlobalPosition = Raise > 0.5f ? shR + dir * 0.08f + up * 0.12f : origin + dir * 0.05f - right * 0.05f;
        }
        else
        {
            bool pistol = _heldKind is "pistol";
            var ready = (fwd - up * (pistol ? 1.1f : 0.45f) - right * (pistol ? 0f : 0.2f)).Normalized();
            var dir = ready.Lerp(aim, M.SmoothStep(0, 1, Raise)).Normalized();
            wb = Basis.LookingAt(-dir, up);
            // roll a rifle carried at the ready a little so it lies across the body
            if (!pistol) wb = wb.Rotated(dir, -0.35f * (1 - Raise));
            if (pistol)
            {
                var gripAt = chest.Lerp(shR, 0.35f) + dir * (0.32f + 0.18f * Raise) - up * 0.06f;
                origin = gripAt;
            }
            else
            {
                var shoulderLocal = WeaponModels.Socket(_heldModel, "SOCKET_Shoulder") ?? new Vector3(0, 0, -0.3f);
                // butt stays near the shoulder; at low ready it drops a little and the muzzle points at the ground ahead
                var pocket = shR + fwd * (0.06f + 0.06f * (1 - Raise)) - right * 0.07f - up * (0.04f + 0.14f * (1 - Raise));
                origin = pocket - wb * shoulderLocal;
            }
            var support = WeaponModels.Socket(_heldModel, "SOCKET_Hand_Support") ?? new Vector3(0, 0.02f, pistol ? 0.01f : 0.4f);
            _tgtR.GlobalPosition = origin;
            _tgtL.GlobalPosition = origin + wb * (pistol ? support + new Vector3(0.025f, -0.02f, 0.01f) : support);
        }
        Held.GlobalTransform = new Transform3D(wb, origin);
        // elbows down and out
        _poleR.GlobalPosition = shR + right * 0.5f - up * 0.6f;
        _poleL.GlobalPosition = shL - right * 0.5f - up * 0.6f;
    }

    public void SetActive(bool on)
    {
        if (Tree != null) Tree.Active = on;
    }
}

/// <summary>Places the held weapon and the hand IK targets from the current (animated + aimed) skeleton pose.</summary>
public partial class HoldModifier : SkeletonModifier3D
{
    public CharacterRig Rig;
    public override void _ProcessModificationWithDelta(double delta) { if (Rig != null) Rig.UpdateHold((float)delta); }
}

/// <summary>Bends spine and chest toward the look pitch (and a bit of yaw) after animation.</summary>
public partial class AimModifier : SkeletonModifier3D
{
    public float Pitch, Yaw, Weight;
    int _spine = -2, _chest, _upper, _neck;
    public override void _ProcessModificationWithDelta(double delta)
    {
        var sk = GetSkeleton();
        if (sk == null || Weight < 0.01f) return;
        if (_spine == -2) { _spine = sk.FindBone("Spine"); _chest = sk.FindBone("Chest"); _upper = sk.FindBone("UpperChest"); _neck = sk.FindBone("Neck"); }
        if (_spine < 0) return;
        // bones carry identity rest rotations, so a world-axis rotation is a local delta (the BadCharacters contract)
        var q = new Quaternion(Vector3.Right, -Pitch * Weight / 3f) * new Quaternion(Vector3.Up, Yaw * Weight / 3f);
        foreach (int b in new[] { _spine, _chest, _upper })
        {
            if (b < 0) continue;
            sk.SetBonePoseRotation(b, q * sk.GetBonePoseRotation(b));
        }
    }
}

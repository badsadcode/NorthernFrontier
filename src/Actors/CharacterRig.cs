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

    public void SetActive(bool on)
    {
        if (Tree != null) Tree.Active = on;
    }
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

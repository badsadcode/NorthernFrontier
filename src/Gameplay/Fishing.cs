using System;
using System.Linq;
using Godot;

namespace NF;

/// <summary>
/// Fishing: cast with LMB, watch the float, strike when it dips (LMB), then fight the fish:
/// hold LMB to reel (raises line tension), release to ease off. Too much tension snaps the line,
/// too little for too long and the fish throws the hook. Ice fishing needs an auger in winter.
/// </summary>
public partial class Fishing : Node3D
{
    public static Fishing I;
    public enum Phase { Idle, Waiting, Bite, Fight }
    public Phase State = Phase.Idle;
    public bool Active => State != Phase.Idle;
    public float Tension, Distance, Slack; public FishDef Fish; public float FishWeight;
    MeshInstance3D _bobber; MeshInstance3D _line; ImmediateMesh _lineMesh;
    Vector3 _spot; float _wait, _biteT, _surge, _surgeT; string _bait; string _water;
    Rng _r = new(12345);

    public override void _Ready()
    {
        I = this;
        var k = new MeshKit();
        k.Blob(Vector3.Zero, new Vector3(0.05f, 0.07f, 0.05f), new Color("#d83020"), 3, 0.05f);
        k.Blob(new Vector3(0, 0.05f, 0), new Vector3(0.03f, 0.03f, 0.03f), new Color("#f0f0e8"), 4, 0.05f);
        _bobber = new MeshInstance3D { Mesh = k.ToMesh(null, new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true }), Visible = false };
        AddChild(_bobber);
        _lineMesh = new ImmediateMesh();
        _line = new MeshInstance3D { Mesh = _lineMesh, MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.9f, 0.9f, 0.85f, 0.7f), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(_line);
    }

    public void Cast()
    {
        var P = Player.I; var W = G.World;
        if (State == Phase.Bite) { Strike(); return; }
        if (State != Phase.Idle) return;
        var rod = Inv.FindTool("rod"); if (rod == null) return;
        bool frozen = GameWorld.I.Water.Frozen;
        Vector3 spot;
        if (frozen)
        {
            if (!Inv.HasTool("ice_auger")) { GameWorld.I.Notify("The water is frozen. You need an ice auger.", false); return; }
            spot = P.GlobalPosition + P.Facing * 1.2f;
            if (W.WaterLevel(spot.X, spot.Z) <= WorldMap.NoWater + 1 || W.WaterDepth(spot.X, spot.Z) < 0.8f) { GameWorld.I.Notify("Stand on the ice above deeper water to drill a hole.", false); return; }
            GameWorld.I.PassTime(10); Audio.Play("saw", -6);
        }
        else
        {
            var aim = P.AimPoint;
            var fwd = (aim - P.GlobalPosition); fwd.Y = 0;
            float dist = Math.Clamp(fwd.Length(), 4, 22); fwd = fwd.Normalized();
            spot = Vector3.Zero; bool found = false;
            for (float d = dist; d >= 3; d -= 1.5f)
            {
                var p = P.GlobalPosition + fwd * d;
                if (W.WaterLevel(p.X, p.Z) > WorldMap.NoWater + 1 && W.WaterDepth(p.X, p.Z) > 0.5f) { spot = p; found = true; break; }
            }
            if (!found) { GameWorld.I.Notify("Cast toward open water.", false); return; }
        }
        float wl = W.WaterLevel(spot.X, spot.Z);
        _spot = new Vector3(spot.X, wl, spot.Z);
        _water = WaterType(spot);
        _bait = Inv.Count("lure_spinner") > 0 && P.Facing.Dot(Vector3.Forward) > -2 && _r.Chance(0.5f) ? "spinner" : Inv.Count("bait_worms") > 0 ? "worm" : Inv.Count("lure_fly") > 0 ? "fly" : Inv.Count("lure_spinner") > 0 ? "spinner" : "bare";
        Fish = PickFish();
        float mult = BiteMultiplier();
        _wait = _r.Range(6, 28) / mult;
        State = Phase.Waiting;
        _bobber.Visible = true; _bobber.GlobalPosition = _spot;
        Audio.Play("cast", -4);
        Audio.Play3D("fish_splash", _spot, -14);
        P.Act("FishCast", 1.2f);
    }

    string WaterType(Vector3 p)
    {
        var W = G.World;
        foreach (var l in W.Lakes) if (WorldGen.LakeR(l, p.X, p.Z) < 1.1f) return l.Main || W.RegionAt(p.X, p.Z) is RegionId.NorthernTundra or RegionId.EasternHighlands ? (W.RegionAt(p.X, p.Z) is RegionId.NorthernTundra or RegionId.EasternHighlands ? "cold" : "lake") : "lake";
        foreach (var r in W.Rivers) foreach (var q in r.Pts) if (MathF.Abs(q.x - p.X) < 40 && MathF.Abs(q.z - p.Z) < 40) return q.width > 22 ? "bigriver" : "river";
        return "lake";
    }

    FishDef PickFish()
    {
        var opts = Db.Fish.Values.Where(f => f.Water == _water || (_water == "bigriver" && f.Water == "river") || (_water == "cold" && f.Water == "lake") || (_water == "lake" && f.Water == "cold" && _r.Chance(0.2f))).ToList();
        if (opts.Count == 0) opts = Db.Fish.Values.Where(f => f.Water == "lake").ToList();
        var weighted = opts.Select(f => (f, (f.Baits.Contains(_bait) ? 3f : 0.6f) * (f.Rare ? 0.12f : 1f))).ToList();
        return _r.Weighted(weighted);
    }

    float BiteMultiplier()
    {
        float h = G.State.HourF;
        float m = 1f + Skills.Level("fishing") * 0.06f;
        if (h is > 4 and < 9 or > 18 and < 22) m *= 1.6f;
        var sky = GameWorld.I.Sky;
        m *= 1f + sky.Now.Cloud * 0.4f;
        if (sky.Now.Wind > 0.7f) m *= 0.7f;
        if (_bait == "bare") m *= 0.35f;
        if (Inv.FindTool("rod")?.Id == "rod_good") m *= 1.25f;
        if (GameWorld.I.Water.Frozen) m *= 0.8f;
        return m;
    }

    void Strike()
    {
        State = Phase.Fight;
        float t = _r.F();
        FishWeight = MathF.Round(M.Lerp(Fish.WMin, Fish.WMax, t * t * t), 2);
        Distance = 1f; Tension = 0.35f; Slack = 0;
        Audio.Play("reel", -4);
        // consume bait
        if (_bait == "worm") Inv.Remove("bait_worms"); else if (_bait == "fly" && _r.Chance(0.3f)) Inv.Remove("lure_fly"); else if (_bait == "spinner" && _r.Chance(0.08f)) Inv.Remove("lure_spinner");
    }

    public void Cancel()
    {
        State = Phase.Idle; _bobber.Visible = false; _lineMesh.ClearSurfaces();
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var P = Player.I;
        if (State == Phase.Idle || P == null) return;
        if (Db.Item(P.HeldId)?.Tool != "rod" || P.Swimming || P.GlobalPosition.DistanceTo(_spot) > 30) { Cancel(); return; }
        if (Input.IsActionJustPressed("aim")) { Cancel(); return; }
        float t = (float)Time.GetTicksMsec() / 1000f;
        var bob = _spot + new Vector3(0, MathF.Sin(t * 2) * 0.02f, 0);
        switch (State)
        {
            case Phase.Waiting:
                _wait -= dt;
                if (_wait <= 0) { State = Phase.Bite; _biteT = 1.4f; Audio.Play3D("fish_bite", _spot, -2); }
                break;
            case Phase.Bite:
                _biteT -= dt; bob.Y -= 0.12f;
                if (Input.IsActionJustPressed("fire")) Strike();
                else if (_biteT <= 0) { State = Phase.Waiting; _wait = _r.Range(5, 18) / BiteMultiplier(); GameWorld.I.Notify("Missed the bite.", false); }
                break;
            case Phase.Fight:
                {
                    float strength = Fish.Fight * (0.6f + FishWeight / MathF.Max(1, Fish.WMax) * 0.8f) * (1f - Skills.Level("fishing") * 0.04f);
                    float rodPow = Db.Item(Inv.FindTool("rod")?.Id)?.Power ?? 1;
                    _surgeT -= dt;
                    if (_surgeT <= 0) { _surgeT = _r.Range(0.6f, 2.2f); _surge = _r.Chance(0.4f) ? _r.Range(0.4f, 1f) * strength : 0; if (_surge > 0) Audio.Play3D("fish_splash", _spot, -8); }
                    bool reel = Input.IsActionPressed("fire");
                    Tension += ((reel ? 0.45f : -0.55f) + _surge * 0.8f - 0.05f) * dt * (1.3f / rodPow);
                    Tension = Math.Clamp(Tension, 0, 1.2f);
                    if (reel && Tension < 0.9f) Distance -= dt * 0.13f * rodPow / MathF.Max(0.4f, strength);
                    Distance = MathF.Min(1.2f, Distance + _surge * dt * 0.05f);
                    Slack = Tension < 0.12f ? Slack + dt : 0;
                    if (reel && _r.Chance(dt * 4)) Audio.Play("reel", -12);
                    if (Tension >= 1f) { GameWorld.I.Notify("Snap! The line broke.", false); Audio.Play("line_tension", 0); Cancel(); P.Act("Shrug", 1.5f); return; }
                    if (Slack > 3f) { GameWorld.I.Notify("The fish threw the hook.", false); Cancel(); return; }
                    if (Distance <= 0) { Land(); return; }
                    bob = _spot.Lerp(P.GlobalPosition + P.Facing * 1.2f, 1 - Distance) + new Vector3(MathF.Sin(t * 7) * 0.2f * _surge, -0.05f, 0);
                    bob.Y = G.World.WaterLevel(bob.X, bob.Z) > WorldMap.NoWater + 1 ? G.World.WaterLevel(bob.X, bob.Z) - 0.05f : bob.Y;
                    break;
                }
        }
        _bobber.GlobalPosition = bob;
        // line from rod tip
        var tip = P.Cam.GlobalPosition + P.Cam.GlobalBasis * new Vector3(0.6f, 0.9f, -1.8f);
        if (!P.FirstPerson) tip = P.GlobalPosition + P.Facing * 1.6f + new Vector3(0, 2.6f, 0);
        _lineMesh.ClearSurfaces();
        _lineMesh.SurfaceBegin(Mesh.PrimitiveType.LineStrip);
        for (int i = 0; i <= 10; i++)
        {
            float u = i / 10f; var p = tip.Lerp(bob, u); p.Y -= MathF.Sin(u * MathF.PI) * (State == Phase.Fight ? 0.2f * (1 - Tension) : 0.6f);
            _lineMesh.SurfaceAddVertex(p);
        }
        _lineMesh.SurfaceEnd();
    }

    void Land()
    {
        var f = Fish;
        Inv.Add(f.Item, 1, 1f, FishWeight);
        G.State.Catches.TryGetValue(f.Id, out int n); G.State.Catches[f.Id] = n + 1;
        Skills.Gain("fishing", 3 + FishWeight);
        string rec = "";
        var best = G.State.Trophies.Where(t => t.Species == "fish_" + f.Id).OrderByDescending(t => t.Weight).FirstOrDefault();
        if (best == null || FishWeight > best.Weight)
        {
            G.State.Trophies.RemoveAll(t => t.Species == "fish_" + f.Id);
            G.State.Trophies.Add(new TrophyRecord { Id = "fish_" + f.Id, Species = "fish_" + f.Id, Weight = FishWeight, Score = FishWeight, When = G.State.Minutes, Where = RegionInfo.Get(G.World.RegionAt(_spot.X, _spot.Z)).Name, Medal = FishWeight > f.WMax * 0.75f ? "Gold" : FishWeight > f.WMax * 0.5f ? "Silver" : "" });
            rec = " A personal record!";
        }
        GameWorld.I.Notify($"Caught a {f.Name}: {FishWeight:0.00} kg.{rec}", rec != "");
        if (f.Rare) G.State.Log($"Landed a taimen of {FishWeight:0.0} kg. The old men in Belaya Rechka will never believe it.", "trophy");
        Audio.Play("fish_splash", -4);
        GameWorld.I.OnCatch(f, FishWeight);
        Cancel();
    }
}

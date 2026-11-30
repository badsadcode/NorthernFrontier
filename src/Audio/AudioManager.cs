using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace NF;

/// <summary>
/// Voice pools for one-shots, crossfaded ambience beds driven by <see cref="Audio.Ambience"/>, random wildlife
/// and settlement sounds around the listener, delayed thunder, and the sparse generative music.
/// </summary>
public partial class AudioManager : Node
{
    const int Voices3D = 28, Voices2D = 10;
    readonly List<AudioStreamPlayer3D> _p3 = new();
    readonly List<AudioStreamPlayer> _p2 = new();
    readonly ulong[] _started3 = new ulong[Voices3D];
    readonly ulong[] _started2 = new ulong[Voices2D];
    Node3D _root3;

    // ambience beds
    class Bed { public AudioStreamPlayer P; public float Vol; public float Target; }
    readonly Dictionary<string, Bed> _beds = new();
    static readonly string[] BedIds = { "amb_wind", "amb_trees", "amb_rain", "amb_rain_in", "amb_blizzard", "amb_river", "amb_lake", "amb_insects", "amb_room", "amb_town", "fire_loop" };

    readonly Random _r = new(77);
    float _birdTimer = 2, _nightTimer = 20, _townTimer = 5, _crowTimer = 30;
    float _gust, _gustTarget = 0.5f, _gustTimer;
    readonly List<(double at, float dist)> _thunder = new();
    double _clock;

    // music
    AudioStreamPlayer _music;
    float _musicTimer, _musicFade;
    Task<float[]> _musicJob;
    bool _musicPlaying;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _root3 = new Node3D { Name = "Voices3D" };
        AddChild(_root3);
        for (int i = 0; i < Voices3D; i++)
        {
            var p = new AudioStreamPlayer3D { Bus = "Sfx", AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance, DopplerTracking = AudioStreamPlayer3D.DopplerTrackingEnum.Disabled };
            _root3.AddChild(p); _p3.Add(p);
        }
        for (int i = 0; i < Voices2D; i++) { var p = new AudioStreamPlayer { Bus = "Sfx" }; AddChild(p); _p2.Add(p); }
        foreach (var id in BedIds)
        {
            var s = SoundBank.Get(id);
            if (s == null) continue;
            var p = new AudioStreamPlayer { Stream = s, Bus = "Ambience", VolumeDb = -80, Name = "Bed_" + id };
            AddChild(p);
            p.Play((float)_r.NextDouble() * (float)s.GetLength());
            _beds[id] = new Bed { P = p };
        }
        _music = new AudioStreamPlayer { Bus = "Music", Name = "Music", VolumeDb = -80 };
        AddChild(_music);
        _music.Finished += () => { _musicPlaying = false; _musicTimer = RandRange(150, 420); };
        _musicTimer = RandRange(45, 120);
    }

    float RandRange(float a, float b) => a + (float)_r.NextDouble() * (b - a);
    bool Chance(float p) => _r.NextDouble() < p;

    static (float unit, float max) Range(string id)
    {
        if (id.StartsWith("shot_") || id == "distant_shot" || id == "thunder" || id == "train_horn_far") return (60, 3000);
        if (id.StartsWith("call_") || id == "crow" || id == "owl" || id == "eagle_cry" || id == "dog_bark") return (18, 900);
        if (id.StartsWith("impact_") || id == "ricochet") return (6, 250);
        if (id.StartsWith("step_")) return (3, 40);
        if (id == "bird") return (8, 160);
        return (4, 90);
    }

    public void Play3D(string id, Vector3 pos, float db, float pitch, float maxDistance)
    {
        var s = SoundBank.Get(id); if (s == null || _p3.Count == 0) return;
        int idx = -1; ulong oldest = ulong.MaxValue; int oi = 0;
        for (int i = 0; i < _p3.Count; i++)
        {
            if (!_p3[i].Playing) { idx = i; break; }
            if (_started3[i] < oldest) { oldest = _started3[i]; oi = i; }
        }
        if (idx < 0) idx = oi;
        var p = _p3[idx];
        var (unit, max) = Range(id);
        p.Stream = s; p.GlobalPosition = pos; p.VolumeDb = db; p.UnitSize = unit; p.MaxDistance = maxDistance > 0 ? maxDistance : max;
        p.PitchScale = Mathf.Clamp(pitch * (0.96f + (float)_r.NextDouble() * 0.08f), 0.2f, 4f);
        p.Bus = "Sfx";
        p.Play();
        _started3[idx] = Time.GetTicksMsec();
    }

    public void Play2D(string id, float db, float pitch)
    {
        var s = SoundBank.Get(id); if (s == null || _p2.Count == 0) return;
        int idx = -1; ulong oldest = ulong.MaxValue; int oi = 0;
        for (int i = 0; i < _p2.Count; i++)
        {
            if (!_p2[i].Playing) { idx = i; break; }
            if (_started2[i] < oldest) { oldest = _started2[i]; oi = i; }
        }
        if (idx < 0) idx = oi;
        var p = _p2[idx];
        p.Stream = s; p.VolumeDb = db;
        p.PitchScale = Mathf.Clamp(pitch * (id.StartsWith("ui_") ? 1f : 0.97f + (float)_r.NextDouble() * 0.06f), 0.2f, 4f);
        p.Bus = id.StartsWith("ui_") || id is "journal" or "map_open" or "level_up" or "discovery" ? "Ui" : "Sfx";
        p.Play();
        _started2[idx] = Time.GetTicksMsec();
    }

    public void QueueThunder(float dist) => _thunder.Add((_clock + dist / 340.0, dist));

    public void OnMusicToggled(bool on)
    {
        if (!on) _musicFade = -1;
        else if (!_musicPlaying) _musicTimer = RandRange(20, 60);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _clock += delta;
        var a = Audio.Ambience;
        UpdateBeds(a, dt);
        RandomLife(a, dt);
        // thunder
        for (int i = _thunder.Count - 1; i >= 0; i--)
        {
            if (_clock < _thunder[i].at) continue;
            float d = _thunder[i].dist;
            float db = Mathf.Lerp(0, -16, Mathf.Clamp(d / 3000f, 0, 1)) - (a.Indoors ? 6 : 0);
            Play2D("thunder", db, d > 1500 ? 0.75f : 0.95f);
            _thunder.RemoveAt(i);
        }
        UpdateMusic(a, dt);
    }

    void SetBed(string id, float target) { if (_beds.TryGetValue(id, out var b)) b.Target = Mathf.Clamp(target, 0, 1); }

    void UpdateBeds(AmbienceParams a, float dt)
    {
        // gusts: wander toward random targets
        _gustTimer -= dt;
        if (_gustTimer <= 0) { _gustTimer = RandRange(2, 7); _gustTarget = RandRange(0.35f, 1f); }
        _gust = Mathf.MoveToward(_gust, _gustTarget, dt * 0.25f);
        float inside = a.Indoors ? 0.25f : 1f;
        float open = 1f - Mathf.Clamp(a.Forest, 0, 1) * 0.6f;
        float wind = Mathf.Clamp(a.Wind, 0, 1);
        SetBed("amb_wind", (0.12f + wind * 0.75f) * open * _gust * inside * (1 - a.Snow * 0.6f));
        SetBed("amb_trees", Mathf.Clamp(a.Forest, 0, 1) * (0.15f + wind * 0.7f) * (0.6f + 0.4f * _gust) * inside * (a.Season == 2 ? 0.5f : 1f));
        SetBed("amb_rain", a.Indoors ? 0 : Mathf.Clamp(a.Rain, 0, 1) * 0.85f);
        SetBed("amb_rain_in", a.Indoors ? Mathf.Clamp(a.Rain, 0, 1) * 0.8f : 0);
        SetBed("amb_blizzard", Mathf.Clamp(a.Snow * a.Wind * 1.3f, 0, 1) * inside);
        SetBed("amb_river", Mathf.Clamp(a.River, 0, 1) * 0.8f * inside);
        SetBed("amb_lake", Mathf.Clamp(a.Lake, 0, 1) * 0.6f * inside * (a.Season == 2 ? 0.1f : 1f));
        bool insectTime = a.Season == 0 || (a.Season == 3 && a.Hour > 12);
        SetBed("amb_insects", insectTime ? Mathf.Clamp(a.Night * 1.2f, 0, 1) * 0.35f * (1 - a.Rain) * inside * (1 - wind * 0.7f) : 0);
        SetBed("amb_room", a.Indoors ? 0.5f : 0);
        SetBed("amb_town", a.InTown ? 0.45f * (1 - a.Night * 0.6f) * inside : 0);
        SetBed("fire_loop", a.NearFire ? 0.55f : 0);
        foreach (var b in _beds.Values)
        {
            b.Vol = Mathf.MoveToward(b.Vol, b.Target, dt * 0.5f);
            b.P.VolumeDb = b.Vol <= 0.001f ? -80 : Mathf.LinearToDb(b.Vol) - 8f;
        }
    }

    Vector3 Around(Vector3 c, float rMin, float rMax, float yMin, float yMax)
    {
        float ang = RandRange(0, Mathf.Tau), d = RandRange(rMin, rMax);
        return c + new Vector3(Mathf.Cos(ang) * d, RandRange(yMin, yMax), Mathf.Sin(ang) * d);
    }

    void RandomLife(AmbienceParams a, float dt)
    {
        var L = a.Listener;
        bool day = a.Night < 0.5f;
        // birdsong: dawn chorus peaks 4-9, quieter midday, none at night, fewer in winter or rain
        _birdTimer -= dt;
        if (_birdTimer <= 0)
        {
            float h = a.Hour;
            float chorus = Mathf.Clamp(1f - Mathf.Abs(h - 6.5f) / 3.5f, 0, 1) + 0.35f * (h > 9 && h < 19 ? 1 : 0);
            float rate = chorus * (1 - a.Night) * (a.Season == 2 ? 0.2f : a.Season == 1 ? 0.6f : 1f) * (1 - a.Rain * 0.8f) * (0.3f + 0.7f * Mathf.Clamp(a.Forest, 0, 1)) * (a.Indoors ? 0.3f : 1f);
            _birdTimer = rate > 0.05f ? RandRange(1.5f, 6f) / rate : RandRange(6, 12);
            if (rate > 0.05f && !a.Indoors) Play3D("bird", Around(L, 15, 70, 4, 14), RandRange(-12, -4), RandRange(0.85f, 1.2f), 0);
        }
        _crowTimer -= dt;
        if (_crowTimer <= 0)
        {
            _crowTimer = RandRange(40, 140);
            if (day && !a.Indoors && Chance(0.5f)) Play3D(Chance(0.15f) ? "eagle_cry" : "crow", Around(L, 60, 200, 10, 40), -8, 1, 0);
        }
        // night: owls, distant wolves
        _nightTimer -= dt;
        if (_nightTimer <= 0)
        {
            _nightTimer = RandRange(25, 90);
            if (a.Night > 0.6f)
            {
                if (Chance(0.45f)) Play3D("owl", Around(L, 40, 120, 6, 15), -6, RandRange(0.95f, 1.05f), 0);
                else if (Chance(0.35f)) Play3D("call_wolf_howl", Around(L, 350, 700, 0, 30), -4, RandRange(0.9f, 1.1f), 1500);
            }
        }
        // settlement life
        if (a.InTown)
        {
            _townTimer -= dt;
            if (_townTimer <= 0)
            {
                _townTimer = RandRange(4, 14);
                string id = Chance(0.35f) ? "dog_bark" : Chance(0.5f) ? "chop" : Chance(0.5f) ? "hammer" : "door_close";
                if (a.Night > 0.6f && id != "dog_bark") id = Chance(0.3f) ? "dog_bark" : null;
                if (id != null) Play3D(id, Around(L, 25, 80, 0, 2), -10, RandRange(0.9f, 1.1f), 0);
            }
        }
    }

    void UpdateMusic(AmbienceParams a, float dt)
    {
        if (_musicFade < 0)
        {
            _music.VolumeDb -= dt * 12f;
            if (_music.VolumeDb < -60) { _music.Stop(); _musicPlaying = false; _musicFade = 0; _musicTimer = RandRange(150, 420); }
            return;
        }
        if (!Audio.MusicEnabled) return;
        if (_musicPlaying)
        {
            if (_music.VolumeDb < -6) _music.VolumeDb = Mathf.Min(-6, _music.VolumeDb + dt * 8f);
            return;
        }
        if (_musicJob != null)
        {
            if (!_musicJob.IsCompleted) return;
            var buf = _musicJob.Result; _musicJob = null;
            if (buf == null) return;
            _music.Stream = Dsp.ToWav(buf, false);
            _music.VolumeDb = -40;
            _music.Play();
            _musicPlaying = true;
            return;
        }
        _musicTimer -= dt;
        if (_musicTimer > 0) return;
        float dark = Mathf.Clamp(Mathf.Max(a.Danger, a.Night * 0.55f), 0, 1);
        uint seed = (uint)_r.Next();
        _musicJob = Task.Run(() =>
        {
            try { return MusicGen.Phrase(seed, dark); }
            catch (Exception e) { GD.PushError("[Audio] music: " + e.Message); return null; }
        });
    }
}

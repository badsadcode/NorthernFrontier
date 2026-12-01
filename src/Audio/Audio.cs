using System.Collections.Generic;
using Godot;

namespace NF;

/// <summary>What the world sounds like right now. The game writes these fields every frame.</summary>
public class AmbienceParams
{
    public float Wind, Rain, Snow, Forest, River, Lake, Night, Hour = 12;
    public bool Indoors, InTown, NearFire;
    public int Season;          // 0 summer, 1 autumn, 2 winter, 3 spring
    public float Danger;        // 0..1 hostile nearby (darker music)
    public Vector3 Listener;
}

/// <summary>
/// Sound API used by gameplay code. Every sound is synthesised at startup (see <see cref="SoundBank"/>);
/// <see cref="AudioManager"/> owns the voice pools, ambience beds and the sparse generative music.
///
/// Buses: Master, Music, Sfx, Ambience, Ui (created at runtime if missing).
/// </summary>
public static partial class Audio
{
    static AudioManager _mgr;
    static readonly HashSet<string> _warned = new();
    public static AmbienceParams Ambience { get; } = new();
    public static bool Ready => _mgr != null && IsInstanceValid(_mgr);
    static bool IsInstanceValid(GodotObject o) => GodotObject.IsInstanceValid(o);

    static bool _music = true;
    /// <summary>Allow the sparse ambient music. When false the current phrase fades out.</summary>
    public static bool MusicEnabled { get => _music; set { _music = value; _mgr?.OnMusicToggled(value); } }

    /// <summary>Create buses, synthesise the bank and add the manager under <paramref name="root"/>. Safe to call twice.</summary>
    public static void Init(Node root)
    {
        EnsureBuses();
        SoundBank.Build();
        if (Ready) return;
        _mgr = new AudioManager { Name = "AudioManager", ProcessMode = Node.ProcessModeEnum.Always };
        root.AddChild(_mgr);
    }

    static void EnsureBuses()
    {
        foreach (var name in new[] { "Music", "Sfx", "Ambience", "Ui" })
        {
            if (AudioServer.GetBusIndex(name) >= 0) continue;
            int i = AudioServer.BusCount;
            AudioServer.AddBus(i);
            AudioServer.SetBusName(i, name);
            AudioServer.SetBusSend(i, "Master");
        }
    }

    internal static bool Known(string id)
    {
        if (SoundBank.Has(id)) return true;
        if (_warned.Add(id ?? "<null>")) GD.Print($"[Audio] unknown sound id '{id}'");
        return false;
    }

    /// <summary>Play a positional one-shot.</summary>
    public static void Play3D(string id, Vector3 pos, float volumeDb = 0, float pitch = 1, float maxDistance = 0)
    {
        if (!Ready || !Known(id)) return;
        _mgr.Play3D(id, pos, volumeDb, pitch, maxDistance);
    }

    /// <summary>Play a non-positional one-shot (UI, player's own actions). ui_* ids go to the Ui bus, the rest to Sfx.</summary>
    public static void Play(string id, float volumeDb = 0, float pitch = 1)
    {
        if (!Ready || !Known(id)) return;
        _mgr.Play2D(id, volumeDb, pitch);
    }

    /// <summary>A footstep. Surfaces: grass, snow, dirt, wood, water, rock, gravel. Loudness 0..1 (sneaking ≈ 0.3, running ≈ 1).</summary>
    public static void Footstep(Vector3 pos, string surface, float loudness)
    {
        if (!Ready) return;
        string id = "step_" + (surface ?? "grass");
        if (!SoundBank.Has(id)) id = "step_grass";
        float db = Mathf.LinearToDb(Mathf.Clamp(loudness, 0.05f, 1.2f)) - 4f;
        _mgr.Play3D(id, pos, db, 0.9f + (float)GD.Randf() * 0.2f, 40);
    }

    /// <summary>Start a looping positional sound attached to a node (fire_loop, engine_loop, generator_loop, radio_static, stove_loop).</summary>
    public static AudioStreamPlayer3D PlayLoop(string id, Node3D attachTo, float volumeDb = 0)
    {
        if (!Ready || attachTo == null || !Known(id)) return null;
        var p = new AudioStreamPlayer3D
        {
            Stream = SoundBank.Get(id), Bus = "Sfx", VolumeDb = volumeDb, UnitSize = 6, MaxDistance = 90,
            AttenuationModel = AudioStreamPlayer3D.AttenuationModelEnum.InverseDistance, Name = "Loop_" + id,
        };
        attachTo.AddChild(p);
        p.Play((float)GD.Randf() * 0.5f);
        return p;
    }

    public static void StopLoop(AudioStreamPlayer3D p)
    {
        if (p == null || !GodotObject.IsInstanceValid(p)) return;
        p.Stop();
        p.QueueFree();
    }

    /// <summary>Set a bus volume (Master, Music, Sfx, Ambience, Ui) from a 0..1 slider value.</summary>
    public static void SetBusVolume(string bus, float linear01)
    {
        EnsureBuses();
        int i = AudioServer.GetBusIndex(bus);
        if (i < 0) return;
        float v = Mathf.Clamp(linear01, 0, 1);
        AudioServer.SetBusMute(i, v <= 0.001f);
        AudioServer.SetBusVolumeDb(i, Mathf.LinearToDb(Mathf.Max(v * v, 0.0001f)) + 0); // squared: a friendlier slider curve
    }

    /// <summary>Optional. Godot positions the listener at the current camera; this just feeds the ambience.</summary>
    public static void SetListener(Vector3 pos) => Ambience.Listener = pos;

    /// <summary>A lightning strike at this distance: the rumble arrives after distance / 340 s.</summary>
    public static void Thunder(float distanceMeters)
    {
        if (!Ready) return;
        _mgr.QueueThunder(distanceMeters);
    }
}

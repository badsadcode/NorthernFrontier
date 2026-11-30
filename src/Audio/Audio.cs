using Godot;

namespace NF;

/// <summary>
/// Sound API used by gameplay code. (Stub — implementation lives in src/Audio/.)
/// Sound ids: see SoundBank. 3D sounds attenuate with distance; Ui sounds are 2D.
/// </summary>
public static partial class Audio
{
    /// <summary>Play a positional one-shot.</summary>
    public static void Play3D(string id, Vector3 pos, float volumeDb = 0, float pitch = 1, float maxDistance = 0) { }
    /// <summary>Play a non-positional one-shot (UI, player's own actions).</summary>
    public static void Play(string id, float volumeDb = 0, float pitch = 1) { }
}

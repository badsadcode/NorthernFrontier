using System;
using System.Diagnostics;
using System.IO;
using Godot;

namespace NF;

/// <summary>
/// Developer check for the synthesiser: builds the bank, reports timing, peak/RMS of every variation,
/// writes WAV files for listening, renders one music phrase, and exercises the live API briefly.
/// Run headless: a GDScript that does `load("res://src/Audio/AudioTest.cs").new()` and adds it to the tree,
/// with the output directory in the NF_AUDIOTEST_DIR environment variable.
/// </summary>
public partial class AudioTest : Node
{
    public override void _Ready()
    {
        string dir = System.Environment.GetEnvironmentVariable("NF_AUDIOTEST_DIR") ?? ProjectSettings.GlobalizePath("user://audiotest");
        Directory.CreateDirectory(dir);
        var sw = Stopwatch.StartNew();
        SoundBank.Build(keepRaw: true);
        GD.Print($"[AudioTest] bank build {sw.ElapsedMilliseconds} ms (SoundBank says {SoundBank.BuildMs:F0} ms)");
        int bad = 0, n = 0;
        foreach (var id in SoundBank.Ids)
        {
            for (int v = 0; v < 8; v++)
            {
                var raw = SoundBank.GetRaw(id, v);
                if (raw == null) break;
                n++;
                float peak = Dsp.Peak(raw), rms = Dsp.Rms(raw);
                bool nan = Array.Exists(raw, x => float.IsNaN(x) || float.IsInfinity(x));
                string flag = nan ? "NaN" : peak > 1.0f ? "CLIP" : peak < 0.05f ? "SILENT" : rms < 0.002f ? "QUIET" : "";
                if (flag != "") bad++;
                if (v == 0 || flag != "") GD.Print($"[AudioTest] {id,-18} v{v} len {raw.Length / (float)Dsp.SR,5:F2}s peak {peak:F2} rms {rms:F3} {flag}");
                if (v == 0) WriteWav(Path.Combine(dir, id + ".wav"), raw);
                if (raw == SoundBank.GetRaw(id, v + 1)) break;
            }
        }
        sw.Restart();
        var music = MusicGen.Phrase(42, 0.2f);
        GD.Print($"[AudioTest] music phrase {music.Length / (float)Dsp.SR:F1}s rendered in {sw.ElapsedMilliseconds} ms peak {Dsp.Peak(music):F2}");
        WriteWav(Path.Combine(dir, "music_calm.wav"), music);
        var dark = MusicGen.Phrase(7, 0.9f);
        WriteWav(Path.Combine(dir, "music_dark.wav"), dark);
        GD.Print($"[AudioTest] {n} variations checked, {bad} flagged. WAVs in {dir}");
        // live API smoke test
        Audio.Init(this);
        Audio.Init(this);
        Audio.Play("ui_click"); Audio.Play3D("shot_rifle", Vector3.Zero); Audio.Footstep(Vector3.Zero, "snow", 0.5f); Audio.Play("nope_not_a_sound");
        Audio.Thunder(500); Audio.SetBusVolume("Music", 0.5f); Audio.MusicEnabled = false; Audio.MusicEnabled = true;
        Audio.Ambience.Wind = 0.8f; Audio.Ambience.Forest = 0.6f; Audio.Ambience.Rain = 0.5f;
        var holder = new Node3D(); AddChild(holder);
        var loop = Audio.PlayLoop("fire_loop", holder); Audio.StopLoop(loop);
        GD.Print("[AudioTest] API OK, buses: ", AudioServer.BusCount);
    }
    int _f;
    public override void _Process(double d) { if (++_f > 30) { GD.Print("[AudioTest] done"); GetTree().Quit(); } }

    static void WriteWav(string path, float[] b)
    {
        using var fs = new FileStream(path, FileMode.Create);
        using var w = new BinaryWriter(fs);
        int sr = Dsp.SR, bytes = b.Length * 2;
        w.Write("RIFF"u8.ToArray()); w.Write(36 + bytes); w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(sr); w.Write(sr * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8.ToArray()); w.Write(bytes);
        foreach (var v in b) w.Write((short)(Math.Clamp(v, -1f, 1f) * 32767));
    }
}

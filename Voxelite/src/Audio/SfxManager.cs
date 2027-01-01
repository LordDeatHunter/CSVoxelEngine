using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using NAudio.Wave;
using VoxelEngine.Startup;
using VoxelEngine.UI;

namespace VoxelEngine.Audio;

/// <summary>
/// One-shot sound effects built on the same NAudio stack as <see cref="AmbienceManager"/>:
/// every <c>.wav</c> under <c>assets/sfx</c> is decoded into memory at startup, grouped by
/// <see cref="SfxLibrary"/>, and <see cref="Play"/> mixes a random clip of a group into one
/// shared <see cref="AudioOutput"/>, centered, while <see cref="PlayAt"/> plays its mono downmix
/// in 3D at a world position (<see cref="SpatialVoices"/>) and <see cref="Hold"/> keeps a loop going there
/// (<see cref="HeldLoops"/>). All are muffled while the listener's head is under
/// water (<see cref="SetUnderwater"/>); the interface's sounds (<see cref="PlayUi"/>) never are. Never throws out of the constructor: an
/// unreadable clip is skipped with a warning, and a missing audio device leaves the game silent.
/// </summary>
public sealed class SfxManager : IDisposable
{
    private sealed class Group
    {
        public required short[][] Clips { get; init; }
        // Each clip's mono downmix as a 3D voice buffer, by the same index
        public required uint[] Buffers { get; init; }
    }

    /// <summary>A clip's interleaved samples and their mono downmix.</summary>
    internal sealed record Clip(short[] Samples, short[] Mono);

    /// <summary>The clips by file; null for one of another format.</summary>
    internal static readonly FilesAhead<Clip?> Clips = new(path => TryLoad(path, out var samples) ? new Clip(samples, Downmix(samples)) : null);

    private readonly Dictionary<string, Group> _groups = new(StringComparer.Ordinal);
    private readonly Random _random = new();
    private readonly SfxMixer? _mixer;
    private readonly AudioOutput? _output;
    private readonly SpatialVoices? _voices;
    private readonly HeldLoops? _loops;
    private Vector3 _listener;
    // The last usable right hand, kept while the view looks straight up or down
    private Vector3 _listenerRight = Vector3.UnitX;
    private float _muffle;
    private bool _disposed;

    public SfxManager(string sfxRoot = "assets/sfx")
    {
        var loaded = new Dictionary<string, List<Clip>>(StringComparer.Ordinal);
        try
        {
            foreach (var (name, paths) in SfxLibrary.Scan(sfxRoot))
            {
                var clips = new List<Clip>(paths.Count);
                foreach (var path in paths)
                {
                    try
                    {
                        if (Clips.Take(path) is { } clip)
                            clips.Add(clip);
                        else
                            Log.Warn($"Skipping sfx '{path}': expected 16-bit stereo 44100 Hz PCM.");
                    }
                    catch (Exception e)
                    {
                        Log.Warn($"Skipping sfx '{path}': {e.Message}");
                    }
                }
                if (clips.Count > 0)
                    loaded[name] = clips;
            }

            if (loaded.Count == 0)
            {
                Log.WriteLine($"SFX disabled: no playable .wav files under '{sfxRoot}'.");
                return;
            }

            // Before the first device user, so the device opens the way the setting asks
            AudioDevice.SetHrtf(GameSettings.Hrtf);
            _mixer = new SfxMixer();
            _output = new AudioOutput(_mixer);
            _voices = new SpatialVoices(AudioConfig.SfxVoices);
            _loops = new HeldLoops(_voices);
            foreach (var (name, clips) in loaded)
            {
                _groups[name] = new Group
                {
                    Clips = [.. clips.Select(clip => clip.Samples)],
                    Buffers = [.. clips.Select(clip => _voices.CreateBuffer(clip.Mono))],
                };
            }
        }
        catch (Exception e)
        {
            _voices?.Dispose();
            _output?.Dispose();
            _mixer?.Dispose();
            _voices = null;
            _loops = null;
            _output = null;
            _mixer = null;
            _groups.Clear();
            Log.WriteLine($"SFX disabled: {e.Message}");
        }
    }

    /// <summary>Pushes the live SFX volume and 3D audio settings onto the output and eases the held loops; call once per
    /// frame, with or without a world (without one the loops fade out).</summary>
    public void Update(float deltaTime)
    {
        if (_disposed) return;
        _loops?.Update(deltaTime, GameSettings.SfxVolume);
        if (_mixer == null) return;
        _mixer.Volume = GameSettings.SfxVolume;
        AudioDevice.SetHrtf(GameSettings.Hrtf);
    }

    /// <summary>
    /// Where positional sounds are heard from: the local player's eye and the unit direction it
    /// looks, pitch included, so a sound above or below is placed there. Call once per frame while a
    /// world plays.
    /// </summary>
    public void SetListener(Vector3 eye, Vector3 forward)
    {
        _listener = eye;
        var right = Vector3.Cross(forward, Vector3.UnitY);
        if (right.LengthSquared() > 1e-6f)
            _listenerRight = Vector3.Normalize(right);
        var up = Vector3.Normalize(Vector3.Cross(_listenerRight, forward));
        _voices?.SetListener(eye, forward, up);
    }

    /// <summary>
    /// Whether the listener's head is under water this frame: every world sound eases into (or out of) the muffle
    /// (<see cref="UnderwaterMuffle"/>). Call once per frame while a world plays; <see cref="ClearUnderwater"/>
    /// when none does.
    /// </summary>
    public void SetUnderwater(bool headUnderWater, float deltaTime)
    {
        _muffle = UnderwaterMuffle.Step(_muffle, headUnderWater, deltaTime);
        if (_mixer != null) _mixer.Muffle = _muffle;
        _voices?.SetMuffle(_muffle);
    }

    /// <summary>Drops the muffle at once: no world is playing (a menu, a loading screen).</summary>
    public void ClearUnderwater()
    {
        if (_muffle == 0f) return;
        _muffle = 0f;
        if (_mixer != null) _mixer.Muffle = 0f;
        _voices?.SetMuffle(0f);
    }

    /// <summary>
    /// Plays a uniformly random clip of <paramref name="group"/> centered at <paramref name="volume"/> and
    /// <paramref name="pitch"/> (1 as recorded, higher is faster too): the local
    /// player's own sounds. Unknown or empty groups are ignored, so a missing default is silent rather than fatal.
    /// </summary>
    public void Play(string group, float volume = 1f, float pitch = 1f)
    {
        if (_disposed || _mixer == null || volume <= 0f || !_groups.TryGetValue(group, out var entry)) return;
        var clip = entry.Clips[PickIndex(entry.Clips.Length, _random)];
        _mixer.Play(pitch == 1f ? clip : Pitched(clip, pitch), MathUtils.Clamp01(volume));
    }

    /// <summary>Plays a random clip of <paramref name="group"/> centered at full volume on the interface's bus,
    /// which the water never muffles: a button, the panel, a craft.</summary>
    public void PlayUi(string group)
    {
        if (_disposed || _mixer == null || !_groups.TryGetValue(group, out var entry)) return;
        _mixer.Play(entry.Clips[PickIndex(entry.Clips.Length, _random)], isInterface: true);
    }

    /// <summary>
    /// Plays a random clip of <paramref name="group"/> in 3D at <paramref name="position"/>, as heard
    /// from the listener (<see cref="SetListener"/>): its direction (left or right, in front or
    /// behind, above or below) from OpenAL, its loudness falling off with distance
    /// (<see cref="SoundFalloff"/>) times <paramref name="volume"/>; nothing past <paramref name="range"/> blocks. <paramref name="pitch"/>
    /// is 1 as recorded, higher is faster too.
    /// </summary>
    public void PlayAt(string group, Vector3 position, float volume = 1f, float pitch = 1f,
        float range = AudioConfig.SfxRangeBlocks)
    {
        if (_disposed || _voices == null || !_groups.TryGetValue(group, out var entry)) return;
        var gain = SoundFalloff.Gain(Vector3.Distance(_listener, position), range) * GameSettings.SfxVolume
                   * MathUtils.Clamp01(volume);
        if (gain <= 0f) return;
        _voices.Play(entry.Buffers[PickIndex(entry.Buffers.Length, _random)], position, gain, pitch);
    }

    /// <summary>
    /// Keeps the loop <paramref name="group"/> (its first clip, a seamless one) going at <paramref name="position"/> for
    /// this tick, heard out to <paramref name="range"/> blocks at <paramref name="pitch"/> (1 as recorded): call it every
    /// tick for as long as the thing sounds (<see cref="HeldLoops"/>).
    /// </summary>
    public void Hold(string group, Vector3 position, float volume, float range, float pitch)
    {
        if (_disposed || _loops == null || !_groups.TryGetValue(group, out var entry)) return;
        _loops.Hold(group, entry.Buffers[0], position,
            SoundFalloff.Gain(Vector3.Distance(_listener, position), range) * MathUtils.Clamp01(volume), pitch);
    }

    // The stereo clip played pitch times as fast, for the mixer, which plays every clip at its own rate
    private static short[] Pitched(short[] stereo, float pitch)
    {
        var frames = stereo.Length / 2;
        var pitched = new short[(int)(frames / pitch) * 2];
        for (var i = 0; i < pitched.Length / 2; i++)
        {
            var at = i * pitch;
            var frame = Math.Min((int)at, frames - 1);
            var next = Math.Min(frame + 1, frames - 1);
            for (var side = 0; side < 2; side++)
                pitched[2 * i + side] = (short)MathUtils.Lerp(stereo[2 * frame + side], stereo[2 * next + side], at - frame);
        }
        return pitched;
    }

    /// <summary>A stereo clip folded to mono (each frame's two channels averaged), what a 3D voice plays: OpenAL
    /// places only a mono sound in space.</summary>
    internal static short[] Downmix(short[] stereo)
    {
        var mono = new short[stereo.Length / 2];
        for (var i = 0; i < mono.Length; i++)
            mono[i] = (short)((stereo[2 * i] + stereo[2 * i + 1]) / 2);
        return mono;
    }

    /// <summary>
    /// A uniform pick over <paramref name="count"/> clips. Deliberately allows the same clip
    /// twice in a row: excluding the previous pick would force a two-variant group to alternate
    /// 1-2-1-2 rather than sound random.
    /// </summary>
    internal static int PickIndex(int count, Random random) => count <= 0 ? 0 : random.Next(count);

    /// <summary>
    /// Decodes <paramref name="path"/> into interleaved samples; false when it is not 16-bit stereo
    /// 44100 Hz PCM. Internal as a test seam, so the shipped clips can be proven loadable.
    /// </summary>
    internal static bool TryLoad(string path, out short[] samples)
    {
        samples = [];
        using var reader = new WaveFileReader(path);
        if (reader.WaveFormat.Encoding != WaveFormatEncoding.Pcm
            || reader.WaveFormat.BitsPerSample != 16
            || reader.WaveFormat.Channels != SfxMixer.Channels
            || reader.WaveFormat.SampleRate != SfxMixer.SampleRate)
            return false;

        var bytes = new byte[checked((int)reader.Length)];
        var total = 0;
        while (total < bytes.Length)
        {
            var read = reader.Read(bytes, total, bytes.Length - total);
            if (read <= 0) break;
            total += read;
        }

        samples = new short[total / 2];
        Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 2);
        return true;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _voices?.Dispose();
        _output?.Dispose();
        _mixer?.Dispose();
    }
}


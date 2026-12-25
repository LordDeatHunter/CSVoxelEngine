using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using NAudio.Wave;
using NLayer.NAudioSupport;
using VoxelEngine.UI;

namespace VoxelEngine.Audio;

/// <summary>
/// The surface ambience: short day (birdsong) and night (cricket) clips played one after another at
/// random (<see cref="AmbienceScheduler"/>), never underground. The clips are .mp3s decoded by managed
/// NLayer (every OS) into memory on a background task once <see cref="LoadClips"/> asks (after the first chunks
/// around a world's player have meshed, so the decode never competes with them) and mixed through one
/// <see cref="SfxMixer"/> and its <see cref="AudioOutput"/>, whose volume is the ambience setting times
/// the eye's outdoor share times what music leaves of it (<see cref="MusicDuck"/>), so a clip already playing fades out as
/// the player walks into a cave, dives or meets a boss, runs on unheard, and is heard again as that ends.
/// Purely each client's own presentation, read from the lighting it already draws. Never throws out of the
/// constructor: missing clips or a missing audio device log one line and leave the ambience silent.
/// </summary>
public sealed class AmbienceManager : IDisposable
{
    private sealed record Pools(short[][] Day, short[][] Night);

    private readonly Random _random = new();
    private readonly AmbienceScheduler _scheduler;
    private readonly SfxMixer? _mixer;
    private readonly AudioOutput? _output;
    private readonly string[] _dayPaths = [];
    private readonly string[] _nightPaths = [];
    private volatile Pools? _pools;
    private bool _loading;
    private int _lastDay = -1;
    private int _lastNight = -1;
    private bool _disposed;

    /// <summary>False when the ambience could not start; Update then does nothing.</summary>
    public bool Enabled { get; }

    /// <summary>The mix volume this frame: the ambience setting times the outdoor share and the music's duck.</summary>
    public float Volume => _mixer?.Volume ?? 0f;

    public AmbienceManager(string root = AudioConfig.AmbienceRoot)
    {
        _scheduler = new AmbienceScheduler(_random);
        var dayPaths = ClipPaths(Path.Combine(root, AudioConfig.DayAmbienceFolder));
        var nightPaths = ClipPaths(Path.Combine(root, AudioConfig.NightAmbienceFolder));
        if (dayPaths.Length == 0 && nightPaths.Length == 0)
        {
            Log.WriteLine($"Ambience disabled: no .mp3 clips under '{root}'.");
            return;
        }

        try
        {
            _mixer = new SfxMixer { Volume = 0f };
            _output = new AudioOutput(_mixer);
        }
        catch (Exception e)
        {
            Log.WriteLine($"Ambience disabled: {e.Message}");
            _mixer = null;
            return;
        }

        Enabled = true;
        _dayPaths = dayPaths;
        _nightPaths = nightPaths;
    }

    /// <summary>
    /// Starts decoding the clips on the thread pool; the first call only. Each clip joins its pool as soon as it is
    /// decoded, day and night taking turns, so the first of each is playable well before the whole pool is; the first
    /// clip's delay starts once there is one.
    /// </summary>
    public void LoadClips()
    {
        if (!Enabled || _loading)
            return;
        _loading = true;
        Task.Run(LoadPools);
    }

    /// <summary>
    /// The share of the ambience heard at the eye: its open sky (<paramref name="outdoor"/>, 0 underground)
    /// faded out as it goes under water (<paramref name="underwater"/>, 0..1).
    /// </summary>
    internal static float OutdoorShare(float outdoor, float underwater) =>
        MathUtils.Clamp01(outdoor) * (1f - MathUtils.Clamp01(underwater));

    /// <summary>
    /// Sets the mix volume (the setting is applied directly, so a slider change is heard at once) and
    /// starts the next clip when <see cref="AmbienceScheduler"/> says one is due: day or night by
    /// <paramref name="dayness"/>, only while <paramref name="outdoor"/> and <paramref name="underwater"/>
    /// leave the eye in the open and <paramref name="duck"/> hears no music.
    /// </summary>
    internal void Update(float dayness, float outdoor, float underwater, MusicDuck duck, float deltaTime)
    {
        if (!Enabled || _disposed)
            return;
        var share = OutdoorShare(outdoor, underwater);
        _mixer!.Volume = GameSettings.AmbienceVolume * share * duck.Level;
        if (_pools is not { } pools)
            return;
        if (!_scheduler.Tick(deltaTime, dayness, share, duck.MusicPlays, out var night))
            return;

        var clips = night ? pools.Night : pools.Day;
        if (clips.Length == 0)
            return;
        ref var last = ref night ? ref _lastNight : ref _lastDay;
        last = AmbienceScheduler.PickClip(clips.Length, last, _random);
        _mixer.Play(clips[last]);
        _scheduler.Started(clips[last].Length / (float)(SfxMixer.Channels * SfxMixer.SampleRate), night);
    }

    /// <summary>
    /// Decodes one .mp3 into interleaved 16-bit samples for <see cref="SfxMixer"/>; throws when it is not
    /// 44100 Hz stereo. Internal as a test seam, so the shipped clips can be proven playable; the tests pass
    /// <paramref name=maxSamples/> to decode only a prefix of each clip.
    /// </summary>
    internal static short[] Decode(string path, int maxSamples = int.MaxValue)
    {
        using var stream = new ManagedMpegStream(path);
        if (stream.WaveFormat.SampleRate != SfxMixer.SampleRate || stream.WaveFormat.Channels != SfxMixer.Channels)
            throw new InvalidDataException($"expected {SfxMixer.SampleRate} Hz stereo, not {stream.WaveFormat}");

        var provider = stream.ToSampleProvider();
        var samples = new List<short>((int)Math.Min(maxSamples, stream.Length / sizeof(float)));
        var buffer = new float[8192];
        int read;
        while (samples.Count < maxSamples && (read = provider.Read(buffer, 0, buffer.Length)) > 0)
            for (var i = 0; i < read; i++)
                samples.Add((short)Math.Clamp(buffer[i] * short.MaxValue, short.MinValue, short.MaxValue));
        return samples.ToArray();
    }

    /// <summary>The .mp3 clips in <paramref name="folder"/>, name-sorted; none when it does not exist.</summary>
    internal static string[] ClipPaths(string folder)
    {
        if (!Directory.Exists(folder))
            return [];
        var paths = Directory.GetFiles(folder, "*.mp3", SearchOption.TopDirectoryOnly);
        Array.Sort(paths, StringComparer.Ordinal);
        return paths;
    }

    // Publishes a fresh pair of pools after every decoded clip: Update reads _pools once and never sees a list grow.
    private void LoadPools()
    {
        var (dayPaths, nightPaths) = (_dayPaths, _nightPaths);
        var day = new List<short[]>(dayPaths.Length);
        var night = new List<short[]>(nightPaths.Length);
        for (var i = 0; i < Math.Max(dayPaths.Length, nightPaths.Length); i++)
        {
            var added = i < dayPaths.Length && TryAdd(day, dayPaths[i]);
            added |= i < nightPaths.Length && TryAdd(night, nightPaths[i]);
            if (added)
                _pools = new Pools(day.ToArray(), night.ToArray());
        }
    }

    private static bool TryAdd(List<short[]> clips, string path)
    {
        try
        {
            var clip = Decode(path);
            if (clip.Length == 0)
                return false;
            clips.Add(clip);
            return true;
        }
        catch (Exception e)
        {
            Log.Warn($"Skipping ambience clip '{path}': {e.Message}");
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _output?.Dispose();
        _mixer?.Dispose();
    }
}

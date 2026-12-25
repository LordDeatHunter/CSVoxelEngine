using System;
using NAudio.Wave;
using VoxelEngine.UI;

namespace VoxelEngine.Audio;

/// <summary>
/// The wind past an open glider: a seamless loop of its own (<see cref="AudioConfig.WindLoopPath"/>), louder and, by its
/// low-pass, brighter the faster the glide. Only the glider hears its own. Mixed on its own <see cref="AudioOutput"/>.
/// Never throws out of the constructor: without a loop or an audio device it stays silent.
/// </summary>
internal sealed class GlideWind : IDisposable
{
    private readonly MuffledLoop? _loop;
    private readonly AudioOutput? _output;
    private float _volume;
    private float _cutoff = AudioConfig.WindSlowCutoffHz;

    internal GlideWind(string path = AudioConfig.WindLoopPath)
    {
        try
        {
            var loop = MuffledLoop.Load(path);
            _output = new AudioOutput(loop.ToWaveProvider16());
            _loop = loop;
        }
        catch (Exception e)
        {
            Log.WriteLine($"Glider wind disabled: {e.Message}");
        }
    }

    /// <summary>The loudness, 0..1 before the setting, and the low-pass cutoff the wind heads for at
    /// <paramref name="speedShare"/> of the glide's speeds, null while nothing glides.</summary>
    internal static (float Volume, float CutoffHz) Target(float? speedShare)
    {
        if (speedShare is not { } share) return (0f, AudioConfig.WindSlowCutoffHz);
        return (MathUtils.Lerp(AudioConfig.WindSlowVolume, 1f, share),
            MathUtils.Lerp(AudioConfig.WindSlowCutoffHz, AudioConfig.WindFastCutoffHz, share));
    }

    /// <summary>Eases the wind toward <paramref name="speedShare"/> (<see cref="Target"/>).</summary>
    internal void Update(float? speedShare, float deltaTime)
    {
        if (_loop == null) return;
        var (volume, cutoff) = Target(speedShare);
        _volume = MathUtils.Damp(_volume, volume, AudioConfig.WindEaseRate, deltaTime);
        _cutoff = MathUtils.Damp(_cutoff, cutoff, AudioConfig.WindEaseRate, deltaTime);
        _loop.Volume = _volume * AudioConfig.WindVolume * GameSettings.AmbienceVolume;
        _loop.CutoffHz = _cutoff;
    }

    public void Dispose() => _output?.Dispose();
}

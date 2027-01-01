using System;
using VoxelEngine.Audio.Ambient;

namespace VoxelEngine.Audio;

/// <summary>
/// The wind past an open glider: a seamless loop of its own (<see cref="AudioConfig.WindLoopPath"/>), louder and, by its
/// low-pass, brighter the faster the glide. Only the glider hears its own
/// (<see cref="AmbientLoop"/>).
/// </summary>
internal sealed class GlideWind : IDisposable
{
    private readonly AmbientLoop _loop = new(AudioConfig.WindLoopPath, AudioConfig.WindSlowCutoffHz, AudioConfig.WindEaseRate);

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
        var (volume, cutoff) = Target(speedShare);
        _loop.Update(volume, cutoff, AudioConfig.WindVolume, deltaTime);
    }

    public void Dispose() => _loop.Dispose();
}

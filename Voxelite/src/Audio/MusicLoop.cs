using System;
using System.Threading;
using NAudio.Wave;

namespace VoxelEngine.Audio;

/// <summary>
/// A decoded track playing on and on: from the file's start to the end of its first round, then back by exactly one loop
/// each time, to the same moment of the music, so the jump cannot be heard. Its loudness moves a little every sample. The
/// game thread sets <see cref="Target"/>; the audio thread reads. Silent it stands still.
/// </summary>
internal sealed class MusicLoop : ISampleProvider
{
    private const int Channels = SfxMixer.Channels;

    private readonly short[] _samples;
    private readonly int _end;
    private readonly int _loop;
    private int _position;
    private float _volume;
    private volatile float _target;

    /// <param name="samples">Interleaved stereo at <see cref="SfxMixer.SampleRate"/>.</param>
    /// <param name="loopSeconds">The loop's length; a file too short to hold it and the lead loops whole.</param>
    internal MusicLoop(short[] samples, double loopSeconds)
    {
        _samples = samples;
        var loop = (int)Math.Round(loopSeconds * SfxMixer.SampleRate) * Channels;
        var end = loop + (int)(AudioConfig.MusicLoopLeadSeconds * SfxMixer.SampleRate) * Channels;
        var fits = loop > 0 && end <= samples.Length;
        _loop = fits ? loop : samples.Length;
        _end = fits ? end : samples.Length;
    }

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(SfxMixer.SampleRate, Channels);

    /// <summary>The loudness it heads for: up to full in <see cref="AudioConfig.MusicFadeInSeconds"/>, from full to nothing in
    /// <see cref="AudioConfig.MusicFadeOutSeconds"/>.</summary>
    internal float Target { get => _target; set => _target = value; }

    /// <summary>Whether nothing of it is heard any more.</summary>
    internal bool IsSilent => _target <= 0f && Volatile.Read(ref _volume) <= 0f;

    public int Read(float[] buffer, int offset, int count)
    {
        var target = _target;
        const float up = 1f / (AudioConfig.MusicFadeInSeconds * SfxMixer.SampleRate);
        const float down = 1f / (AudioConfig.MusicFadeOutSeconds * SfxMixer.SampleRate);
        var volume = _volume;
        for (var i = 0; i < count; i++)
        {
            if (i % Channels == 0) volume = volume < target ? MathF.Min(target, volume + up) : MathF.Max(target, volume - down);
            if (volume <= 0f || _samples.Length == 0)
            {
                buffer[offset + i] = 0f;
                continue;
            }
            buffer[offset + i] = _samples[_position] / 32768f * volume;
            if (++_position >= _end) _position -= _loop;
        }
        Volatile.Write(ref _volume, volume);
        return count;
    }
}

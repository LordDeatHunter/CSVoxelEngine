using System;
using System.Collections.Generic;
using NAudio.Wave;

namespace VoxelEngine.Audio;

/// <summary>
/// Mixes any number of overlapping 16-bit stereo 44100 Hz clips over a silent baseline. All
/// clips share one format (validated at load), so no resampling is needed. A small lock
/// guards the active list against <see cref="Read"/>, which the audio output calls on its playback
/// thread while the game thread is free to start another one-shot. Two buses: the world's sounds, which
/// are muffled while the listener's head is under water (<see cref="Muffle"/>, <see cref="UnderwaterMuffle"/>:
/// a low-pass and a level drop, crossfaded in sample by sample), and the interface's, which never are.
/// </summary>
internal sealed class SfxMixer : IWaveProvider, IDisposable
{
    internal const int SampleRate = 44100;
    internal const int Channels = 2;
    private const int BitsPerSample = 16;

    private sealed class ActiveClip
    {
        public required short[] Samples { get; init; }
        public required float Gain { get; init; }
        public required bool Interface { get; init; }
        public int Position { get; set; }
    }

    private readonly object _gate = new();
    private readonly List<ActiveClip> _active = new();
    private volatile float _volume = 1f;
    private volatile float _muffleTarget;
    // The muffle the audio thread has eased to, and the low-pass state (two one-pole stages per channel)
    private float _muffle;
    private readonly float[] _stage1 = new float[Channels];
    private readonly float[] _stage2 = new float[Channels];
    private float[] _world = new float[4096];
    private float[] _interface = new float[4096];

    public WaveFormat WaveFormat { get; } = new(SampleRate, BitsPerSample, Channels);

    /// <summary>Master volume 0..1, written from the game thread and read on the audio thread.</summary>
    public float Volume
    {
        get => _volume;
        set => _volume = MathUtils.Clamp01(value);
    }

    /// <summary>How muffled the world's sounds are, 0 (in the air) to 1 (head under water). Written from the game
    /// thread; the audio thread eases to it over <see cref="AudioConfig.UnderwaterSmoothingSeconds"/>, so a change is
    /// never a click.</summary>
    public float Muffle
    {
        get => _muffleTarget;
        set => _muffleTarget = MathUtils.Clamp01(value);
    }

    /// <summary>Starts a clip at <paramref name="gain"/> times the master volume, on the interface's bus when
    /// <paramref name="isInterface"/> (never muffled), else on the world's.</summary>
    public void Play(short[] samples, float gain = 1f, bool isInterface = false)
    {
        lock (_gate)
            _active.Add(new ActiveClip { Samples = samples, Gain = gain, Interface = isInterface });
    }

    public int Read(byte[] buffer, int offset, int count)
    {
        Array.Clear(buffer, offset, count);
        var totalSamples = count / 2;
        if (totalSamples == 0) return count;
        if (_world.Length < totalSamples)
        {
            _world = new float[totalSamples];
            _interface = new float[totalSamples];
        }
        Array.Clear(_world, 0, totalSamples);
        Array.Clear(_interface, 0, totalSamples);

        lock (_gate)
        {
            for (var i = _active.Count - 1; i >= 0; i--)
            {
                var clip = _active[i];
                var bus = clip.Interface ? _interface : _world;
                var gain = clip.Gain * _volume;
                var available = clip.Samples.Length - clip.Position;
                var mix = Math.Min(totalSamples, available);
                for (var s = 0; s < mix; s++)
                    bus[s] += clip.Samples[clip.Position + s] * gain;
                clip.Position += mix;
                if (clip.Position >= clip.Samples.Length)
                    _active.RemoveAt(i);
            }
        }

        var target = _muffleTarget;
        var ease = 1f - MathF.Exp(-1f / (AudioConfig.UnderwaterSmoothingSeconds * SampleRate));
        var alpha = UnderwaterMuffle.LowPassAlpha(SampleRate);
        for (var s = 0; s < totalSamples; s++)
        {
            var channel = s % Channels;
            if (channel == 0) _muffle += (target - _muffle) * ease;
            var dry = _world[s];
            // The filter runs in the air too, so its state is already the signal's when the head goes under
            _stage1[channel] += alpha * (dry - _stage1[channel]);
            _stage2[channel] += alpha * (_stage1[channel] - _stage2[channel]);
            var mixed = dry + (_stage2[channel] * AudioConfig.UnderwaterGain - dry) * _muffle + _interface[s];
            var value = (int)Math.Clamp(mixed, short.MinValue, short.MaxValue);
            buffer[offset + s * 2] = (byte)(value & 0xFF);
            buffer[offset + s * 2 + 1] = (byte)((value >> 8) & 0xFF);
        }
        return count;
    }

    public void Dispose()
    {
        lock (_gate)
            _active.Clear();
    }
}

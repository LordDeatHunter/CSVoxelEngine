using System;
using System.IO;
using NAudio.Wave;

namespace VoxelEngine.Audio;

/// <summary>
/// Loops interleaved samples forever through a two-pole low-pass (two one-pole stages per channel) and a
/// volume stage. The game thread writes <see cref="Volume"/> and <see cref="CutoffHz"/>; the audio thread
/// reads them in <see cref="Read"/>. The rain bed (<see cref="RainAmbience"/>) and the wind past a glider
/// and the other winds
/// (<see cref="Ambient.AmbientLoop"/>).
/// </summary>
internal sealed class MuffledLoop(short[] samples, WaveFormat source) : ISampleProvider
{
    private readonly float[] _stage1 = new float[source.Channels];
    private readonly float[] _stage2 = new float[source.Channels];
    private int _position;
    private volatile float _volume;
    private volatile float _cutoffHz = AudioConfig.RainOpenCutoffHz;

    public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.SampleRate, source.Channels);


    public float Volume { get => _volume; set => _volume = value; }
    public float CutoffHz { get => _cutoffHz; set => _cutoffHz = value; }

    /// <summary>A loop over the .wav at <paramref name="path"/>, silent and at its start; throws when it cannot be played.</summary>
    internal static MuffledLoop Load(string path)
    {
        var samples = ReadWav(path, out var format);
        return new MuffledLoop(samples, format);
    }

    /// <summary>
    /// Reads a 16-bit PCM .wav into interleaved samples. Internal as a test seam, so the shipped loop is proven
    /// playable.
    /// </summary>
    internal static short[] ReadWav(string path, out WaveFormat format)
    {
        using var reader = new WaveFileReader(path);
        format = reader.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 || format.Channels is not (1 or 2))
            throw new NotSupportedException($"a loop must be 16-bit mono or stereo PCM, not {format}");
        var bytes = new byte[checked((int)reader.Length)];
        var total = 0;
        int read;
        while (total < bytes.Length && (read = reader.Read(bytes, total, bytes.Length - total)) > 0)
            total += read;
        var samples = new short[total / 2];
        Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 2);
        return samples;
    }

    public int Read(float[] buffer, int offset, int count)
    {
        if (samples.Length == 0)
        {
            Array.Clear(buffer, offset, count);
            return count;
        }
        var channels = _stage1.Length;
        // One-pole coefficient for the cutoff; clamped below 1 so the filter never rings
        var alpha = MathF.Min(0.999f, 1f - MathF.Exp(-2f * MathF.PI * _cutoffHz / WaveFormat.SampleRate));
        var volume = _volume;
        for (var i = 0; i < count; i++)
        {
            var c = _position % channels;
            var x = samples[_position] / 32768f;
            if (++_position >= samples.Length) _position = 0;
            _stage1[c] += alpha * (x - _stage1[c]);
            _stage2[c] += alpha * (_stage1[c] - _stage2[c]);
            buffer[offset + i] = _stage2[c] * volume;
        }
        return count;
    }
}

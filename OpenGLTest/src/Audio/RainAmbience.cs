using System;
using System.IO;
using NAudio.Wave;
using VoxelEngine.UI;

namespace VoxelEngine.Audio;

/// <summary>
/// The rain bed: one seamless loop played while it rains at the eye, as loud as the eased local rain
/// (<c>EyeAtmosphere.Weather.Rain</c>, which snow, dust and hell already zero), faded out by depth below the
/// top of the eye's column (<see cref="DepthFade"/>) and through the cloud slab (<see cref="CloudFade"/>), and
/// muffled by a low-pass whose cutoff follows the sky light at the eye (<see cref="CutoffHz"/>), so a roof, a
/// cave mouth or the water's surface dulls it before depth silences it. The loop is held in memory and mixed on
/// its own <see cref="AudioOutput"/>. Each client's own presentation, read from the weather and lighting it
/// already draws. Never throws out of the constructor: a missing file or audio device leaves it silent.
/// </summary>
public sealed class RainAmbience : IDisposable
{
    private readonly MuffledLoop? _loop;
    private readonly AudioOutput? _output;
    private float _volume;
    private float _cutoff = AudioConfig.RainOpenCutoffHz;
    private bool _disposed;

    /// <summary>False when the loop could not start; Update then does nothing.</summary>
    public bool Enabled { get; }

    /// <summary>The eased loop volume this frame.</summary>
    public float Volume => _volume;

    public RainAmbience(string path = AudioConfig.RainLoopPath)
    {
        try
        {
            if (!File.Exists(path))
            {
                Log.WriteLine($"Rain ambience disabled: missing '{path}'.");
                return;
            }
            _loop = new MuffledLoop(LoadLoop(path, out var format), format);
            _output = new AudioOutput(_loop.ToWaveProvider16());
            Enabled = true;
        }
        catch (Exception e)
        {
            Log.WriteLine($"Rain ambience disabled: {e.Message}");
            _loop = null;
        }
    }

    /// <summary>Another reader over the loop's samples with a volume and a filter of its own, null when the bed is
    /// silent: what the wind past a glider is made of (<see cref="GlideWind"/>).</summary>
    internal MuffledLoop? AnotherLoop() => _loop?.Another();

    /// <summary>
    /// The loudness the rain heads for, 0..1 before the setting: the <paramref name="rain"/> strength at the eye,
    /// faded by <paramref name="depthBelowGround"/> and by the eye's height <paramref name="eyeY"/>.
    /// </summary>
    internal static float TargetVolume(float rain, float depthBelowGround, float eyeY) =>
        MathUtils.Clamp01(rain) * DepthFade(depthBelowGround) * CloudFade(eyeY);

    /// <summary>1 at or above the top of the column, falling smoothly to 0 at <see cref="AudioConfig.RainFadeDepthBlocks"/> below.</summary>
    internal static float DepthFade(float depthBelowGround) =>
        1f - MathUtils.SmoothStep(0f, AudioConfig.RainFadeDepthBlocks, depthBelowGround);

    /// <summary>1 below the cloud slab, falling smoothly to 0 just above its top.</summary>
    internal static float CloudFade(float eyeY) =>
        1f - MathUtils.SmoothStep(WorldGenerationConfig.CloudSlabBottomY,
            WorldGenerationConfig.CloudSlabTopY + AudioConfig.RainCloudFadeAboveBlocks, eyeY);

    /// <summary>
    /// The low-pass cutoff for an <paramref name="openness"/> (the sky light at the eye, faded under water):
    /// <see cref="AudioConfig.RainMuffledCutoffHz"/> enclosed, <see cref="AudioConfig.RainOpenCutoffHz"/> in the
    /// open, geometric in between so each step of light changes the tone by the same musical interval.
    /// </summary>
    internal static float CutoffHz(float openness) =>
        AudioConfig.RainMuffledCutoffHz
        * MathF.Pow(AudioConfig.RainOpenCutoffHz / AudioConfig.RainMuffledCutoffHz, MathUtils.Clamp01(openness));

    /// <summary>
    /// Eases the loop toward the eye's state: <paramref name="rain"/> the local rain strength,
    /// <paramref name="skyLight"/> the sky light at the eye, <paramref name="underwater"/> how far under water it
    /// is, <paramref name="depthBelowGround"/> its depth below the column top and <paramref name="eyeY"/> its height.
    /// The ambience setting is applied directly, so a slider change is heard at once.
    /// </summary>
    public void Update(float rain, float skyLight, float underwater, float depthBelowGround, float eyeY, float deltaTime)
    {
        if (!Enabled || _disposed)
            return;
        var openness = MathUtils.Clamp01(skyLight) * (1f - MathUtils.Clamp01(underwater));
        _volume = MathUtils.Damp(_volume, TargetVolume(rain, depthBelowGround, eyeY), AudioConfig.RainEaseRate, deltaTime);
        _cutoff = MathUtils.Damp(_cutoff, CutoffHz(openness), AudioConfig.RainEaseRate, deltaTime);
        _loop!.Volume = _volume * AudioConfig.RainVolume * GameSettings.AmbienceVolume;
        _loop.CutoffHz = _cutoff;
    }

    /// <summary>
    /// Reads a 16-bit PCM .wav into interleaved samples. Internal as a test seam, so the shipped loop is proven
    /// playable.
    /// </summary>
    internal static short[] LoadLoop(string path, out WaveFormat format)
    {
        using var reader = new WaveFileReader(path);
        format = reader.WaveFormat;
        if (format.Encoding != WaveFormatEncoding.Pcm || format.BitsPerSample != 16 || format.Channels is not (1 or 2))
            throw new NotSupportedException($"rain loop must be 16-bit mono or stereo PCM, not {format}");
        var bytes = new byte[checked((int)reader.Length)];
        var total = 0;
        int read;
        while (total < bytes.Length && (read = reader.Read(bytes, total, bytes.Length - total)) > 0)
            total += read;
        var samples = new short[total / 2];
        Buffer.BlockCopy(bytes, 0, samples, 0, samples.Length * 2);
        return samples;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        _output?.Dispose();
    }

    /// <summary>
    /// Loops interleaved samples forever through a two-pole low-pass (two one-pole stages per channel) and a
    /// volume stage. The game thread writes <see cref="Volume"/> and <see cref="CutoffHz"/>; the audio thread
    /// reads them in <see cref="Read"/>.
    /// </summary>
    internal sealed class MuffledLoop(short[] samples, WaveFormat source) : ISampleProvider
    {
        private readonly float[] _stage1 = new float[source.Channels];
        private readonly float[] _stage2 = new float[source.Channels];
        private int _position;
        private volatile float _volume;
        private volatile float _cutoffHz = AudioConfig.RainOpenCutoffHz;

        public WaveFormat WaveFormat { get; } = WaveFormat.CreateIeeeFloatWaveFormat(source.SampleRate, source.Channels);

        /// <summary>A new loop over the same samples, silent and at its start.</summary>
        public MuffledLoop Another() => new(samples, WaveFormat);

        public float Volume { get => _volume; set => _volume = value; }
        public float CutoffHz { get => _cutoffHz; set => _cutoffHz = value; }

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
}

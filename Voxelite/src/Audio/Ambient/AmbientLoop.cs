using System;
using NAudio.Wave;
using VoxelEngine.UI;

namespace VoxelEngine.Audio.Ambient;

/// <summary>
/// One seamless bed of its own (<see cref="MuffledLoop"/> on an <see cref="AudioOutput"/>) that eases toward a loudness and a
/// low-pass cutoff: the winds. Never throws out of the constructor: without its file or an audio device it stays silent.
/// </summary>
internal sealed class AmbientLoop : IDisposable
{
    private readonly MuffledLoop? _loop;
    private readonly AudioOutput? _output;
    private readonly float _easeRate;
    private float _volume;
    private float _cutoff;

    /// <summary>The bed over the .wav at <paramref name="path"/>, silent at first and with the low-pass at
    /// <paramref name="cutoffHz"/>, easing by <paramref name="easeRate"/> a second.</summary>
    internal AmbientLoop(string path, float cutoffHz, float easeRate)
    {
        _cutoff = cutoffHz;
        _easeRate = easeRate;
        try
        {
            var loop = MuffledLoop.Load(path);
            _output = new AudioOutput(loop.ToWaveProvider16());
            _loop = loop;
        }
        catch (Exception e)
        {
            Log.WriteLine($"Ambient loop '{path}' disabled: {e.Message}");
        }
    }

    /// <summary>Eases toward <paramref name="volume"/> and <paramref name="cutoffHz"/>; the ambience setting and
    /// <paramref name="gain"/> (the loop's level, what music leaves of it) apply at once.</summary>
    internal void Update(float volume, float cutoffHz, float gain, float deltaTime)
    {
        if (_loop == null) return;
        _volume = MathUtils.Damp(_volume, volume, _easeRate, deltaTime);
        _cutoff = MathUtils.Damp(_cutoff, cutoffHz, _easeRate, deltaTime);
        _loop.Volume = _volume * gain * GameSettings.AmbienceGain;
        _loop.CutoffHz = _cutoff;
    }

    public void Dispose() => _output?.Dispose();
}

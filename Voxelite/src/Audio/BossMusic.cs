using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NAudio.Wave;
using VoxelEngine.Content;
using VoxelEngine.UI;

namespace VoxelEngine.Audio;

/// <summary>
/// The music of a boss fight: the track the nearest boss names (<see cref="Entities.BossSelection.MusicNear"/>), from its
/// start while that boss fights, faded out once it is dead, asleep or far. Each client's own presentation, read from the
/// bosses it already mirrors. A track is decoded in the background as soon as its boss is there, asleep or far, and kept.
/// Never throws: without an audio device or a readable file it stays silent. Main thread only.
/// </summary>
internal sealed class BossMusic : IDisposable
{
    private readonly Dictionary<string, Task<short[]?>> _decoded = [];
    private string? _playing;
    private MusicLoop? _loop;
    private AudioOutput? _output;
    private bool _broken;
    private bool _fighting;

    /// <summary>Whether music plays and is meant to be heard: from a track's start until no boss fights any more and it fades
    /// out (one boss's track giving way to another's is no end), and never with the music setting at nothing. The ambience
    /// gives way to it (<see cref="MusicDuck"/>).</summary>
    internal bool IsPlaying => _loop != null && _fighting && GameSettings.MusicVolume > 0f;

    /// <summary>One frame: <paramref name="near"/> is the track of the nearest boss and whether it fights within reach,
    /// null without one.</summary>
    internal void Update((string Track, bool Fighting)? near)
    {
        if (_broken) return;
        if (near is { } boss) Decode(boss.Track);
        var wanted = near is { Fighting: true } fight ? fight.Track : null;
        _fighting = wanted != null;
        if (_loop != null)
        {
            _loop.Target = wanted == _playing ? GameSettings.MusicVolume : 0f;
            if (wanted == _playing || !_loop.IsSilent) return;
            Stop();
        }
        if (wanted != null && _decoded[wanted] is { IsCompletedSuccessfully: true, Result: { } samples }) Start(wanted, samples);
    }

    private void Decode(string track)
    {
        if (_decoded.ContainsKey(track)) return;
        _decoded[track] = !ContentRegistry.MusicTracks.TryGetValue(track, out var file)
            ? Task.FromResult<short[]?>(null)
            : Task.Run(short[]? () =>
            {
                try
                {
                    return AmbienceManager.Decode(file.Path);
                }
                catch (Exception e)
                {
                    Log.Warn($"Music '{file.Path}' cannot be played: {e.Message}");
                    return null;
                }
            });
    }

    private void Start(string track, short[] samples)
    {
        try
        {
            _loop = new MusicLoop(samples, ContentRegistry.MusicTracks[track].LoopSeconds) { Target = GameSettings.MusicVolume };
            _output = new AudioOutput(_loop.ToWaveProvider16());
            _playing = track;
        }
        catch (Exception e)
        {
            Log.WriteLine($"Music disabled: {e.Message}");
            _broken = true;
            _loop = null;
        }
    }

    private void Stop()
    {
        _output?.Dispose();
        (_output, _loop, _playing) = (null, null, null);
    }

    public void Dispose() => Stop();
}

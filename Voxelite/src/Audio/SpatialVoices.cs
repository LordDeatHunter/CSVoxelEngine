using System;
using System.Collections.Generic;
using System.Numerics;
using Silk.NET.OpenAL;

namespace VoxelEngine.Audio;

/// <summary>
/// The positional one-shots: a fixed pool of OpenAL sources of the shared <see cref="AudioDevice"/>, each playing a
/// mono clip at a world position. OpenAL Soft renders them in true 3D against the listener's position and orientation
/// (<see cref="SetListener"/>): with HRTF on (<see cref="AudioDevice.SetHrtf"/>) a sound is placed in front, behind,
/// above or below the head over headphones, without it only panned between the speakers. The distance falloff is the
/// game's own (<see cref="SoundFalloff"/>, applied as each play's gain), so the context runs with no distance model.
/// A play with every source busy takes the one started longest ago, never one that loops (<see cref="StartLoop"/>). While the listener's head is under water every
/// voice plays through one EFX low-pass filter (<see cref="SetMuffle"/>, <see cref="UnderwaterMuffle"/>); an OpenAL
/// without EFX plays them clear. Main thread only; throws from the constructor when no device opens.
/// </summary>
internal sealed unsafe class SpatialVoices : IDisposable
{
    private readonly AL _al;
    private readonly uint[] _sources;
    // When each source last started (a play counter), so the oldest is the one a full pool gives up
    private readonly long[] _startedAt;
    // The sources a loop holds until StopLoop: no one-shot takes them over
    private readonly bool[] _looping;
    private readonly List<uint> _buffers = [];
    private long _plays;
    private bool _warned;
    private bool _disposed;

    // EFX (ALC_EXT_EFX): one low-pass filter object shared by every voice as its direct filter
    private const int AlFilterType = 0x8001;
    private const int AlFilterLowpass = 0x0001;
    private const int AlLowpassGain = 0x0001;
    private const int AlLowpassGainHf = 0x0002;
    private const int AlDirectFilter = 0x20005;
    private const float MuffleEpsilon = 0.004f;
    private readonly delegate* unmanaged[Cdecl]<uint, int, float, void> _filterf;
    private readonly delegate* unmanaged[Cdecl]<int, uint*, void> _deleteFilters;
    private readonly uint _filter;
    // The muffle the filter was last set to; negative before the first set
    private float _muffle = -1f;

    public SpatialVoices(int count)
    {
        _al = AudioDevice.Acquire();
        try
        {
            _al.DistanceModel(DistanceModel.None);
            _sources = _al.GenSources(count);
            _startedAt = new long[count];
            _looping = new bool[count];
            var error = _al.GetError();
            if (error != AudioError.NoError)
                throw new InvalidOperationException($"OpenAL refused the 3D voices ({error})");

            var genFilters = (delegate* unmanaged[Cdecl]<int, uint*, void>)_al.GetProcAddress("alGenFilters");
            var filteri = (delegate* unmanaged[Cdecl]<uint, int, int, void>)_al.GetProcAddress("alFilteri");
            _filterf = (delegate* unmanaged[Cdecl]<uint, int, float, void>)_al.GetProcAddress("alFilterf");
            _deleteFilters = (delegate* unmanaged[Cdecl]<int, uint*, void>)_al.GetProcAddress("alDeleteFilters");
            if (genFilters != null && filteri != null && _filterf != null && _deleteFilters != null)
            {
                uint filter;
                genFilters(1, &filter);
                filteri(filter, AlFilterType, AlFilterLowpass);
                if (_al.GetError() == AudioError.NoError) _filter = filter;
            }
            if (_filter == 0)
                Log.WriteLine("Audio: this OpenAL has no EFX filters; 3D sounds are not muffled under water");
        }
        catch
        {
            AudioDevice.Release();
            throw;
        }
    }

    /// <summary>Uploads a mono 16-bit clip at <see cref="SfxMixer.SampleRate"/> as an OpenAL buffer to play from;
    /// it lives until <see cref="Dispose"/>.</summary>
    public uint CreateBuffer(short[] mono)
    {
        var buffer = _al.GenBuffer();
        fixed (short* data = mono)
            _al.BufferData(buffer, BufferFormat.Mono16, data, mono.Length * sizeof(short), SfxMixer.SampleRate);
        _buffers.Add(buffer);
        return buffer;
    }

    /// <summary>Where the sounds are heard from: the eye, the unit direction it looks and its unit up.</summary>
    public void SetListener(Vector3 eye, Vector3 forward, Vector3 up)
    {
        _al.SetListenerProperty(ListenerVector3.Position, eye.X, eye.Y, eye.Z);
        var orientation = stackalloc float[] { forward.X, forward.Y, forward.Z, up.X, up.Y, up.Z };
        _al.SetListenerProperty(ListenerFloatArray.Orientation, orientation);
    }

    /// <summary>How muffled every voice is, 0 (in the air) to 1 (the listener's head under water): the shared
    /// low-pass filter's level and highs (<see cref="UnderwaterMuffle.Gain"/>, <see cref="UnderwaterMuffle.GainHf"/>),
    /// set again on each voice, which is how a playing source takes a filter's change.</summary>
    public void SetMuffle(float amount)
    {
        if (_disposed || _filter == 0 || MathF.Abs(amount - _muffle) < MuffleEpsilon) return;
        _muffle = amount;
        _filterf(_filter, AlLowpassGain, UnderwaterMuffle.Gain(amount));
        _filterf(_filter, AlLowpassGainHf, UnderwaterMuffle.GainHf(amount));
        foreach (var source in _sources)
            _al.SetSourceProperty(source, (SourceInteger)AlDirectFilter, (int)_filter);
        _al.GetError();
    }

    /// <summary>Plays <paramref name="buffer"/> once at <paramref name="position"/> with <paramref name="gain"/>.</summary>
    public void Play(uint buffer, Vector3 position, float gain, float pitch = 1f)
    {
        if (_disposed || PickVoice() is not (>= 0 and var voice)) return;
        Start(voice, buffer, position, gain, pitch, loop: false);
    }

    /// <summary>Plays <paramref name="buffer"/> over and over on a voice of its own until <see cref="StopLoop"/>. Returns
    /// that voice, or -1 when none can be had.</summary>
    public int StartLoop(uint buffer, Vector3 position, float gain, float pitch)
    {
        if (_disposed || PickVoice() is not (>= 0 and var voice)) return -1;
        Start(voice, buffer, position, gain, pitch, loop: true);
        return voice;
    }

    /// <summary>Moves a running loop and sets its loudness and pitch.</summary>
    public void SetLoop(int voice, Vector3 position, float gain, float pitch)
    {
        if (_disposed || !_looping[voice]) return;
        _al.SetSourceProperty(_sources[voice], SourceVector3.Position, position.X, position.Y, position.Z);
        _al.SetSourceProperty(_sources[voice], SourceFloat.Gain, MathUtils.Clamp01(gain));
        _al.SetSourceProperty(_sources[voice], SourceFloat.Pitch, pitch);
    }

    /// <summary>Ends a loop and gives its voice back.</summary>
    public void StopLoop(int voice)
    {
        if (_disposed || !_looping[voice]) return;
        _al.SourceStop(_sources[voice]);
        _looping[voice] = false;
    }

    private void Start(int voice, uint buffer, Vector3 position, float gain, float pitch, bool loop)
    {
        var source = _sources[voice];
        _al.SourceStop(source);
        _al.SetSourceProperty(source, SourceBoolean.Looping, loop);
        _looping[voice] = loop;
        _al.SetSourceProperty(source, SourceInteger.Buffer, buffer);
        _al.SetSourceProperty(source, SourceVector3.Position, position.X, position.Y, position.Z);
        _al.SetSourceProperty(source, SourceFloat.Gain, MathUtils.Clamp01(gain));
        _al.SetSourceProperty(source, SourceFloat.Pitch, pitch);
        _al.SourcePlay(source);
        _startedAt[voice] = ++_plays;
        var error = _al.GetError();
        if (error == AudioError.NoError || _warned) return;
        _warned = true;
        Log.Warn($"Audio: OpenAL refused a 3D sound ({error}); further refusals stay quiet");
    }

    // A source that is not playing, else the one-shot started longest ago; -1 when loops hold them all
    private int PickVoice()
    {
        var oldest = -1;
        for (var i = 0; i < _sources.Length; i++)
        {
            if (_looping[i]) continue;
            _al.GetSourceProperty(_sources[i], GetSourceInteger.SourceState, out var state);
            if (state != (int)SourceState.Playing) return i;
            if (oldest < 0 || _startedAt[i] < _startedAt[oldest]) oldest = i;
        }
        return oldest;
    }

    /// <summary>Stops every voice and frees the sources, then the clip buffers (detached first, since OpenAL refuses
    /// to delete a buffer a source still holds).</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var source in _sources)
        {
            _al.SourceStop(source);
            _al.SetSourceProperty(source, SourceInteger.Buffer, 0u);
            if (_filter != 0) _al.SetSourceProperty(source, (SourceInteger)AlDirectFilter, 0);
        }
        _al.DeleteSources(_sources);
        if (_filter != 0)
        {
            var filter = _filter;
            _deleteFilters(1, &filter);
        }
        if (_buffers.Count > 0) _al.DeleteBuffers(_buffers.ToArray());
        AudioDevice.Release();
    }
}

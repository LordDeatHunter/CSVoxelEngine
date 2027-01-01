using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Audio;

/// <summary>
/// The sounds that go on for as long as something does (a fire, a machine's hum, a rope reeled in). Whatever makes one says
/// so again every tick (<see cref="Hold"/>); the loop eases in, follows its source, and eases out once nobody holds it
/// any more, so nothing has to be told to stop: a paused game, a broken machine and a closed world all fall silent by
/// themselves. All the sources of one group share one voice of <see cref="SpatialVoices"/>, as loud as the loudest of them
/// and placed between them by how loud each is, so a burning forest is one crackle and not a hundred. Main thread only.
/// </summary>
internal sealed class HeldLoops(SpatialVoices voices)
{
    private sealed class Loop
    {
        public required uint Buffer { get; init; }
        public int Voice = -1;
        // The holds since the last update: their loudest gain, and their places and pitches weighted by gain
        public float Loudest;
        public float Weight;
        public Vector3 Places;
        public float Pitches;
        // What it eases toward, and the time that still stands without a new hold
        public float Target;
        public Vector3 Place;
        public float Pitch;
        public float Grace;
        public float Gain;
    }

    private readonly Dictionary<string, Loop> _loops = new(StringComparer.Ordinal);

    /// <summary>One source of the loop <paramref name="group"/> sounds this tick at <paramref name="position"/>, heard with
    /// <paramref name="gain"/> at <paramref name="pitch"/>; <paramref name="buffer"/> is the clip a loop not running yet
    /// starts on.</summary>
    public void Hold(string group, uint buffer, Vector3 position, float gain, float pitch)
    {
        if (gain <= 0f) return;
        if (!_loops.TryGetValue(group, out var loop)) _loops[group] = loop = new Loop { Buffer = buffer };
        loop.Loudest = MathF.Max(loop.Loudest, gain);
        loop.Weight += gain;
        loop.Places += position * gain;
        loop.Pitches += pitch * gain;
    }

    /// <summary>One frame: takes the holds since the last, eases every loop and stops the ones that faded out.</summary>
    public void Update(float deltaTime, float volume)
    {
        foreach (var (group, loop) in _loops)
        {
            if (loop.Weight > 0f)
            {
                var place = loop.Places / loop.Weight;
                // Another source taking over slides the sound across rather than jumping it
                loop.Place = loop.Voice < 0 ? place : Vector3.Lerp(loop.Place, place, 1f - MathF.Exp(-AudioConfig.LoopMoveRate * deltaTime));
                var pitch = loop.Pitches / loop.Weight;
                loop.Pitch = loop.Voice < 0 ? pitch : MathUtils.Damp(loop.Pitch, pitch, AudioConfig.LoopEaseRate, deltaTime);
                loop.Target = loop.Loudest;
                loop.Grace = AudioConfig.LoopHoldSeconds;
                loop.Loudest = loop.Weight = loop.Pitches = 0f;
                loop.Places = Vector3.Zero;
            }
            else if ((loop.Grace -= deltaTime) <= 0f) loop.Target = 0f;

            loop.Gain = MathUtils.Damp(loop.Gain, loop.Target, AudioConfig.LoopEaseRate, deltaTime);
            if (loop.Target <= 0f && loop.Gain < AudioConfig.LoopSilentGain)
            {
                if (loop.Voice >= 0) voices.StopLoop(loop.Voice);
                _loops.Remove(group);
                continue;
            }
            if (loop.Voice < 0) loop.Voice = voices.StartLoop(loop.Buffer, loop.Place, loop.Gain * volume, loop.Pitch);
            else voices.SetLoop(loop.Voice, loop.Place, loop.Gain * volume, loop.Pitch);
        }
    }
}

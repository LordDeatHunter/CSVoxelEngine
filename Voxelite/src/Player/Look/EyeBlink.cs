using System;
using VoxelEngine.Config;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Player.Look;

/// <summary>
/// When a character blinks, as a pure function of its clock and a seed (<see cref="BlinkConfig"/>). Time is cut into beats of one
/// mean gap, each with one blink somewhere in its first part, so that two blinks are never nearer or farther apart than the
/// configured gaps; the seed shifts the beats too, so characters on one clock blink apart. At time 0 the eyes are open. GL-free.
/// </summary>
public static class EyeBlink
{
    private const float BeatSeconds = (BlinkConfig.MinGapSeconds + BlinkConfig.MaxGapSeconds) * 0.5f;
    private const float SpreadSeconds = (BlinkConfig.MaxGapSeconds - BlinkConfig.MinGapSeconds) * 0.5f;
    private const float BlinkSeconds = 2f * BlinkConfig.HalfSeconds + BlinkConfig.ShutSeconds;

    /// <summary>The lids of the character of <paramref name="seed"/> at <paramref name="seconds"/> of its clock.</summary>
    public static EyeLids At(float seconds, int seed)
    {
        // The first beat begins after time 0, up to a whole one later
        var time = seconds - (1f - SplitMix64.Unit(SplitMix64.Hash(-1, 0, seed), 0)) * BeatSeconds;
        if (time < 0f) return EyeLids.Open;
        var beat = (int)MathF.Floor(time / BeatSeconds);
        var hash = SplitMix64.Hash(beat, 0, seed);
        var into = time - beat * BeatSeconds - SplitMix64.Unit(hash, 0) * SpreadSeconds;
        const float again = BlinkSeconds + BlinkConfig.DoubleRestSeconds;
        if (into >= again && SplitMix64.Unit(hash, 1) < BlinkConfig.DoubleShare) into -= again;
        if (into is < 0f or >= BlinkSeconds) return EyeLids.Open;
        return into is >= BlinkConfig.HalfSeconds and < BlinkConfig.HalfSeconds + BlinkConfig.ShutSeconds ? EyeLids.Shut : EyeLids.Half;
    }
}

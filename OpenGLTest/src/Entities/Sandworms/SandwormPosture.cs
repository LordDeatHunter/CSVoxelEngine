using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// What the worm's body does beyond trailing its head (GL-free). A stretch hanging in the air falls to the sand as soon as
/// the head no longer carries it through a leap, so a head that stops never leaves the body hanging where it was. A worm
/// that calls holds its neck up like a snake, one that slams swings its tail up over its target and down on it, and one that
/// coils lays its body in a ring. A function of the <see cref="SandwormStance"/> alone, so the server and a client's mirror
/// pose the same body.
/// </summary>
internal static class SandwormPosture
{
    // The first segment the tail swings about, and the last of the neck that rears
    private const int TailRoot = 5;
    private const int NeckEnd = 4;

    /// <summary>Whether a worm in <paramref name="phase"/> flies <paramref name="seconds"/> into it, its body arching after
    /// its head.</summary>
    public static bool Flies(SandwormPhase phase, float seconds) =>
        phase is SandwormPhase.Breach or SandwormPhase.Air
        || (phase == SandwormPhase.Leap && seconds >= SandwormConfig.LeapWindupSeconds);

    /// <summary>The height a segment's center rests at on the sand at <paramref name="ground"/>.</summary>
    public static float RestOn(float ground, int index) =>
        ground + SandwormConfig.HeadRadiusBlocks * SandwormChain.ScaleOf(index) * SandwormConfig.RestShare;

    /// <summary>One frame of the body; <paramref name="ground"/> is the sand's height under each segment.</summary>
    public static void Shape(SandwormChain chain, in SandwormStance stance, ReadOnlySpan<float> ground, float deltaTime)
    {
        if (Flies(stance.Phase, stance.Seconds)) return;
        var drop = SandwormConfig.SettleSpeed * deltaTime;
        var last = chain.Count - 1;
        switch (stance.Phase)
        {
            case SandwormPhase.Call:
                chain.Settle(ground, drop, NeckEnd, last);
                chain.Rear(stance.Facing, NeckEnd, MathUtils.SmoothStep(0f, SandwormConfig.RearSeconds, stance.Seconds));
                return;
            case SandwormPhase.TailSlam when stance.Seconds < SandwormConfig.TailSlamWindupSeconds + SandwormConfig.TailLieSeconds:
                chain.Settle(ground, drop, 1, TailRoot);
                var over = stance.Point with { Y = RestOn(stance.Point.Y, last) + TailHeight(stance.Seconds) };
                chain.ReachTail(TailRoot, Vector3.Lerp(chain[last], over,
                    MathUtils.SmoothStep(0f, SandwormConfig.TailSlamWindupSeconds * 0.4f, stance.Seconds)));
                return;
            case SandwormPhase.Coil:
                chain.Settle(ground, drop, 1, last);
                chain.Wrap(stance.Point, SandwormConfig.CoilSpeed * stance.Seconds, ground);
                return;
            default:
                chain.Settle(ground, drop, 1, last);
                return;
        }
    }

    /// <summary>How high over the sand the tail is held <paramref name="seconds"/> into a slam: up over most of the windup,
    /// and down in its last moment.</summary>
    public static float TailHeight(float seconds)
    {
        const float fall = SandwormConfig.TailSlamWindupSeconds - SandwormConfig.TailFallSeconds;
        var up = MathUtils.SmoothStep(0f, fall * 0.7f, seconds);
        var down = MathUtils.Clamp01((seconds - fall) / SandwormConfig.TailFallSeconds);
        return SandwormConfig.TailRiseBlocks * up * (1f - down * down);
    }
}

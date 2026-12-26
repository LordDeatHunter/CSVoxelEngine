using System;
using System.Numerics;

namespace VoxelEngine.Entities.Sandworms;

/// <summary>
/// What the worm's body does beyond trailing its head (GL-free): a stretch hanging in the air falls to the sand as soon
/// as the head no longer carries it through a leap, so a head that stops never leaves the body hanging where it was. A
/// function of the phase alone, so the server and a client's mirror pose the same body.
/// </summary>
internal static class SandwormPosture
{
    /// <summary>Whether a worm in <paramref name="phase"/> flies, its body arching after its head.</summary>
    public static bool Flies(SandwormPhase phase) => phase is SandwormPhase.Breach or SandwormPhase.Air;

    /// <summary>The height a segment's center rests at on the sand at <paramref name="ground"/>.</summary>
    public static float RestOn(float ground, int index) =>
        ground + SandwormConfig.HeadRadiusBlocks * SandwormChain.ScaleOf(index) * SandwormConfig.RestShare;

    /// <summary>One frame of the body of a worm in <paramref name="phase"/>; <paramref name="ground"/> is the sand's height
    /// under each segment.</summary>
    public static void Shape(SandwormChain chain, SandwormPhase phase, ReadOnlySpan<float> ground, float deltaTime)
    {
        if (Flies(phase)) return;
        chain.Settle(ground, SandwormConfig.SettleSpeed * deltaTime, chain.Count - 1);
    }
}

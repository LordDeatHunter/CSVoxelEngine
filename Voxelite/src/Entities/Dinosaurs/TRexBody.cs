using System;
using System.Numerics;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>Where the parts of a T-rex are as it stands, bites and lies, and what each of its blows reaches from there.
/// GL-free.</summary>
public static class TRexBody
{
    // The head, the neck, the chest, the hips, the tail and the legs
    private static readonly BodyPart[] StandingParts =
    [
        new(4.4f, 0f, 4.7f, 0.95f, 0.8f), new(2.7f, 0f, 4.4f, 0.9f, 0.9f), new(0.8f, 0f, 3.6f, 1.2f, 1.2f),
        new(-1.2f, 0f, 3.4f, 1.1f, 1.1f), new(-3.4f, 0f, 3.2f, 0.7f, 0.6f), new(-5.2f, 0f, 3f, 0.45f, 0.4f),
        new(-0.5f, 0f, 1.2f, 1.2f, 1.2f),
    ];

    private static readonly BodyPart[] JawsDownParts =
    [
        new(5.2f, 0f, 1.2f, 1.1f, 1f), new(3f, 0f, 2.6f, 1f, 1.1f), new(0.8f, 0f, 3.4f, 1.2f, 1.2f),
        new(-1.2f, 0f, 3.6f, 1.1f, 1.1f), new(-3.4f, 0f, 3.8f, 0.7f, 0.6f), new(-0.5f, 0f, 1.2f, 1.2f, 1.2f),
    ];

    private static readonly BodyPart[] LyingParts =
    [
        new(4.3f, -1.4f, 0.8f, 1f, 0.8f), new(2.6f, -0.6f, 1.1f, 1f, 1.1f), new(0.8f, 0f, 1.3f, 1.4f, 1.3f),
        new(-1.2f, 0f, 1.2f, 1.4f, 1.2f), new(-3.4f, 0f, 0.7f, 0.8f, 0.7f), new(-5.2f, 0f, 0.5f, 0.6f, 0.5f),
    ];

    /// <summary>On its feet, the head high.</summary>
    public static ReadOnlySpan<BodyPart> Standing => StandingParts;

    /// <summary>On its feet, the jaws at the ground (a bite, a hold, a charge, a daze).</summary>
    public static ReadOnlySpan<BodyPart> JawsDown => JawsDownParts;

    /// <summary>Asleep.</summary>
    public static ReadOnlySpan<BodyPart> Lying => LyingParts;

    /// <summary>Where an eye <paramref name="to"/> from its feet is for a body facing the unit
    /// <paramref name="forward"/>: ahead (negative behind), to either side, and how far the feet under that eye are over its
    /// own.</summary>
    public static (float Ahead, float Across, float Rise) Local(Vector3 to, Vector3 forward) =>
        (to.X * forward.X + to.Z * forward.Z, MathF.Abs(to.Z * forward.X - to.X * forward.Z), to.Y - Player.Camera.EyeHeight);

    /// <summary>Whether <paramref name="blow"/> of a body at <paramref name="feet"/> facing <paramref name="forward"/> reaches
    /// a player whose eye is at <paramref name="eye"/>, whatever stands between.</summary>
    public static bool Reaches(TRexBlow blow, Vector3 feet, Vector3 forward, Vector3 eye)
    {
        var to = eye - feet;
        var (ahead, across, rise) = Local(to, forward);
        if (blow == TRexBlow.Roar) return to.LengthSquared() <= TRexConfig.RoarRadiusBlocks * TRexConfig.RoarRadiusBlocks;
        if (blow == TRexBlow.Stomp)
            return MobTargets.InShockwave(feet + forward * TRexConfig.StompAheadBlocks, eye, TRexConfig.StompRadiusBlocks,
                TRexConfig.StompHeightBlocks);
        if (rise < -TRexConfig.LowBlocks) return false;
        return blow switch
        {
            TRexBlow.Bite => ahead is >= TRexConfig.BiteNearBlocks and <= TRexConfig.BiteFarBlocks
                             && across <= TRexConfig.BiteHalfWidthBlocks && rise <= TRexConfig.BiteHighBlocks,
            TRexBlow.Grab => ahead is >= TRexConfig.GrabNearBlocks and <= TRexConfig.GrabFarBlocks
                             && across <= TRexConfig.GrabHalfWidthBlocks && rise <= TRexConfig.GrabHighBlocks,
            TRexBlow.Tail => ahead < 0.8f && rise <= TRexConfig.TailHighBlocks
                             && ahead * ahead + across * across <= TRexConfig.TailReachBlocks * TRexConfig.TailReachBlocks,
            _ => false,
        };
    }
}

using System;
using System.Collections.Generic;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The Magma Elemental's pattern book (GL-free, pure): each phase's phrases, authored runs of attacks that end in one
/// heavy attack (after which it is spent), and the rule that picks the next one. A phase opens with its first phrase,
/// which shows what the phase adds; after that the pick is random among the others, never the phrase just played. A
/// close attack with nobody in reach of the arms is played as its ranged stand-in (<see cref="AtRange"/>), and every
/// phase's book holds ranged attacks of its own (<see cref="IsRanged"/>), aimed at the fighters standing farthest off.
/// </summary>
public static class MagmaPhrases
{
    private static readonly MagmaAttack[][][] Book =
    [
        // Phase 1 teaches one move at a time
        [
            [MagmaAttack.Slam, MagmaAttack.Slam, MagmaAttack.Smash],
            [MagmaAttack.Sweep, MagmaAttack.Surge],
            [MagmaAttack.Slam, MagmaAttack.Sweep, MagmaAttack.Erupt],
            [MagmaAttack.Spit, MagmaAttack.Lance, MagmaAttack.Smash],
        ],
        // Phase 2 combines them and adds the delayed crush
        [
            [MagmaAttack.Slam, MagmaAttack.Slam, MagmaAttack.Crush, MagmaAttack.Erupt],
            [MagmaAttack.Sweep, MagmaAttack.Lance, MagmaAttack.Surge],
            [MagmaAttack.Slam, MagmaAttack.Sweep, MagmaAttack.Crush, MagmaAttack.Smash],
            [MagmaAttack.Barrage, MagmaAttack.Sweep, MagmaAttack.Erupt],
        ],
        // Phase 3 is the last stretch: longer runs and the cataclysm
        [
            [MagmaAttack.Sweep, MagmaAttack.Sweep, MagmaAttack.Cataclysm],
            [MagmaAttack.Slam, MagmaAttack.Slam, MagmaAttack.Crush, MagmaAttack.Smash],
            [MagmaAttack.Geysers, MagmaAttack.Sweep, MagmaAttack.Crush, MagmaAttack.Surge],
            [MagmaAttack.Slam, MagmaAttack.Sweep, MagmaAttack.Slam, MagmaAttack.Erupt],
            [MagmaAttack.Lance, MagmaAttack.Crush, MagmaAttack.Cataclysm],
            [MagmaAttack.Barrage, MagmaAttack.Slam, MagmaAttack.Lance, MagmaAttack.Smash],
        ],
    ];

    /// <summary>The phrases of <paramref name="phase"/> (1..3, clamped).</summary>
    public static IReadOnlyList<MagmaAttack[]> Of(int phase) => Book[MagmaElementalConfig.PhaseIndex(phase)];

    /// <summary>
    /// The index of the phrase to play after <paramref name="last"/> in <paramref name="phase"/>: the phase's opener
    /// when none was played yet (<paramref name="last"/> below 0), else a random other one, never <paramref name="last"/>
    /// again.
    /// </summary>
    public static int Next(int phase, int last, Random random)
    {
        var count = Of(phase).Count;
        if (last < 0 || last >= count) return 0;
        var pick = random.Next(count - 1);
        return pick >= last ? pick + 1 : pick;
    }

    /// <summary>Whether <paramref name="attack"/> is heavy: it ends its phrase and leaves the body spent.</summary>
    public static bool IsHeavy(MagmaAttack attack) =>
        attack is MagmaAttack.Smash or MagmaAttack.Surge or MagmaAttack.Erupt or MagmaAttack.Cataclysm;

    /// <summary>Whether <paramref name="attack"/> needs a target in reach of the arms.</summary>
    public static bool IsClose(MagmaAttack attack) =>
        attack is MagmaAttack.Slam or MagmaAttack.Crush or MagmaAttack.Sweep;

    /// <summary>Whether <paramref name="attack"/> is aimed at the fighters standing farthest off.</summary>
    public static bool IsRanged(MagmaAttack attack) =>
        attack is MagmaAttack.Spit or MagmaAttack.Lance or MagmaAttack.Barrage or MagmaAttack.Geysers;

    /// <summary>What a close <paramref name="attack"/> becomes with nobody in reach, so standing off is no shelter: a
    /// slam a lance, a sweep a barrage, the crush geysers; any other attack is itself.</summary>
    public static MagmaAttack AtRange(MagmaAttack attack) => attack switch
    {
        MagmaAttack.Slam => MagmaAttack.Lance,
        MagmaAttack.Sweep => MagmaAttack.Barrage,
        MagmaAttack.Crush => MagmaAttack.Geysers,
        _ => attack,
    };
}

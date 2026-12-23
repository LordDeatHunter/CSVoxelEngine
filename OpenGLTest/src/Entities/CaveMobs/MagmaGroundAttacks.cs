using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The marks of the Magma Elemental's two attacks that run over the deck itself (GL-free): the surge down a walk and
/// the eruption round the deck's round part. Between them they cover every part of the deck, on disjoint ground, so
/// each drives the fighters onto the other's: off a walk onto the ring or the gallery, off the ring onto a walk.
/// </summary>
internal static class MagmaGroundAttacks
{
    // Where the surge stops and the eruption's sectors begin, so the two never mark the same ground
    private const float Seam = MagmaArena.RimRadius + MagmaElementalConfig.EruptOuterMargin;

    private static Vector2 Flat(IMobTarget fighter) => new(fighter.Eye.X, fighter.Eye.Z);

    /// <summary>
    /// The walk holding the most <paramref name="fighters"/> (the one nearest <paramref name="focus"/> with nobody on
    /// one), and from phase 2 the walk opposite: each marked in segments from its tip at the gallery to the deck's
    /// rim, the front reaching one after another from <paramref name="impact"/> seconds on.
    /// </summary>
    public static void LaySurge(MagmaElemental boss, MagmaArena arena, IReadOnlyList<IMobTarget> fighters, IMobTarget focus,
        float impact)
    {
        Span<int> onArm = stackalloc int[4];
        foreach (var fighter in fighters)
            if (arena.TryArm(Flat(fighter), MagmaElementalConfig.SurgeMargin, out var held, out _)) onArm[held]++;
        var arm = arena.NearestArm(Flat(focus));
        for (var a = 0; a < 4; a++)
            if (onArm[a] > onArm[arm]) arm = a;
        LaySurgeArm(boss, arena, arm, impact);
        if (boss.Phase >= 2) LaySurgeArm(boss, arena, (arm + 2) % 4, impact);
    }

    private static void LaySurgeArm(MagmaElemental boss, MagmaArena arena, int arm, float impact)
    {
        const float length = MagmaElementalConfig.SurgeSegmentBlocks;
        var direction = arena.ArmDirection(arm);
        var inward = arena.ArmYaw(arm) + MathF.PI;
        var segments = (int)MathF.Ceiling((MagmaArena.WalkTip - Seam) / length);
        for (var s = 0; s < segments; s++)
        {
            var outer = MagmaArena.WalkTip - s * length;
            var span = MathF.Min(length, outer - Seam);
            var start = arena.Center + direction * outer;
            var height = arena.HeightAt(arena.Center + direction * (outer - span * 0.5f));
            boss.Lay(MagmaMark.Strip(MagmaMarkKind.Surge, new Vector3(start.X, height, start.Y), inward, span,
                MagmaArena.WalkHalfWidth + MagmaElementalConfig.SurgeMargin,
                impact + (s + 1) * MagmaElementalConfig.SurgeSegmentSeconds, MagmaElementalConfig.SurgeSegmentSeconds));
        }
    }

    /// <summary>
    /// The sectors of the deck's round part, from the well's edge to its rim, bursting one after another from the one
    /// <paramref name="focus"/> stands in, the way round given by <paramref name="clockwise"/>.
    /// </summary>
    public static void LayEruption(MagmaElemental boss, MagmaArena arena, IMobTarget focus, bool clockwise, float impact)
    {
        var first = arena.SectorOf(Flat(focus));
        var way = clockwise ? 1 : -1;
        var gap = MagmaElementalConfig.EruptGapSeconds[MagmaElementalConfig.PhaseIndex(boss.Phase)];
        var center = new Vector3(arena.Center.X, arena.DeckTop, arena.Center.Y);
        const int sectors = MagmaElementalConfig.EruptSectors;
        for (var k = 0; k < sectors; k++)
        {
            var sector = ((first + way * k) % sectors + sectors) % sectors;
            boss.Lay(MagmaMark.Sector(MagmaMarkKind.Eruption, center, arena.SectorYaw(sector), MagmaArena.WellRadius, Seam,
                MagmaArena.SectorSpan * 0.5f, impact + k * gap, MagmaElementalConfig.EruptFillSeconds));
        }
    }
}

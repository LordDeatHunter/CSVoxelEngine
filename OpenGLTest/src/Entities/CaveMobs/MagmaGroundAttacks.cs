using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Player;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.Entities.CaveMobs;

/// <summary>
/// The marks of the Magma Elemental's two attacks that run over the deck itself (GL-free): the surge down a walk and
/// the eruption round the deck's round part. Between them they cover every part of the deck, on disjoint ground, so
/// each drives the fighters onto the other's: off a walk onto the ring or the gallery, off the ring onto a walk. A rib
/// (<see cref="VolcanoRib"/>) is struck with the piece it grows from, under a mark of its own at its own height: standing
/// out on one is no way round either attack.
/// </summary>
internal static class MagmaGroundAttacks
{
    // Where the surge stops and the eruption's sectors begin, so the two never mark the same ground
    private const float Seam = MagmaArena.RimRadius + MagmaElementalConfig.EruptOuterMargin;

    // Half a rib's width, and how far past its end a body still stands
    private const float RibHalfWidth = 0.5f;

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
            if (arena.WalkUnder(Flat(fighter), MagmaElementalConfig.SurgeMargin) is var held and >= 0) onArm[held]++;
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
        foreach (var rib in MagmaArena.Ribs)
            if (MagmaArena.WalkOfPiece(rib.Piece) == arm) LayRibSurge(boss, arena, rib, direction, segments, impact);
    }

    // A wing's rib: struck as the front passes it, from its end in to the edge of the walk's own strip, so whoever is
    // caught on it is carried back toward the deck
    private static void LayRibSurge(MagmaElemental boss, MagmaArena arena, in VolcanoRib rib, Vector2 direction, int segments,
        float impact)
    {
        const float margin = MagmaElementalConfig.SurgeMargin;
        var tip = rib.Length - 0.5f + margin;
        var start = arena.PointAt(rib.A + rib.OutA * tip, rib.B + rib.OutB * tip);
        var along = Vector2.Dot(start - arena.Center, direction);
        var passed = Math.Clamp((int)((MagmaArena.WalkTip - along) / MagmaElementalConfig.SurgeSegmentBlocks), 0, segments - 1);
        boss.Lay(MagmaMark.Strip(MagmaMarkKind.Surge, new Vector3(start.X, arena.HeightAt(arena.PointAt(rib.A, rib.B)), start.Y),
            arena.ArmAngle + MathF.Atan2(-rib.OutB, -rib.OutA), tip + 0.5f - margin, RibHalfWidth + margin,
            impact + (passed + 1) * MagmaElementalConfig.SurgeSegmentSeconds, MagmaElementalConfig.SurgeSegmentSeconds));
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
            foreach (var rib in MagmaArena.Ribs)
                if (rib.Piece == sector) LayRibEruption(boss, arena, rib, impact + k * gap);
        }
    }

    // A ring eighth's rib: the wedge past the eighth's own sector that holds all of it, bursting with that sector
    private static void LayRibEruption(MagmaElemental boss, MagmaArena arena, in VolcanoRib rib, float seconds)
    {
        const float margin = MagmaElementalConfig.EruptOuterMargin;
        float least = float.MaxValue, most = float.MinValue, outer = 0f;
        for (var corner = 0; corner < 4; corner++)
        {
            var along = (corner & 1) == 0 ? -0.5f : rib.Length - 0.5f + margin;
            var aside = (corner & 2) == 0 ? -(RibHalfWidth + margin) : RibHalfWidth + margin;
            var at = new Vector2(rib.A + rib.OutA * along - rib.OutB * aside, rib.B + rib.OutB * along + rib.OutA * aside);
            // No rib lies near the back of the arena's own frame, where a bearing wraps round
            var bearing = MathF.Atan2(at.Y, at.X);
            least = MathF.Min(least, bearing);
            most = MathF.Max(most, bearing);
            outer = MathF.Max(outer, at.Length());
        }
        var origin = new Vector3(arena.Center.X, arena.HeightAt(arena.PointAt(rib.A, rib.B)), arena.Center.Y);
        boss.Lay(MagmaMark.Sector(MagmaMarkKind.Eruption, origin, arena.ArmAngle + (least + most) * 0.5f, Seam, outer,
            (most - least) * 0.5f, seconds, MagmaElementalConfig.EruptFillSeconds));
    }
}

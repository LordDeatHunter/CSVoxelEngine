using System;
using System.Collections.Generic;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Volcanoes;

/// <summary>
/// The volcano chamber's boss platform, pure geometry of a site and a cell: an X of two arms one block thick over the
/// lava, each rising from the center outward by <see cref="WorldGenerationConfig.VolcanoArenaArmRise"/> blocks in
/// half-block steps (slabs on the half steps), round a center ring sunk into the lava's surface layer on a floor one
/// block under it, whose middle is a lava opening one block deep: where the boss rises and where its summoning item is
/// thrown (<see cref="InOpening"/>). The arms lie on the cardinals; the one on the site's entrance side
/// (<see cref="VolcanoLayout.Forward"/>) runs on past its tip as a level causeway to the gate in the chamber's wall
/// (<see cref="VolcanoHalls"/>), and the arena's locked chest stands at the tip of the arm opposite it, facing the
/// center. Stepping stones stand over the lava off both sides of every arm (<see cref="Stones"/>), so a player can hop
/// out toward the boss where it surfaces.
/// </summary>
internal static class VolcanoArena
{
    private const int Surface = WorldGenerationConfig.VolcanoChamberLavaSurfaceY;
    private const int Radius = WorldGenerationConfig.VolcanoArenaRadius;
    private const int RingRadius = WorldGenerationConfig.VolcanoArenaRingRadius;
    private const int OpeningRadius = WorldGenerationConfig.VolcanoArenaOpeningRadius;
    private const double ArmHalfWidth = WorldGenerationConfig.VolcanoArenaArmHalfWidth;
    private const int ArmRise = WorldGenerationConfig.VolcanoArenaArmRise;

    // How far out the entrance arm's causeway runs: to the gate's tunnel in the chamber's wall
    private const int CausewayEnd = VolcanoHalls.GateStart;

    /// <summary>An arm's surface height in half blocks <paramref name="along"/> blocks out from the center: the ring's
    /// top at the ring's edge, rising evenly to <see cref="WorldGenerationConfig.VolcanoArenaArmRise"/> blocks higher at
    /// the tip.</summary>
    internal static int ArmSurface2(double along)
    {
        var t = Math.Clamp((along - RingRadius) / (Radius - RingRadius), 0, 1);
        return 2 * (Surface + 1) + (int)Math.Round(t * 2 * ArmRise);
    }

    /// <summary>A cell inside the chamber's open ellipsoid: the platform (<see cref="Cell"/>), lava under it up to the
    /// lava's surface, and air above.</summary>
    internal static VolcanoCell ChamberCell(VolcanoSite site, long dx, int y, long dz, long squared)
    {
        var arena = Cell(site, dx, y, dz, squared);
        if (arena != VolcanoCell.None) return arena;
        return y <= Surface ? VolcanoCell.Lava : VolcanoCell.Air;
    }

    /// <summary>A platform cell, or <see cref="VolcanoCell.None"/> where the chamber is lava (at or under the lava's
    /// surface) or air (over it).</summary>
    internal static VolcanoCell Cell(VolcanoSite site, long dx, int y, long dz, long squared)
    {
        if (squared <= (long)RingRadius * RingRadius)
        {
            if (y == Surface - 1) return VolcanoCell.Lining;
            if (y == Surface) return squared <= (long)OpeningRadius * OpeningRadius ? VolcanoCell.Lava : VolcanoCell.Lining;
            return VolcanoCell.None;
        }
        if (y >= Surface && y < Surface + 1 + ArmRise && TryStone(site, dx, dz, out var feet))
            return y < feet ? VolcanoCell.Lining : VolcanoCell.None;
        if (!TryArm(site, dx, dz, out var along)) return VolcanoCell.None;
        var (cx, cy, cz) = ChestCellOf(site);
        if (dx == cx - site.Deep.AxisX && dz == cz - site.Deep.AxisZ)
        {
            if (y == cy) return VolcanoCell.Chest;
            // The chest stands on a full block, never on a slab
            return y == cy - 1 ? VolcanoCell.Lining : VolcanoCell.None;
        }
        var surface2 = ArmSurface2(along);
        if ((surface2 & 1) == 0) return y == surface2 / 2 - 1 ? VolcanoCell.Lining : VolcanoCell.None;
        return y == (surface2 - 1) / 2 ? VolcanoCell.Slab : VolcanoCell.None;
    }

    // Whether a column lies on one of the X's arms (the entrance arm's causeway included), and how far out along it
    private static bool TryArm(VolcanoSite site, long dx, long dz, out double along)
    {
        var (cos, sin) = VolcanoLayout.Forward(site);
        var first = dx * cos + dz * sin;
        var second = dz * cos - dx * sin;
        along = Math.Abs(first);
        if (Math.Abs(second) <= ArmHalfWidth && (along <= Radius || (first > 0 && first <= CausewayEnd))) return true;
        along = Math.Abs(second);
        return Math.Abs(first) <= ArmHalfWidth && along <= Radius;
    }

    /// <summary>The cell of the arena's locked chest: at the tip of the arm opposite the entrance, facing the center.</summary>
    internal static (int X, int Y, int Z) ChestCellOf(VolcanoSite site)
    {
        var (cos, sin) = VolcanoLayout.Forward(site);
        const int along = Radius - 2;
        return (site.Deep.AxisX - along * cos, (ArmSurface2(along) + 1) / 2, site.Deep.AxisZ - along * sin);
    }

    /// <summary>The arena chest's state: its facing toward the center and the deepest depth tier.</summary>
    internal static byte ChestState(VolcanoSite site)
    {
        var (x, _, z) = ChestCellOf(site);
        return (byte)(VolcanoLayout.FaceToward(site.Deep.AxisX - x, site.Deep.AxisZ - z)
            | ChestProfile.TierState(WorldGenerationConfig.VolcanoChestTiers - 1));
    }

    /// <summary>Whether a standing cell lies on the platform: over the ring or an arm, within reach of its surface.</summary>
    internal static bool OnPlatform(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y <= Surface || y > Surface + 1 + ArmRise + WorldGenerationConfig.VolcanoShaftHeadroom)
            return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        return dx * dx + dz * dz <= (long)RingRadius * RingRadius || TryArm(site, dx, dz, out _)
            || TryStone(site, dx, dz, out _);
    }

    private const double StoneRadius = WorldGenerationConfig.VolcanoArenaStoneRadius;
    private const double StoneGap = WorldGenerationConfig.VolcanoArenaStoneGap;
    private const int StonesPerRow = WorldGenerationConfig.VolcanoArenaStonesPerRow;
    private const int StoneSalt = 0x7E1;
    // Every candidate: 4 arm half-lines, 2 sides, 2 rows, StonesPerRow out from the arm
    private const int StoneCandidates = 4 * 2 * 2 * StonesPerRow;

    /// <summary>
    /// The arena's stepping stones, axis-relative: small pillars rising out of the lava in rows off both sides of every
    /// arm (an inner and an outer row, <see cref="WorldGenerationConfig.VolcanoArenaInnerSpur"/> and
    /// <see cref="WorldGenerationConfig.VolcanoArenaOuterSpur"/> out, each row hashed a little along its arm), the first
    /// a <see cref="WorldGenerationConfig.VolcanoArenaStoneGap"/> jump off the arm's edge and each next one the same jump
    /// past the last, so a player hops out over the lava toward the boss. A row stops before it nears the next arm's
    /// stones. Each stands to the arms' height at its
    /// distance from the center, rounded down to a whole block (<paramref name="Feet"/>, the cell a body stands in).
    /// </summary>
    internal static IEnumerable<(double X, double Z, int Feet)> Stones(VolcanoSite site)
    {
        for (var index = 0; index < StoneCandidates; index++)
            if (TryStoneAt(site, index, out var x, out var z, out var feet))
                yield return (x, z, feet);
    }

    // Whether column (dx, dz) lies on a kept stone, and the cell a body stands in on it
    private static bool TryStone(VolcanoSite site, long dx, long dz, out int feet)
    {
        feet = 0;
        var squared = dx * dx + dz * dz;
        const double inner = WorldGenerationConfig.VolcanoArenaInnerSpur - WorldGenerationConfig.VolcanoArenaStoneJitter
                             - StoneRadius;
        if (squared < inner * inner) return false;
        for (var index = 0; index < StoneCandidates; index++)
        {
            var (x, z) = StoneCenter(site, index);
            if ((dx - x) * (dx - x) + (dz - z) * (dz - z) > StoneRadius * StoneRadius) continue;
            if (TryStoneAt(site, index, out _, out _, out feet)) return true;
        }
        return false;
    }

    // A candidate stone's center: arm half-line, side, row and place in the row from its index; a row is hashed along
    // its arm as one, so each hop in it is the same gap
    private static (double X, double Z) StoneCenter(VolcanoSite site, int index)
    {
        var n = index % StonesPerRow;
        var row = index / StonesPerRow % 2;
        var side = index / (StonesPerRow * 2) % 2 == 0 ? 1 : -1;
        var arm = index / (StonesPerRow * 4);
        var jitter = (2 * SplitMix64.Unit(SplitMix64.Hash(site.Deep.AxisX, site.Deep.AxisZ, StoneSalt), index / StonesPerRow) - 1)
                     * WorldGenerationConfig.VolcanoArenaStoneJitter;
        var along = (row == 0 ? WorldGenerationConfig.VolcanoArenaInnerSpur : WorldGenerationConfig.VolcanoArenaOuterSpur)
                    + jitter;
        var perp = side * StonePerp(n);
        // The arm's half-line: the entrance side's turned arm quarter turns
        var (cos, sin) = VolcanoLayout.Forward(site);
        for (var turn = 0; turn < arm; turn++) (cos, sin) = (-sin, cos);
        return (along * cos - perp * sin, along * sin + perp * cos);
    }

    // How far from its arm's line the n-th stone of a row stands: a gap off the arm's edge, then a gap past each stone
    private static double StonePerp(int n) => ArmHalfWidth + StoneGap + StoneRadius + n * (2 * StoneRadius + StoneGap);

    // Whether a candidate stone is kept (clear of the next arm's stones), with its center and standing cell
    private static bool TryStoneAt(VolcanoSite site, int index, out double x, out double z, out int feet)
    {
        (x, z) = StoneCenter(site, index);
        var radius = Math.Sqrt(x * x + z * z);
        var perp = StonePerp(index % StonesPerRow);
        feet = (int)Math.Floor(ArmSurface2(radius) / 2.0);
        // The diagonal between two arms mirrors this row's stones from the next arm's: keep a stone's width off it
        var along = Math.Sqrt(Math.Max(0, radius * radius - perp * perp));
        return (along - perp) / Math.Sqrt(2) >= StoneRadius + 1;
    }

    /// <summary>How far a point (axis-relative) lies from the nearest footing over the lava: the ring's edge, an arm's
    /// (its sides out to the tip, then round its end; the entrance arm's out to the gate) or a stepping stone's;
    /// negative on one.</summary>
    internal static double FootingDistance(VolcanoSite site, double dx, double dz)
    {
        var nearest = Math.Sqrt(dx * dx + dz * dz) - RingRadius;
        var (cos, sin) = VolcanoLayout.Forward(site);
        nearest = Math.Min(nearest, ArmDistance(dx * cos + dz * sin, dz * cos - dx * sin, CausewayEnd));
        nearest = Math.Min(nearest, ArmDistance(dz * cos - dx * sin, dx * cos + dz * sin, Radius));
        foreach (var (x, z, _) in Stones(site))
            nearest = Math.Min(nearest, Math.Sqrt((dx - x) * (dx - x) + (dz - z) * (dz - z)) - StoneRadius);
        return nearest;
    }

    // The distance from a point (along a full arm line through the center, and across it) to that arm's edge; the line
    // reaches Radius back from the center and forward blocks ahead of it
    private static double ArmDistance(double along, double across, double forward)
    {
        var end = along > 0 ? forward : Radius;
        var past = Math.Max(0, Math.Abs(along) - end);
        var off = Math.Max(0, Math.Abs(across) - ArmHalfWidth);
        return past > 0 || off > 0 ? Math.Sqrt(past * past + off * off) : -Math.Min(ArmHalfWidth - Math.Abs(across),
            end - Math.Abs(along));
    }

    /// <summary>Whether a cell lies in the center's lava opening (its lava or the cell over it), where the summoning
    /// item is thrown.</summary>
    internal static bool InOpening(VolcanoSite site, int x, int y, int z)
    {
        if (!site.Deep.Exists || y < Surface - 1 || y > Surface + 1) return false;
        var dx = (long)x - site.Deep.AxisX;
        var dz = (long)z - site.Deep.AxisZ;
        return dx * dx + dz * dz <= (long)OpeningRadius * OpeningRadius;
    }

    /// <summary>How far out the boss may surface: past the arms' tips, well inside the chamber's wall at the lava's surface.</summary>
    internal const int PoolRadius = Radius + 6;

    /// <summary>Whether a column (axis-relative) is open lava a body <paramref name="clearance"/> blocks wide can surface
    /// in: in the pool, at least that far from every footing (<see cref="FootingDistance"/>).</summary>
    internal static bool IsOpenLava(VolcanoSite site, double dx, double dz, double clearance) =>
        dx * dx + dz * dz <= PoolRadius * PoolRadius && FootingDistance(site, dx, dz) > clearance;

    /// <summary>The cell of the opening's center at the lava's surface: where the boss rises.</summary>
    internal static (int X, int Y, int Z) OpeningCell(VolcanoSite site) => (site.Deep.AxisX, Surface, site.Deep.AxisZ);
}

using System;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Pyramids;

/// <summary>
/// The spiral stair of a <see cref="PyramidLinkKind.Stair"/> link, GL-free and pure: a two-wide ring of half steps
/// (a tile slab, then a tile block, half a row each) round a 3 x 3 pillar in the middle of the lower room, climbing
/// <see cref="StepsPerTurn"/> half steps a turn up to the upper room's floor. The ring is carved as a tube through
/// the mass between the rooms (open three rows over every step, solid under the lowest), the upper floor is open only
/// over its last steps, where a low wall rails the hole, and the walker steps off the last step onto the floor ahead.
/// The pillar runs on up to the upper room's ceiling.
/// </summary>
internal static class PyramidStair
{
    /// <summary>Half steps in one turn of the ring.</summary>
    internal const int StepsPerTurn = 20;

    /// <summary>The ring's outer Chebyshev radius round the pillar; the railing stands one further out.</summary>
    internal const int Radius = 3;

    // Rows of air over a step
    private const int Headroom = 3;
    // The last steps under the open part of the upper floor
    private const int OpenSteps = 6;

    /// <summary>The cell the stair from <paramref name="lower"/> up to <paramref name="upper"/> writes at local
    /// (u, y, v): a packed <see cref="StructureCell"/>, or <see cref="StructureCell.None"/> where it writes nothing (the
    /// rooms' own cells stand there).</summary>
    internal static int CellAt(PyramidRoom lower, PyramidRoom upper, int u, int y, int v)
    {
        var du = u - lower.CenterU;
        var dv = v - lower.CenterV;
        var c = Math.Max(Math.Abs(du), Math.Abs(dv));
        if (c > Radius + 1) return StructureCell.None;
        var floor = lower.FloorY;
        var top = upper.FloorY;
        if (y <= floor || y >= upper.CeilingY) return StructureCell.None;

        if (c <= 1) return PyramidPalette.Pillar;
        var steps = 2 * (top - floor);
        if (c == Radius + 1)
        {
            // The railing round the open part of the upper floor
            return y == top + 1 && IsOpenBin(BinOf(du, dv), steps) ? PyramidPalette.Bricks : StructureCell.None;
        }
        if (y > top) return StructureCell.None;

        var r = BinOf(du, dv);
        var first = r == 0 ? StepsPerTurn : r;
        var lowest = first <= steps ? StepCell(floor, first) : int.MaxValue;
        for (var k = first; k <= steps; k += StepsPerTurn)
        {
            if (y == StepCell(floor, k)) return (k & 1) == 1 ? PyramidPalette.TileSlab : PyramidPalette.Tiles;
        }
        if (y < lowest) return PyramidPalette.Bricks;
        if (y <= lower.FloorY + lower.Height) return BlockType.Air;
        for (var k = first; k <= steps; k += StepsPerTurn)
        {
            var cell = StepCell(floor, k);
            if (y > cell && y <= cell + Headroom) return BlockType.Air;
        }
        return y == top ? PyramidPalette.Tiles : PyramidPalette.Bricks;
    }

    /// <summary>The ring bin (0..<see cref="StepsPerTurn"/> - 1) of an offset from the pillar's middle, by its angle.</summary>
    internal static int BinOf(int du, int dv)
    {
        var turn = (MathF.Atan2(dv, du) + MathF.PI) / (2f * MathF.PI);
        return Math.Clamp((int)(turn * StepsPerTurn), 0, StepsPerTurn - 1);
    }

    /// <summary>The row half step <paramref name="k"/> (1-based) stands in, over a floor at <paramref name="floor"/>: an odd
    /// step is a slab in the row above the last full step.</summary>
    internal static int StepCell(int floor, int k) => floor + (k + 1) / 2;

    /// <summary>Whether the upper floor is open over ring bin <paramref name="bin"/>: over the last steps.</summary>
    internal static bool IsOpenBin(int bin, int steps)
    {
        for (var k = steps - OpenSteps + 1; k <= steps; k++)
            if (k > 0 && k % StepsPerTurn == bin) return true;
        return false;
    }

    /// <summary>The local column of the last step, where the walker steps off onto the upper floor.</summary>
    internal static (int U, int V) ArrivalOf(PyramidRoom lower, PyramidRoom upper)
    {
        var bin = 2 * (upper.FloorY - lower.FloorY) % StepsPerTurn;
        var angle = (bin + 0.5f) / StepsPerTurn * 2f * MathF.PI - MathF.PI;
        return (lower.CenterU + (int)MathF.Round(MathF.Cos(angle) * 2.5f), lower.CenterV + (int)MathF.Round(MathF.Sin(angle) * 2.5f));
    }
}

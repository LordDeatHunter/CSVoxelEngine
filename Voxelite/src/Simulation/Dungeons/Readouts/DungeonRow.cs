using System;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>One row of a dungeon's readout: how many of its <see cref="Total"/> pieces are done with (killed, broken,
/// finished, opened). A row of none is not shown.</summary>
public readonly record struct DungeonRow(DungeonPiece Piece, int Done, int Total)
{
    /// <summary>The most pieces a row counts: a byte on the wire.</summary>
    public const int MaxTotal = byte.MaxValue;

    public bool IsShown => Total > 0;

    public bool IsCleared => Done >= Total;

    /// <summary>The row of <paramref name="total"/> pieces with <paramref name="left"/> of them still to do, whatever the
    /// two were counted from: never more left than there are, never more than a row holds.</summary>
    public static DungeonRow WithLeft(DungeonPiece piece, int left, int total)
    {
        total = Math.Clamp(total, 0, MaxTotal);
        return total == 0 ? default : new DungeonRow(piece, total - Math.Clamp(left, 0, total), total);
    }
}

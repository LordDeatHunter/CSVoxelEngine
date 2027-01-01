using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Chests;

namespace VoxelEngine.Simulation.Dungeons.Readouts;

/// <summary>How much of what worldgen put in a dungeon's cells is still as it was: chests nobody opened, egg sacs still
/// whole, beds with their sleeper. A cell that is not loaded counts as untouched. Main thread only.</summary>
internal sealed class DungeonCells(ChunkManager chunks, ChestManager chests)
{
    private static readonly Func<BlockType, byte, bool> IsChest = static (block, _) => block.Chest != null;
    private static readonly Func<BlockType, byte, bool> IsSac = static (block, _) => block.Hatch != null;
    private static readonly Func<BlockType, byte, bool> IsSleptIn =
        static (block, state) => block.SleeperEntity != null && SleeperBed.IsOccupied(state);

    /// <summary>The chests of <paramref name="cells"/>, the opened ones done: a loot chest has a state from its first
    /// opening on, and a broken one is gone.</summary>
    internal DungeonRow ChestRow(IReadOnlyList<(int X, int Y, int Z)> cells)
    {
        var left = 0;
        foreach (var (x, y, z) in cells)
            if (chests.Peek(x, y, z) == null && Stands(x, y, z, IsChest)) left++;
        return DungeonRow.WithLeft(DungeonPiece.Chest, left, cells.Count);
    }

    /// <summary>The egg sacs of <paramref name="cells"/>, the broken ones done.</summary>
    internal DungeonRow SacRow(IReadOnlyList<(int X, int Y, int Z)> cells) => Row(DungeonPiece.EggSac, cells, IsSac);

    /// <summary>The sleeper beds of <paramref name="cells"/>, done where the sleeper was killed or the bed is gone.</summary>
    internal DungeonRow BedRow(IReadOnlyList<(int X, int Y, int Z)> cells) => Row(DungeonPiece.Sleeper, cells, IsSleptIn);

    private DungeonRow Row(DungeonPiece piece, IReadOnlyList<(int X, int Y, int Z)> cells, Func<BlockType, byte, bool> stands)
    {
        var left = 0;
        foreach (var (x, y, z) in cells)
            if (Stands(x, y, z, stands)) left++;
        return DungeonRow.WithLeft(piece, left, cells.Count);
    }

    private bool Stands(int x, int y, int z, Func<BlockType, byte, bool> stands) =>
        !chunks.TryGetCell(x, y, z, out var id, out var state) || (BlockType.ById[id] is { } block && stands(block, state));
}

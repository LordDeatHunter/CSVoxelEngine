namespace VoxelEngine.Simulation.Fluids;

/// <summary>
/// The one rule of hot water, GL-free and read off the cells alone: a cell of a freezing fluid (water, whose
/// <c>freezesTo</c> is ice) is hot when a <c>heatsWater</c> block (<see cref="BlockType.HeatsWaterReach"/>, sulfur)
/// touches it on any face or lies under it at most that block's reach down, whatever stands between. Hot water steams
/// where it meets the air (the mesher's spring vents), never freezes (a frost spell passes it by) and warms a body in it
/// (<see cref="Player.Climate.ClimateProbe"/>). Nothing about a hot spring's site enters: a player who lays sulfur under
/// water makes a hot spring anywhere, and one who digs the sulfur out cools it. Every reader asks only the few cells
/// round the one it judges, so nothing walks the world each frame.
/// </summary>
internal static class HotWater
{
    /// <summary>Whether <paramref name="id"/> is a fluid hot water can be: one that freezes.</summary>
    internal static bool CanHeat(ushort id) => BlockType.IsFluid(id) && BlockType.FreezesToById[id] != 0;

    /// <summary>Whether the cell (x, y, z) of <paramref name="cells"/> holds hot water. An unreadable cell heats
    /// nothing.</summary>
    internal static bool IsHot<T>(in T cells, int x, int y, int z) where T : struct, IFluidCellReader =>
        cells.TryGetCell(x, y, z, out var id, out _) && CanHeat(id) && IsHeated(cells, x, y, z);

    /// <summary>Whether a heater reaches the cell (x, y, z): one on a face, or one at most its own reach under it.
    /// The cell itself is not read, so a caller that already knows it holds water skips that.</summary>
    internal static bool IsHeated<T>(in T cells, int x, int y, int z) where T : struct, IFluidCellReader
    {
        if (Heats(cells, x - 1, y, z, 1) || Heats(cells, x + 1, y, z, 1) || Heats(cells, x, y, z - 1, 1)
            || Heats(cells, x, y, z + 1, 1) || Heats(cells, x, y + 1, z, 1))
            return true;
        var reach = BlockType.MaxHeatsWaterReach;
        for (var d = 1; d <= reach; d++)
            if (Heats(cells, x, y - d, z, d))
                return true;
        return false;
    }

    // Whether the cell holds a block whose heat reaches the given distance
    private static bool Heats<T>(in T cells, int x, int y, int z, int distance) where T : struct, IFluidCellReader =>
        cells.TryGetCell(x, y, z, out var id, out _) && BlockType.HeatsWaterReachOf(id) >= distance;
}

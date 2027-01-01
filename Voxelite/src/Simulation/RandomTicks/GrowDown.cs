namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "growDown"</c>, the vines. The lowest cell of a hanging strand grows one more
/// cell of itself into the cell below when that cell is empty (air: a fluid, a plant or any block stops
/// it). The strand is measured up the column through cells of the same block; once it is
/// <see cref="SimulationConfig.VineMaxHangLength"/> long it stops, so a vine over a chasm never reaches
/// the floor. The new cell hangs from the one above it (the block's <c>support: "above"</c>), so cutting
/// the strand still drops everything below the cut. An unloaded cell below or along the strand skips the tick.
/// </summary>
internal sealed class GrowDown : IRandomTickBehavior
{
    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        if (!cells.TryGetCell(x, y - 1, z, out var below, out _) || below != BlockType.Air) return;

        var length = 1;
        for (var cy = y + 1; length < SimulationConfig.VineMaxHangLength; cy++, length++)
        {
            if (!cells.TryGetCell(x, cy, z, out var id, out _)) return;
            if (id != type.Id) break;
        }
        if (length >= SimulationConfig.VineMaxHangLength) return;

        cells.Replace(x, y - 1, z, type.Id, 0);
    }
}

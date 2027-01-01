namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "growCrust"</c>, the salt flat: brine drawn up through the pan leaves the block's <c>becomes</c> (a
/// lithium crust) in the empty cell over it. Rare (<see cref="SimulationConfig.CrustGrowChance"/> a tick), and only where at
/// most <see cref="SimulationConfig.CrustMaxNeighbors"/> of the eight cells round it hold a crust, so a pan scraped bare fills
/// again slowly and never closes over. An unloaded cell beside it skips the tick.
/// </summary>
internal sealed class GrowCrust : IRandomTickBehavior
{
    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        if (cells.Random.NextSingle() >= SimulationConfig.CrustGrowChance) return;
        if (!cells.TryGetCell(x, y + 1, z, out var above, out _) || above != BlockType.Air) return;

        var crusts = 0;
        for (var dx = -1; dx <= 1; dx++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if (!cells.TryGetCell(x + dx, y + 1, z + dz, out var id, out _)) return;
            if (id == type.RandomTickBecomesId && ++crusts > SimulationConfig.CrustMaxNeighbors) return;
        }
        cells.Replace(x, y + 1, z, type.RandomTickBecomesId, 0);
    }
}

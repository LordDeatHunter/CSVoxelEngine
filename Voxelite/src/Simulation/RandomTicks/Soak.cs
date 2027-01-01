namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "soak"</c>. Dirt turns into its <c>becomes</c> block (mud) when its <c>target</c>
/// fluid (water) stands directly on it and at least <see cref="SimulationConfig.MudWaterNeighbors"/> cells
/// of that fluid fill its 26-neighborhood, so a lone puddle or a pond's dry bank never turns, a pond's
/// bed does. Unloaded neighbors count as dry. Mud never dries back: nothing ticks it.
/// </summary>
internal sealed class Soak : IRandomTickBehavior
{
    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        var fluid = type.RandomTickTargetId;
        if (!cells.TryGetCell(x, y + 1, z, out var above, out _) || above != fluid) return;

        var count = 0;
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            if ((dx | dy | dz) == 0) continue;
            if (!cells.TryGetCell(x + dx, y + dy, z + dz, out var id, out _) || id != fluid) continue;
            if (++count < SimulationConfig.MudWaterNeighbors) continue;

            cells.Replace(x, y, z, type.RandomTickBecomesId, 0);
            return;
        }
    }
}

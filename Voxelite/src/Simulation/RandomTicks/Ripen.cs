namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "ripen"</c>, a harvestable plant that grows back by itself (a picked cotton plant): a cell
/// not in its <c>harvest</c>'s ripe stage takes one growth step (<see cref="Content.Blocks.HarvestProfile.NextStage"/>).
/// Crops do not ripen by themselves: the wet farmland under them grows them (<see cref="FarmlandTick"/>).
/// </summary>
internal sealed class Ripen : IRandomTickBehavior
{
    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        if (type.Harvest is not { } harvest || harvest.IsRipe(state)) return;
        cells.Replace(x, y, z, type.Id, harvest.NextStage(state));
    }
}

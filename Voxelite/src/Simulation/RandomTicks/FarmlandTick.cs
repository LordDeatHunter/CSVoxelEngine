using VoxelEngine.Farming;

namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "farmland"</c>. A farmland cell whose top is covered (<see cref="RandomTickCells.IsTopCovered"/>)
/// turns back into its <c>becomes</c> block (dirt). Otherwise it re-reads its moisture (<see cref="FarmlandMoisture"/>,
/// its <c>target</c> fluid within reach) into its stage, and then: wet, it grows the crop standing on it (a block whose
/// <c>supportBlock</c> is this farmland and that has a <c>harvest</c>) one stage toward ripe; dry with nothing on it and
/// already dry before this tick, it turns back into dirt, so a field that loses its water keeps one tick's grace and a
/// planted field never reverts under its crop. A dry crop waits. An unloaded cell above skips the tick.
/// </summary>
internal sealed class FarmlandTick : IRandomTickBehavior
{
    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        var covered = cells.IsTopCovered(x, y, z, out var loaded);
        if (!loaded) return;
        if (covered)
        {
            cells.Replace(x, y, z, type.RandomTickBecomesId, 0);
            return;
        }

        cells.TryGetCell(x, y + 1, z, out var above, out var aboveState);
        var stage = FarmlandMoisture.StageAt(cells.Chunks, x, y, z, type.RandomTickTargetId);
        if (stage == FarmlandMoisture.Dry)
        {
            if (above == BlockType.Air && state == FarmlandMoisture.Dry)
                cells.Replace(x, y, z, type.RandomTickBecomesId, 0);
            else if (state != stage)
                cells.Replace(x, y, z, type.Id, stage);
            return;
        }

        if (state != stage) cells.Replace(x, y, z, type.Id, stage);
        if (BlockType.ById[above] is { Harvest: { } harvest } crop && crop.SupportBlockId == type.Id
            && !harvest.IsRipe(aboveState))
            cells.Replace(x, y + 1, z, above, harvest.NextStage(aboveState));
    }
}

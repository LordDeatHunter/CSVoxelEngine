namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "age"</c>, a staged block that ages by itself once somebody has worked it out of its first stage
/// (a salted cheese): each tick takes it a stage on, and out of its last one it turns into <c>becomes</c>. Untouched, in
/// stage 0, it stays as it is.
/// </summary>
internal sealed class Age : IRandomTickBehavior
{
    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        if (state == 0) return;
        if (state + 1 < type.StageCount) cells.Replace(x, y, z, type.Id, (byte)(state + 1));
        else cells.Replace(x, y, z, type.RandomTickBecomesId, 0);
    }
}

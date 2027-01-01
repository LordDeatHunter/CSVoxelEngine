namespace VoxelEngine.Simulation.Tower;

/// <summary>What a caller does with a <see cref="TowerWriteResult"/>.</summary>
public static class TowerWriteResults
{
    /// <summary>Whether the write needs no other try: written now, or the cell no longer holds what was expected.</summary>
    public static bool IsSettled(this TowerWriteResult result) => result is TowerWriteResult.Written or TowerWriteResult.Gone;
}

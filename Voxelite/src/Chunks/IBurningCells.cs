namespace VoxelEngine.Chunks;

/// <summary>
/// The blocks on fire, as anything that only reads cells may ask about them (a mob choosing its step, another
/// simulation that wants to know whether a log burns): the world registers its fire set on
/// <see cref="ChunkManager.Burning"/>.
/// </summary>
public interface IBurningCells
{
    /// <summary>Whether the block in the cell is on fire.</summary>
    bool IsBurning(int x, int y, int z);

    /// <summary>Whether a body with its feet at (x, feetY, z), <paramref name="radius"/> wide and
    /// <paramref name="height"/> tall stands in or on a burning block.</summary>
    bool Touches(float x, float feetY, float z, float radius, float height);
}

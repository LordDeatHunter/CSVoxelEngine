using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Frost;

/// <summary>
/// One chunk column's memo of the pure water samples (<see cref="WaterBodies.WaterLevelAt(float, float)"/>) the crack
/// guard (<see cref="FrostCracks.ClearOfWater"/>) reads over the chunk and a <see cref="FrostTerrainConfig.CrackWaterClearance"/>
/// margin round it: a crack's columns run side by side, so their clearance squares overlap and each column is sampled
/// once. Filled lazily; local to one <see cref="TerrainGenerator.Compute(int, int, bool)"/> call, so never shared
/// between threads.
/// </summary>
internal sealed class CrackWaterMemo(int minX, int minZ)
{
    private const int Margin = FrostTerrainConfig.CrackWaterClearance;
    private const int Side = Chunk.Size + 2 * Margin;
    // 0 unknown, 1 dry, 2 wet
    private readonly byte[] _state = new byte[Side * Side];

    /// <summary>The memo of the chunk column whose minimum corner is (<paramref name="chunkMinX"/>, <paramref name="chunkMinZ"/>).</summary>
    internal static CrackWaterMemo ForChunk(int chunkMinX, int chunkMinZ) => new(chunkMinX - Margin, chunkMinZ - Margin);

    /// <summary>Whether water stands in the column (x, z), which must lie within the chunk or its margin.</summary>
    internal bool IsWet(int x, int z)
    {
        var i = (x - minX) * Side + (z - minZ);
        if (_state[i] == 0)
            _state[i] = WaterBodies.WaterLevelAt(x, z) != WaterBodies.NoWater ? (byte)2 : (byte)1;
        return _state[i] == 2;
    }
}

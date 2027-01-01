namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// One standing stone of the biome of balancing stones (<see cref="BalancingStones"/>): the column in its middle, the top
/// cell of the ground there, how far its foot reaches (where the raked rings start) and every cell of it. Immutable.
/// </summary>
internal sealed record BalancingStone(int X, int Ground, int Z, float Foot, (int X, int Y, int Z, ushort Block)[] Cells)
{
    /// <summary>The rows its cells lie in.</summary>
    internal int MinY { get; private init; } = int.MaxValue;
    internal int MaxY { get; private init; } = int.MinValue;

    /// <summary>The same stone knowing its rows.</summary>
    internal BalancingStone Measured()
    {
        int low = int.MaxValue, high = int.MinValue;
        foreach (var cell in Cells)
        {
            if (cell.Y < low) low = cell.Y;
            if (cell.Y > high) high = cell.Y;
        }

        return this with { MinY = low, MaxY = high };
    }
}

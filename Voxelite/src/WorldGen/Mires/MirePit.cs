using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Mires;

/// <summary>
/// One pit of quicksand or deep mud (<see cref="MirePits"/>): a ragged patch of one chunk column whose surface lies level
/// with the ground round it, deeper toward its middle. Every column is indexed like <see cref="ColumnData.Heights"/>; the
/// ring round the patch lies in the same chunk column, so nothing about a pit is ever asked of a neighbor.
/// </summary>
/// <param name="Kind">Which mire fills it.</param>
/// <param name="X">World column of its middle, where a find lies.</param>
/// <param name="Z">See <paramref name="X"/>.</param>
/// <param name="Level">Y of its top cells, the ground's own height there.</param>
/// <param name="Depths">Blocks of mire in each column, 0 outside the patch.</param>
/// <param name="MaxDepth">The deepest of them.</param>
/// <param name="HasFind">Whether something lies at the bottom of its middle.</param>
public sealed record MirePit(MireKind Kind, int X, int Z, int Level, byte[] Depths, int MaxDepth, bool HasFind)
{
    /// <summary>The blocks of mire in a column of the pit's own chunk column.</summary>
    public int DepthAt(int localX, int localZ) => Depths[VoxelCoords.ColumnIndex(localX, localZ)];

    /// <summary>Whether a column outside the patch touches it, corners included: ground that must stay closed beside it.</summary>
    public bool IsRim(int localX, int localZ) => DepthAt(localX, localZ) == 0 && Touches(Depths, localX, localZ);

    /// <summary>Whether any of the eight columns round one holds mire in <paramref name="depths"/>.</summary>
    internal static bool Touches(byte[] depths, int localX, int localZ)
    {
        for (var x = localX - 1; x <= localX + 1; x++)
        for (var z = localZ - 1; z <= localZ + 1; z++)
            if ((uint)x < Chunk.Size && (uint)z < Chunk.Size && depths[VoxelCoords.ColumnIndex(x, z)] > 0)
                return true;
        return false;
    }
}

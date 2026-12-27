using System.Numerics;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// The cells of an island while it is built, one bit each, column after column: column (x, z) is the
/// <paramref name="words"/> words from <c>(x * side + z) * words</c> on, its lowest cell the first bit.
/// </summary>
internal readonly ref struct SkyCellMask(ulong[] cells, int side, int words)
{
    /// <summary>The columns along each side and the rows.</summary>
    internal int Side => side;
    internal int Rows => words * 64;

    /// <summary>Whether the cell is land; outside the box none is.</summary>
    internal bool IsLand(int x, int y, int z) =>
        (uint)x < (uint)side && (uint)z < (uint)side && (uint)y < (uint)Rows
        && (cells[(x * side + z) * words + (y >> 6)] >> (y & 63) & 1) != 0;

    /// <summary>Empties a cell inside the box.</summary>
    internal void Clear(int x, int y, int z) => cells[(x * side + z) * words + (y >> 6)] &= ~(1UL << (y & 63));

    /// <summary>The lowest land of a column inside the box, or -1.</summary>
    internal int LowestOf(int x, int z)
    {
        var at = (x * side + z) * words;
        for (var word = 0; word < words; word++)
            if (cells[at + word] != 0) return word * 64 + BitOperations.TrailingZeroCount(cells[at + word]);
        return -1;
    }
}

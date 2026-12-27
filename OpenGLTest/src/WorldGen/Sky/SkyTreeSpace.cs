using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Trees;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The space a sky tree grows in (<see cref="SkyTrees"/>): a cell is free when it lies in the tree's own
/// square of columns, inside the rows it is given, and outside every island's cells (the sky before any flora),
/// an island hanging over the tree's own included, and outside the sky people's homes. A pure function of the cell, so the tree is too. One owner,
/// not thread-safe: each column's island cells are memoized for the one tree it grows.
/// </summary>
internal sealed class SkyTreeSpace(int x0, int z0, int size, int minY, int maxY) : ITreeSpace
{
    private readonly Dictionary<long, (int Bottom, int Top)[]> _columns = new();

    /// <inheritdoc />
    public bool IsFree(int x, int y, int z)
    {
        if (x < x0 || x >= x0 + size || z < z0 || z >= z0 + size) return false;
        if (y < minY || y > maxY) return false;

        var key = ((long)x << 32) | (uint)z;
        if (!_columns.TryGetValue(key, out var spans))
        {
            Span<(int Bottom, int Top)> found = stackalloc (int Bottom, int Top)[SkyIslandGenerator.MaxSpans];
            spans = found[..SkyIslandGenerator.CollectSpans(x, z, found, minY, maxY)].ToArray();
            _columns[key] = spans;
        }

        foreach (var (bottom, top) in spans)
            if (y >= bottom && y <= top)
                return false;
        return !SkyHomes.Covers(x, y, z);
    }
}

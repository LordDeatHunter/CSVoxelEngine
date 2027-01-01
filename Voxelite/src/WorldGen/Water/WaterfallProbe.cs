using System.Collections.Generic;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The real columns a waterfall verdict measures (<see cref="WaterfallSites"/>): each chunk column it touches computed
/// once by <see cref="TerrainGenerator.Compute(int, int, bool)"/> without the waterfalls' own shaping, so the verdict sees
/// the final heights and water the fill lays (the lake and river carves, a coast's land standing over the sea level its
/// ocean biome reports) and never asks for a waterfall while one is being decided. Local to one verdict.
/// </summary>
internal sealed class WaterfallProbe
{
    private readonly Dictionary<(int X, int Z), ColumnData> _columns = new();

    /// <summary>Whether the column (x, z) is flooded with water standing at <paramref name="level"/>.</summary>
    internal bool IsWet(int x, int z, int level)
    {
        var (column, i) = At(x, z);
        return column.WaterLevel[i] == level && column.Bed[i] < level && !column.LavaPool[i] && !column.OilPool[i];
    }

    /// <summary>The level water stands at in the column (x, z), or <see cref="WaterBodies.NoWater"/> where it holds no
    /// water (a dry column or a lava pool).</summary>
    internal int LevelAt(int x, int z)
    {
        var (column, i) = At(x, z);
        return column.Bed[i] < column.WaterLevel[i] && !column.LavaPool[i] && !column.OilPool[i]
            ? column.WaterLevel[i]
            : WaterBodies.NoWater;
    }

    /// <summary>Whether the column (x, z) holds no water at all.</summary>
    internal bool IsDry(int x, int z)
    {
        var (column, i) = At(x, z);
        return column.Bed[i] >= column.WaterLevel[i];
    }

    /// <summary>Whether the column (x, z) is bare rock with no soil.</summary>
    internal bool IsBare(int x, int z)
    {
        var (column, i) = At(x, z);
        return column.DirtDepth[i] == 0;
    }

    /// <summary>The column's final ground height.</summary>
    internal int Height(int x, int z)
    {
        var (column, i) = At(x, z);
        return column.Heights[i];
    }

    private (ColumnData Column, int Index) At(int x, int z)
    {
        var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        if (!_columns.TryGetValue(key, out var column))
        {
            column = TerrainGenerator.Compute(key.Item1, key.Item2, waterfalls: false);
            _columns[key] = column;
        }
        return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
    }
}

using System;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Plugs every opening a raised water surface could drain through, per cell, late in the fill (after the waterfalls, so
/// no stamp opens a cell afterwards). A column holding water above the sea level is flooded only over its own top
/// (<see cref="IsRaisedWater"/>; the fill leaves its caves dry), so its water touches three kinds of cell: the column's
/// top under it, and the cells of its four neighbor columns beside it from its top up to its level. Any of those a fluid
/// could flow into (<see cref="FluidWakeRules.IsFlowTarget"/>: a cave, a cave entrance, a plant, a bank lower than the
/// water that <see cref="WaterSeal"/> missed) becomes stone, so the generated water never moves when the fluid
/// simulation wakes it. Each chunk writes only its own cells and reads the neighbor chunks' columns
/// (<see cref="ColumnCache"/>), which are pure functions of position, so both sides of a border agree. Dynamic only, and
/// the identity wherever no water stands above the sea level, so the sea, the lowland rivers and every Legacy world keep
/// their bits.
/// </summary>
internal static class ElevatedWaterSeal
{
    private static readonly (int X, int Z)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    /// <summary>Whether column <paramref name="i"/> of <paramref name="column"/> holds water (or lava) standing above the sea
    /// level, flooded from its top (<see cref="ColumnData.UndergroundTop"/>, under a funky column's hollows) up to
    /// <paramref name="level"/>.</summary>
    internal static bool IsRaisedWater(ColumnData column, int i, out int top, out int level)
    {
        level = column.WaterLevel[i];
        top = column.UndergroundTop(i);
        return level > WorldGenerationConfig.SeaLevel && column.Bed[i] < level;
    }

    /// <summary>The world-y band the seal of chunk column (<paramref name="chunkX"/>, <paramref name="chunkZ"/>) writes:
    /// from the lowest ground of it and its four neighbors up to the highest raised level among them, empty where none of
    /// them holds water above the sea level.</summary>
    internal static StampBand WriteBand(ColumnData column, int chunkX, int chunkZ)
    {
        if (!HighRivers.Active) return new StampBand(int.MaxValue, int.MinValue);
        var min = int.MaxValue;
        var max = int.MinValue;
        Include(column, ref min, ref max);
        foreach (var (dx, dz) in Neighbors) Include(ColumnCache.Get(chunkX + dx, chunkZ + dz), ref min, ref max);
        return new StampBand(min, max);
    }

    private static void Include(ColumnData column, ref int min, ref int max)
    {
        if (column.MaxWaterLevel <= WorldGenerationConfig.SeaLevel) return;
        min = Math.Min(min, column.MinHeight);
        max = Math.Max(max, column.MaxWaterLevel);
    }

    /// <summary>Plugs this chunk's openings beside and under raised water (see the class summary).</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int chunkX, int chunkZ, int worldY0)
    {
        var band = WriteBand(column, chunkX, chunkZ);
        var fromY = Math.Max(band.Min, worldY0);
        var toY = Math.Min(band.Max, worldY0 + Chunk.Size - 1);
        if (fromY > toY) return;

        Span<int> tops = stackalloc int[4];
        Span<int> levels = stackalloc int[4];
        Span<bool> lava = stackalloc bool[4];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var ownRaised = IsRaisedWater(column, i, out var ownTop, out _);
            var any = ownRaised;
            for (var k = 0; k < 4; k++)
            {
                var (nColumn, ni) = Resolve(column, chunkX, chunkZ, x + Neighbors[k].X, z + Neighbors[k].Z);
                lava[k] = nColumn.LavaPool[ni];
                if (IsRaisedWater(nColumn, ni, out tops[k], out levels[k])) any = true;
                else levels[k] = WaterBodies.NoWater;
            }
            if (!any) continue;

            for (var y = fromY; y <= toY; y++)
            {
                var index = Chunk.Idx(x, y - worldY0, z);
                if (!FluidWakeRules.IsFlowTarget(blocks[index])) continue;
                // A plug in or beside a lava lake cools to its crust, like the rest of its bed and banks (LavaPoolCrust)
                if (ownRaised && y == ownTop)
                    Plug(blocks, ref state, index, column.LavaPool[i]);
                else if (Beside(y, tops, levels, lava, out var besideLava))
                    Plug(blocks, ref state, index, besideLava || column.LavaPool[i]);
            }
        }
    }

    // Whether a neighbor column's raised water stands beside height y (over its own top and at or under its level), and
    // whether any such neighbor holds lava
    private static bool Beside(int y, ReadOnlySpan<int> tops, ReadOnlySpan<int> levels, ReadOnlySpan<bool> lava,
        out bool anyLava)
    {
        var beside = false;
        anyLava = false;
        for (var k = 0; k < 4; k++)
        {
            if (levels[k] == WaterBodies.NoWater || y <= tops[k] || y > levels[k]) continue;
            beside = true;
            anyLava |= lava[k];
        }
        return beside;
    }

    // The column at chunk-local (x, z), which may lie in a face-neighbor chunk column
    private static (ColumnData Column, int Index) Resolve(ColumnData column, int chunkX, int chunkZ, int x, int z)
    {
        var cx = chunkX;
        var cz = chunkZ;
        if (x < 0) { cx--; x += Chunk.Size; }
        else if (x >= Chunk.Size) { cx++; x -= Chunk.Size; }
        if (z < 0) { cz--; z += Chunk.Size; }
        else if (z >= Chunk.Size) { cz++; z -= Chunk.Size; }
        var source = cx == chunkX && cz == chunkZ ? column : ColumnCache.Get(cx, cz);
        return (source, (x << Chunk.SizeShift) | z);
    }

    private static void Plug(ushort[] blocks, ref byte[]? state, int index, bool lava)
    {
        blocks[index] = lava ? LavaPoolCrust.CrustBlock : TerrainGenerator.RockBlock;
        if (state is not null) state[index] = 0;
    }
}

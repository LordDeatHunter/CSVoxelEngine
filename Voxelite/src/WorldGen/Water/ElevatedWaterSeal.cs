using System;
using VoxelEngine.Chunks;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// Plugs every opening a raised water surface could drain through, per cell, late in the fill (after the waterfalls, so
/// no stamp opens a cell afterwards), and pours each step down into the lower water as a cascade. A column holding water
/// above the sea level is flooded only over its own top (<see cref="IsRaisedWater"/>; the fill leaves its caves dry), so
/// its water touches three kinds of cell: the column's top under it, and the cells of its four neighbor columns beside it
/// from its top up to its level. Where such a neighbor holds lower water (a river's step down, or raised water meeting
/// the sea or a lower lake), its open cells from its own level up to the raised one become the <b>cascade</b>
/// (<see cref="CascadeTop"/>): a level-1 lip at the top and falling cells under it, exactly what the fluid simulation
/// settles a source spilling over that edge into (the lip is one level thinner than the source beside it and every cell
/// under fluid falls, and a falling cell standing on water never spreads), or ice where the lower surface freezes (the
/// snow pass has made it ice, and a falling sheet would spread over it). So a step is an open fall across the whole
/// channel, never a weir. Every other open cell of those (<see cref="FluidWakeRules.IsFlowTarget"/>: a cave, a cave
/// entrance, a plant, a bank lower than the water that <see cref="WaterSeal"/> missed) becomes stone, so the generated
/// water never moves when the fluid simulation wakes it. The cascade stands above its column's height, so the wake
/// never schedules it either. Each chunk writes only its own cells and reads the neighbor chunks' columns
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

    /// <summary>Plugs this chunk's openings beside and under raised water and pours its cascades (see the class
    /// summary).</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int chunkX, int chunkZ, int worldY0)
    {
        var band = WriteBand(column, chunkX, chunkZ);
        var fromY = Math.Max(band.Min, worldY0);
        var toY = Math.Min(band.Max, worldY0 + Chunk.Size - 1);
        if (fromY > toY) return;

        Span<int> tops = stackalloc int[4];
        Span<int> levels = stackalloc int[4];
        Span<bool> lava = stackalloc bool[4];
        Span<bool> frozen = stackalloc bool[4];
        int worldX0 = chunkX * Chunk.Size, worldZ0 = chunkZ * Chunk.Size;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            var ownRaised = IsRaisedWater(column, i, out var ownTop, out _);
            var any = ownRaised;
            for (var k = 0; k < 4; k++)
            {
                var (nColumn, ni) = Resolve(column, chunkX, chunkZ, x + Neighbors[k].X, z + Neighbors[k].Z);
                // An oil pool spills no water either (OilPools keeps it on dry land, so this is only a guard)
                lava[k] = nColumn.LavaPool[ni] || nColumn.OilPool[ni];
                if (IsRaisedWater(nColumn, ni, out tops[k], out levels[k]))
                {
                    any = true;
                    frozen[k] = !lava[k] && SurfaceFreezes(nColumn, ni, worldX0 + x + Neighbors[k].X,
                        worldZ0 + z + Neighbors[k].Z);
                }
                else levels[k] = WaterBodies.NoWater;
            }
            if (!any) continue;

            // A water column under a raised neighbor's level spills that neighbor over into it (its own level is the floor
            // of the cascade); NoWater where it cannot (dry, lava, a quenched crust, or nothing higher beside it)
            var ownLevel = column.WaterLevel[i];
            var pours = column.Bed[i] < ownLevel && !column.LavaPool[i] && !column.OilPool[i]
                        && !LavaPoolCrust.IsQuenched(column, x, z, worldX0, worldZ0);
            var ownFrozen = pours && SurfaceFreezes(column, i, worldX0 + x, worldZ0 + z);
            var top = pours ? CascadeTop(ownLevel, ownFrozen, levels, lava, frozen) : WaterBodies.NoWater;

            for (var y = fromY; y <= toY; y++)
            {
                var index = Chunk.Idx(x, y - worldY0, z);
                if (!FluidWakeRules.IsFlowTarget(blocks[index])) continue;
                if (pours && y > ownLevel)
                {
                    // Over its own water the column only takes the cascade, or a plug beside lava: a water neighbor's cells
                    // over the cascade's top are its ice, which holds without one
                    if (top != WaterBodies.NoWater && y <= top)
                        Pour(blocks, ref state, index, ownFrozen, y == top);
                    else if (Beside(y, tops, levels, lava, out var besideLava) && besideLava)
                        Plug(blocks, ref state, index, true);
                    continue;
                }
                // A plug in or beside a lava lake cools to its crust, like the rest of its bed and banks (LavaPoolCrust)
                if (ownRaised && y == ownTop)
                    Plug(blocks, ref state, index, column.LavaPool[i]);
                else if (Beside(y, tops, levels, lava, out var besideLava))
                    Plug(blocks, ref state, index, besideLava || column.LavaPool[i]);
            }
        }
    }

    /// <summary>The highest cell of a water column at <paramref name="ownLevel"/> that the raised water beside it spills
    /// into, <see cref="WaterBodies.NoWater"/> where nothing beside it stands higher: the highest neighbor level over its
    /// own, lava excluded, less one where that neighbor's surface is ice over a column whose own is not (its top source is
    /// frozen, so the spill starts a cell lower). A frozen column takes the whole height as ice.</summary>
    internal static int CascadeTop(int ownLevel, bool ownFrozen, ReadOnlySpan<int> levels, ReadOnlySpan<bool> lava,
        ReadOnlySpan<bool> frozen)
    {
        var top = WaterBodies.NoWater;
        for (var k = 0; k < levels.Length; k++)
        {
            if (levels[k] == WaterBodies.NoWater || lava[k]) continue;
            var spill = frozen[k] && !ownFrozen ? levels[k] - 1 : levels[k];
            if (spill > ownLevel && spill > top) top = spill;
        }
        return top;
    }

    /// <summary>Whether the snow pass freezes the surface of water column <paramref name="i"/> of
    /// <paramref name="column"/> at world (x, z) to ice: the same tests <see cref="SnowGenerator.StampGround"/> makes
    /// (<see cref="SnowGenerator.SurfaceFreezes"/>, whose pack-ice rule holds the snow toggle).</summary>
    private static bool SurfaceFreezes(ColumnData column, int i, int x, int z)
    {
        var height = column.Heights[i];
        if (height >= column.WaterLevel[i]) return false;
        if (FeatureExclusion.Intersects(x, z, x, z)) return false;
        return SnowGenerator.SurfaceFreezes(x, z, height, column.Biomes[i], out _);
    }

    // A cascade cell: the lip (level 1) at its top and falling water under it, or ice down a frozen fall
    private static void Pour(ushort[] blocks, ref byte[]? state, int index, bool frozen, bool lip)
    {
        if (frozen)
        {
            blocks[index] = TerrainGenerator.IceBlock;
            if (state is not null) state[index] = 0;
            return;
        }
        blocks[index] = TerrainGenerator.SeaBlock;
        (state ??= new byte[Chunk.BlockCount])[index] = lip ? FluidState.Flowing(1) : FluidState.Falling;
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

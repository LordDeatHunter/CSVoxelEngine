using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// The obsidian crust of a Charred lava lake or lava river (<see cref="ColumnData.LavaPool"/>): the top terrain cell under
/// the lava, and the top cell of every bank column that touches the lava's surface, cool to obsidian, so lava reads as
/// glassy and black-rimmed. Where a water column meets a lava column (a river crossing the Charred line, a water lake a
/// lava river runs into) the water column is quenched (<see cref="IsQuenched"/>): the fill writes obsidian in place of
/// its water, a cooled plug that keeps the two fluids apart so neither ever meets the other. A pure per-column function of the column data: a bank column beside a lava column across
/// a chunk border reads that neighbor's <see cref="ColumnCache"/> column, the same split the mud stamp uses, so every
/// chunk stamps the same cells. Runs on a generation worker right after the fluids fill.
/// </summary>
public static class LavaPoolCrust
{
    /// <summary>The block the crust is made of; resolved once.</summary>
    public static readonly ushort CrustBlock = ContentRegistry.RequireBlock("obsidian").Id;

    /// <summary>
    /// Turns the crust cells of the chunk whose minimum corner is (<paramref name="worldX0"/>, <paramref name="worldY0"/>,
    /// <paramref name="worldZ0"/>) to obsidian: each lava column's top terrain cell and each shore column's top cell
    /// (<see cref="IsShore"/>). Only solid cells change; air and fluids are left as they are.
    /// </summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var local = (x << Chunk.SizeShift) | z;
            var ly = column.Heights[local] - worldY0;
            if ((uint)ly >= Chunk.Size) continue;
            if (!column.LavaPool[local] && !IsShore(column, x, z, worldX0, worldZ0)) continue;
            var i = Chunk.Idx(x, ly, z);
            if (blocks[i] == BlockType.Air || BlockType.IsFluid(blocks[i])) continue;
            blocks[i] = CrustBlock;
        }
    }

    /// <summary>
    /// Whether chunk-local column (<paramref name="x"/>, <paramref name="z"/>) is a lava lake's shore: a dry column with a
    /// lava column on one of its four sides whose surface stands at most <see cref="WorldFeatureConfig.LavaCrustBankRise"/>
    /// cells under this column's top (a bank the lava laps against, not a cliff above it).
    /// </summary>
    public static bool IsShore(ColumnData column, int x, int z, int worldX0, int worldZ0)
    {
        var local = (x << Chunk.SizeShift) | z;
        if (column.LavaPool[local]) return false;
        var top = column.Heights[local];
        if (top < column.WaterLevel[local]) return false;
        return LavaBeside(column, x - 1, z, worldX0, worldZ0, top) || LavaBeside(column, x + 1, z, worldX0, worldZ0, top)
            || LavaBeside(column, x, z - 1, worldX0, worldZ0, top) || LavaBeside(column, x, z + 1, worldX0, worldZ0, top);
    }

    /// <summary>
    /// Whether chunk-local column (<paramref name="x"/>, <paramref name="z"/>) is a quenched water column: it holds
    /// generated water (its bed under its level, not lava) and one of its four sides holds generated lava. The fill
    /// writes <see cref="CrustBlock"/> in place of its water, so generated water never touches generated lava. A pure
    /// function of the column data (a side across a chunk border reads that neighbor's <see cref="ColumnCache"/>
    /// column), so both chunks agree.
    /// </summary>
    public static bool IsQuenched(ColumnData column, int x, int z, int worldX0, int worldZ0)
    {
        var local = (x << Chunk.SizeShift) | z;
        if (column.LavaPool[local] || column.Bed[local] >= column.WaterLevel[local]) return false;
        return LavaFluidAt(column, x - 1, z, worldX0, worldZ0) || LavaFluidAt(column, x + 1, z, worldX0, worldZ0)
            || LavaFluidAt(column, x, z - 1, worldX0, worldZ0) || LavaFluidAt(column, x, z + 1, worldX0, worldZ0);
    }

    /// <summary>
    /// Whether chunk-local cell (<paramref name="x"/>, <paramref name="ly"/>, <paramref name="z"/>) of a lava or oil column
    /// can hold its fluid without spilling, read after the carvers: the cell under it is solid when it is the bed (a cave
    /// may have opened it; a bed in the chunk below cannot be read and is taken as solid), and each of its four sides
    /// is fluid-to-be (a lava, oil or water column whose fluid reaches this y over its own bed, or the plug where it
    /// cannot hold or is quenched) or, inside this chunk, any filled cell. Across a chunk border, where the neighbor's
    /// carved cells cannot be read, a side holds when its column's ground reaches this y. The fill writes the pool's plug
    /// (<see cref="CrustBlock"/> for lava) in a cell that cannot hold: a pure function of this chunk's cells and the column
    /// data.
    /// </summary>
    public static bool Holds(ushort[] blocks, ColumnData column, int x, int ly, int z, int worldX0, int worldY0,
        int worldZ0)
    {
        var y = worldY0 + ly;
        if (ly > 0 && y - 1 == column.Bed[(x << Chunk.SizeShift) | z] && blocks[Chunk.Idx(x, ly - 1, z)] == BlockType.Air)
            return false;
        return Side(blocks, column, x - 1, ly, z, worldX0, worldZ0, y) && Side(blocks, column, x + 1, ly, z, worldX0, worldZ0, y)
            && Side(blocks, column, x, ly, z - 1, worldX0, worldZ0, y) && Side(blocks, column, x, ly, z + 1, worldX0, worldZ0, y);
    }

    // Whether the side cell (x, ly, z), possibly in a neighbor chunk, walls a pool's cell at world y
    private static bool Side(ushort[] blocks, ColumnData column, int x, int ly, int z, int worldX0, int worldZ0, int y)
    {
        var inside = (uint)x < Chunk.Size && (uint)z < Chunk.Size;
        var source = Resolve(column, ref x, ref z, worldX0, worldZ0);
        var local = (x << Chunk.SizeShift) | z;
        if (source.Bed[local] < y && y <= source.WaterLevel[local]) return true;
        // Across a chunk side the neighbor's blocks are not at hand: its column's ground reaching y walls the cell
        if (!inside) return source.Heights[local] >= y;
        return blocks[Chunk.Idx(x, ly, z)] != BlockType.Air;
    }

    // Whether the column at chunk-local (x, z), possibly in a neighbor chunk, is lava standing close enough under top
    private static bool LavaBeside(ColumnData column, int x, int z, int worldX0, int worldZ0, int top)
    {
        var source = Resolve(column, ref x, ref z, worldX0, worldZ0);
        var local = (x << Chunk.SizeShift) | z;
        return source.LavaPool[local] && source.WaterLevel[local] >= top - WorldFeatureConfig.LavaCrustBankRise;
    }

    // Whether the column at chunk-local (x, z), possibly in a neighbor chunk, holds generated lava
    private static bool LavaFluidAt(ColumnData column, int x, int z, int worldX0, int worldZ0)
    {
        var source = Resolve(column, ref x, ref z, worldX0, worldZ0);
        var local = (x << Chunk.SizeShift) | z;
        return source.LavaPool[local] && source.Bed[local] < source.WaterLevel[local];
    }

    // The column data holding chunk-local (x, z): this chunk's, or a neighbor chunk's with (x, z) made local to it
    private static ColumnData Resolve(ColumnData column, ref int x, ref int z, int worldX0, int worldZ0)
    {
        if ((uint)x < Chunk.Size && (uint)z < Chunk.Size) return column;
        var wx = worldX0 + x;
        var wz = worldZ0 + z;
        x = wx & Chunk.SizeMask;
        z = wz & Chunk.SizeMask;
        return ColumnCache.Get(wx >> Chunk.SizeShift, wz >> Chunk.SizeShift);
    }
}

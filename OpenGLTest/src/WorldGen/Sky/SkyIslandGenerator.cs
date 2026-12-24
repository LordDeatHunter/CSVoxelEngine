using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The floating sky islands' stamp and point query (<c>L-12</c>), over the sites
/// <see cref="SkyIslands"/> places. An ordinary island's column comes from its shape
/// (<see cref="SkyIslandShapes"/>), a landmass's from its plates (<see cref="SkyLandmasses"/>); either is built
/// of its sky biome's <see cref="SkyIslandPalette"/> (<see cref="SkyBiomes.OfColumn"/>), with that biome's
/// sparkle, plants and vines (<see cref="SkyFlora"/>). A pure function of position and the seed: a chunk
/// collects the few islands that reach it once and asks
/// <see cref="TryGetColumn(in SkyIsland, int, int, out int, out int)"/> per column, the very rule
/// <see cref="BlockAt"/> asks, so the point query equals the stamp bit for bit across chunk seams, and a chunk
/// reads no neighbor. Islands stack: a column may hold one island over another, each hanging clear of the
/// other, so both the stamp and the point query take the islands in the one collected order and the first to
/// put a block in a cell keeps it. It only ever replaces air; the vines hang below an island and its plants
/// stand on it, still inside the band, which the island's height roll leaves room for.
/// </summary>
public static class SkyIslandGenerator
{
    /// <summary>
    /// The cells of <paramref name="island"/> in column (x, z), inclusive world y: false outside its
    /// outline. The top is at or above the body's base and the bottom below it, so every column is at
    /// least two cells thick.
    /// </summary>
    public static bool TryGetColumn(in SkyIsland island, int x, int z, out int bottom, out int top) =>
        TryGetColumn(island, x, z, out bottom, out top, out _);

    /// <summary>
    /// <see cref="TryGetColumn(in SkyIsland, int, int, out int, out int)"/>, and the highest water cell over the column:
    /// <paramref name="top"/> itself but over a lake island's basin, whose cells over the top up to it are its lake
    /// (<see cref="SkyIslandShape.Lake"/>).
    /// </summary>
    public static bool TryGetColumn(in SkyIsland island, int x, int z, out int bottom, out int top, out int water)
    {
        if (!island.IsLandmass) return SkyIslandShapes.TryGetColumn(island, x, z, out bottom, out top, out water);
        var held = SkyLandmasses.TryGetColumn(island, x, z, out bottom, out top);
        water = top;
        return held;
    }

    /// <summary>The water the lakes are made of.</summary>
    private static readonly ushort WaterBlock = ContentRegistry.RequireBlock("water").Id;

    /// <summary>The highest island cells of column (x, z): false in open sky. Collects the column's islands
    /// itself, so it is a plain point query, slower than a chunk's stamp.</summary>
    public static bool TryGetColumn(int x, int z, out int bottom, out int top) =>
        TryGetColumn(x, z, out _, out bottom, out top);

    /// <summary>The highest island holding column (x, z) and its cells: false in open sky.</summary>
    public static bool TryGetColumn(int x, int z, out SkyIsland island, out int bottom, out int top)
    {
        Span<SkyIsland> islands = stackalloc SkyIsland[SkyIslands.MaxIslandsPerBox];
        var count = SkyIslands.CollectIslands(x, z, x, z, islands);
        island = default;
        bottom = 0;
        top = -1;
        var found = false;
        for (var k = 0; k < count; k++)
        {
            if (!TryGetColumn(islands[k], x, z, out var b, out var t) || (found && t <= top)) continue;
            found = true;
            island = islands[k];
            bottom = b;
            top = t;
        }

        return found;
    }

    /// <summary>Writes into <paramref name="into"/> the cells of every island holding column (x, z), its lake's water
    /// over the top included, in the collected order, and returns how many: 0 in open sky, more than one where islands
    /// stack. <paramref name="into"/> must be <see cref="SkyIslands.MaxIslandsPerBox"/> long. Only the islands of the
    /// storeys whose band meets <paramref name="minY"/>..<paramref name="maxY"/> are asked.</summary>
    public static int CollectSpans(int x, int z, Span<(int Bottom, int Top)> into, int minY = int.MinValue, int maxY = int.MaxValue)
    {
        Span<SkyIsland> islands = stackalloc SkyIsland[SkyIslands.MaxIslandsPerBox];
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, minY, maxY);
        var spans = 0;
        for (var k = 0; k < count; k++)
            if (TryGetColumn(islands[k], x, z, out var bottom, out _, out var water))
                into[spans++] = (bottom, water);
        return spans;
    }

    /// <summary>The island block at the cell, with its biome's sparkle, plant and vine, or air: on air this
    /// is what <see cref="Stamp"/> writes. Trees are separate (<see cref="SkyTrees"/>).</summary>
    public static ushort BlockAt(int x, int y, int z)
    {
        Span<SkyIsland> islands = stackalloc SkyIsland[SkyIslands.MaxIslandsPerBox];
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, y, y);
        for (var k = 0; k < count; k++)
        {
            if (!TryGetColumn(islands[k], x, z, out var bottom, out var top, out var water)) continue;
            var block = ColumnBlock(islands[k], x, y, z, bottom, top, water);
            if (block != BlockType.Air) return block;
        }

        return BlockType.Air;
    }

    /// <summary>Writes the islands into the air cells of the chunk whose minimum corner is
    /// (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        var yMin = Math.Max(0, WorldGenerationConfig.SkyIslandBottomY - worldY0);
        var yMax = Math.Min(Chunk.Size - 1, WorldGenerationConfig.SkyIslandTopY - worldY0);
        if (yMin > yMax) return;

        Span<SkyIsland> islands = stackalloc SkyIsland[SkyIslands.MaxIslandsPerBox];
        var count = SkyIslands.CollectIslands(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, islands,
            worldY0 + yMin, worldY0 + yMax);
        if (count == 0) return;
        var shapes = SkyColumnShapes.For(worldX0, worldZ0, islands[..count]);
        for (var k = 0; k < count; k++)
        {
            // An island whose reach misses the chunk's rows writes nothing here: its columns are not even asked
            SkyIslands.Reach(islands[k], out var low, out var high);
            if (high < worldY0 + yMin || low > worldY0 + yMax) continue;
            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
                StampColumn(blocks, shapes, islands[k], k, x, z, worldX0, worldY0, worldZ0, yMin, yMax);
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the island band, every storey's.</summary>
    internal static StampBand WriteBand() =>
        new(WorldGenerationConfig.SkyIslandBottomY, WorldGenerationConfig.SkyIslandTopY);

    /// <summary>Writes one island's cells of one column into the chunk's air: its body, the plant over its top
    /// and the longest vine under it, between the local rows <paramref name="yMin"/> and <paramref name="yMax"/>. The
    /// column's shape comes from <paramref name="shapes"/>, where <paramref name="island"/> is number <paramref name="k"/>.</summary>
    private static void StampColumn(ushort[] blocks, SkyColumnShapes shapes, in SkyIsland island, int k, int x, int z,
        int worldX0, int worldY0, int worldZ0, int yMin, int yMax)
    {
        if (!shapes.TryGet(k, x, z, out var bottom, out var top, out var water)) return;
        var wx = worldX0 + x;
        var wz = worldZ0 + z;

        var lo = Math.Max(yMin, bottom - SkyIslandConfig.SkyVineMaxLength - worldY0);
        var hi = Math.Min(yMax, Math.Max(top + 1, water) - worldY0);
        if (lo > hi) return;

        for (var y = lo; y <= hi; y++)
        {
            var i = Chunk.Idx(x, y, z);
            if (blocks[i] != BlockType.Air) continue;
            var block = ColumnBlock(island, wx, worldY0 + y, wz, bottom, top, water);
            if (block != BlockType.Air) blocks[i] = block;
        }
    }

    // The one cell rule of an island column: its lake's water over the top (no plant grows under it), else its biome's
    // blocks, plant and vine
    private static ushort ColumnBlock(in SkyIsland island, int x, int y, int z, int bottom, int top, int water)
    {
        if (y > top && y <= water) return WaterBlock;
        return SkyFlora.BlockAt(SkyBiomes.PaletteOfColumn(island, x, z), x, y, z, bottom, top);
    }
}

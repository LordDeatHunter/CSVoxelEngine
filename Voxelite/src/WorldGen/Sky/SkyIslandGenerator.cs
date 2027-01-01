using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Sky.Ground;
using VoxelEngine.WorldGen.Sky.Homes;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The floating sky islands' stamp and point query (<c>L-12</c>), over the sites
/// <see cref="SkyIslands"/> places. An organic island's column comes from its built body
/// (<see cref="SkyIslandBody"/>) and may hold several spans, land under an overhang or an arch; a Legacy world's island's
/// from its shape (<see cref="SkyIslandShapes"/>), a landmass's from its plates (<see cref="SkyLandmasses"/>). All are built
/// of its sky biome's <see cref="SkyIslandPalette"/> (<see cref="SkyBiomes.OfColumn"/>), with that biome's
/// sparkle, plants and vines (<see cref="SkyFlora"/>); a Dynamic world's column takes its dress from its slope and place too
/// (<see cref="SkyCover"/>). A pure function of position and the seed: a chunk
/// collects the few islands that reach it once and asks
/// <see cref="TryGetColumn(in SkyIsland, int, int, out int, out int)"/> per column, the very rule
/// <see cref="BlockAt"/> asks, so the point query equals the stamp bit for bit across chunk seams, and a chunk
/// reads no neighbor. Islands stack: a column may hold one island over another, each hanging clear of the
/// other, so both the stamp and the point query take the islands in the one collected order, an island's spans bottom up,
/// and the first to put a block in a cell keeps it. It only ever replaces air; the vines hang below an island and its plants
/// stand on it, still inside the band, which the island's height roll leaves room for.
/// </summary>
public static class SkyIslandGenerator
{
    /// <summary>
    /// The cells of <paramref name="island"/> in column (x, z), inclusive world y: false outside its
    /// outline. Every column is at least two cells thick. Of an organic island's several spans it is the highest, the one
    /// under open sky; <see cref="SkyIslandBody.At"/> has them all.
    /// </summary>
    public static bool TryGetColumn(in SkyIsland island, int x, int z, out int bottom, out int top) =>
        TryGetColumn(island, x, z, out bottom, out top, out _);

    /// <summary>
    /// <see cref="TryGetColumn(in SkyIsland, int, int, out int, out int)"/>, and the highest water cell over the column:
    /// <paramref name="top"/> itself but over a lake island's basin, whose cells over the top up to it are its lake
    /// (<see cref="SkyIslandShape.Lake"/>), and over the pond of a Dynamic world's landmass (<see cref="SkyPonds"/>).
    /// </summary>
    public static bool TryGetColumn(in SkyIsland island, int x, int z, out int bottom, out int top, out int water)
    {
        if (island.Plan is { } plan)
        {
            var land = plan.Body.TryTop(x, z, out var span);
            (bottom, top, water) = land ? (span.Bottom, span.Top, span.Water) : (0, -1, -1);
            return land;
        }

        if (!island.IsLandmass) return SkyIslandShapes.TryGetColumn(island, x, z, out bottom, out top, out water);
        var held = SkyLandmasses.TryGetColumn(island, x, z, out bottom, out top);
        water = held && SkyIslands.Organic ? SkyPonds.ShapeColumn(island, x, z, ref top) : top;
        return held;
    }

    /// <summary>The most spans <see cref="CollectSpans"/> writes for one column.</summary>
    public const int MaxSpans = SkyIslands.MaxIslandsPerBox * SkyIslandBodyConfig.MaxSpansPerColumn;

    /// <summary>The water the lakes are made of.</summary>
    internal static readonly ushort WaterBlock = ContentRegistry.RequireBlock("water").Id;

    /// <summary>The highest island cells of column (x, z): false in open sky. Collects the column's islands
    /// itself, so it is a plain point query, slower than a chunk's stamp.</summary>
    public static bool TryGetColumn(int x, int z, out int bottom, out int top) =>
        TryGetColumn(x, z, out _, out bottom, out top);

    /// <summary>The highest island holding column (x, z) and its cells: false in open sky.</summary>
    public static bool TryGetColumn(int x, int z, out SkyIsland island, out int bottom, out int top)
    {
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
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
    /// stack or one has land under its land. <paramref name="into"/> must be <see cref="MaxSpans"/> long. Only the islands
    /// that can reach <paramref name="minY"/>..<paramref name="maxY"/> are asked.</summary>
    public static int CollectSpans(int x, int z, Span<(int Bottom, int Top)> into, int minY = int.MinValue, int maxY = int.MaxValue)
    {
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, minY, maxY);
        var spans = 0;
        for (var k = 0; k < count; k++)
        {
            if (islands[k].Plan is { } plan)
            {
                foreach (ref readonly var span in plan.Body.At(x, z)) into[spans++] = (span.Bottom, span.Water);
                continue;
            }

            if (TryGetColumn(islands[k], x, z, out var bottom, out _, out var water)) into[spans++] = (bottom, water);
        }

        return spans;
    }

    /// <summary>The island block at the cell, with its biome's sparkle, plant and vine, or air: on air this
    /// is what <see cref="Stamp"/> writes. Trees are separate (<see cref="SkyTrees"/>).</summary>
    public static ushort BlockAt(int x, int y, int z)
    {
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, y, y);
        for (var k = 0; k < count; k++)
        {
            if (islands[k].Plan is { } plan)
            {
                foreach (ref readonly var span in plan.Body.At(x, z))
                {
                    var land = SpanBlock(islands[k], x, y, z, span.Bottom, span.Top, span.Water);
                    if (land != BlockType.Air) return land;
                }

                continue;
            }

            if (!TryGetColumn(islands[k], x, z, out var bottom, out var top, out var water)) continue;
            var block = SpanBlock(islands[k], x, y, z, bottom, top, water);
            if (block != BlockType.Air) return block;
        }

        return BlockType.Air;
    }

    // One cell of one span of an island's column (x, z)
    private static ushort SpanBlock(in SkyIsland island, int x, int y, int z, int bottom, int top, int water) => SkyBiomes.OnSkyGround
        ? DressedBlock(SkyCover.Of(island, x, z, top, water, SkySlope.Of(island, x, z, top)), x, y, z, bottom, top, water)
        : ColumnBlock(SkyBiomes.PaletteOfColumn(island, x, z), x, y, z, bottom, top, water);

    // One cell of a dressed column: no plant or vine where the sky people's homes keep clear
    private static ushort DressedBlock(in SkyDress dress, int x, int y, int z, int bottom, int top, int water)
    {
        var block = dress.BlockAt(y, bottom, top, water);
        var flora = block != BlockType.Air && (y < bottom || y > Math.Max(top, water));
        return flora && SkyHomes.Covers(x, y, z) ? BlockType.Air : block;
    }

    /// <summary>Writes the islands into the air cells of the chunk whose minimum corner is
    /// (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        var yMin = Math.Max(0, WorldGenerationConfig.SkyIslandBottomY - worldY0);
        var yMax = Math.Min(Chunk.Size - 1, WorldGenerationConfig.SkyIslandTopY - worldY0);
        if (yMin > yMax) return;

        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, islands,
            worldY0 + yMin, worldY0 + yMax);
        if (count == 0) return;
        var shapes = SkyColumnShapes.For(worldX0, worldZ0, islands[..count]);
        for (var k = 0; k < count; k++)
        {
            // An island whose reach misses the chunk's rows writes nothing here: its columns are not even asked
            SkyIslands.Reach(islands[k], out var low, out var high);
            if (high < worldY0 + yMin || low > worldY0 + yMax) continue;
            if (islands[k].Plan is { } plan)
            {
                StampBody(blocks, islands[k], plan.Body, worldX0, worldY0, worldZ0, yMin, yMax);
                continue;
            }

            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                if (!shapes.TryGet(k, x, z, out var bottom, out var top, out var water)) continue;
                if (!SkyBiomes.OnSkyGround)
                    StampColumn(blocks, islands[k], x, z, bottom, top, water, worldX0, worldY0, worldZ0, yMin, yMax);
                else if (Reaches(bottom, top, water, worldY0 + yMin, worldY0 + yMax))
                    StampDressed(blocks, SkyCover.Of(islands[k], worldX0 + x, worldZ0 + z, top, water, SkySlope.Of(shapes, k, x, z, top)),
                        x, z, bottom, top, water, worldX0, worldY0, worldZ0, yMin, yMax);
            }
        }
    }

    // Writes an organic island's part of the chunk: only the columns its body lies in, every span of them
    private static void StampBody(ushort[] blocks, in SkyIsland island, SkyIslandBody body, int worldX0, int worldY0, int worldZ0,
        int yMin, int yMax)
    {
        for (var wx = Math.Max(worldX0, body.MinX); wx <= Math.Min(worldX0 + Chunk.Size - 1, body.MaxX); wx++)
        for (var wz = Math.Max(worldZ0, body.MinZ); wz <= Math.Min(worldZ0 + Chunk.Size - 1, body.MaxZ); wz++)
            foreach (ref readonly var span in body.At(wx, wz))
                if (Reaches(span.Bottom, span.Top, span.Water, worldY0 + yMin, worldY0 + yMax))
                    StampDressed(blocks, SkyCover.Of(island, wx, wz, span.Top, span.Water, SkySlope.Of(body, wx, wz, span.Top)),
                        wx - worldX0, wz - worldZ0, span.Bottom, span.Top, span.Water, worldX0, worldY0, worldZ0, yMin, yMax);
    }

    // Whether a span with its longest vine and its highest plant reaches into world rows lo..hi
    private static bool Reaches(int bottom, int top, int water, int lo, int hi) =>
        bottom - SkyIslandConfig.SkyVineMaxLength <= hi && Math.Max(top, water) + SkyDress.Headroom >= lo;

    // Writes one span of one column of a Dynamic world's island into the chunk's air, dressed
    private static void StampDressed(ushort[] blocks, in SkyDress dress, int x, int z, int bottom, int top, int water,
        int worldX0, int worldY0, int worldZ0, int yMin, int yMax)
    {
        var lo = Math.Max(yMin, bottom - dress.Hangs - worldY0);
        var hi = Math.Min(yMax, Math.Max(top, water) + SkyDress.Headroom - worldY0);
        for (var y = lo; y <= hi; y++)
        {
            var i = Chunk.Idx(x, y, z);
            if (blocks[i] != BlockType.Air) continue;
            var block = DressedBlock(dress, worldX0 + x, worldY0 + y, worldZ0 + z, bottom, top, water);
            if (block != BlockType.Air) blocks[i] = block;
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the island band, every storey's.</summary>
    internal static StampBand WriteBand() =>
        new(WorldGenerationConfig.SkyIslandBottomY, WorldGenerationConfig.SkyIslandTopY);

    /// <summary>Writes one span of one column of a Legacy world's island into the chunk's air: its body, the plant over its top
    /// and the longest vine under it, between the local rows <paramref name="yMin"/> and <paramref name="yMax"/>.</summary>
    private static void StampColumn(ushort[] blocks, in SkyIsland island, int x, int z, int bottom, int top, int water,
        int worldX0, int worldY0, int worldZ0, int yMin, int yMax)
    {
        var wx = worldX0 + x;
        var wz = worldZ0 + z;

        var lo = Math.Max(yMin, bottom - SkyIslandConfig.SkyVineMaxLength - worldY0);
        var hi = Math.Min(yMax, Math.Max(top + 1, water) - worldY0);
        if (lo > hi) return;

        var palette = SkyBiomes.PaletteOfColumn(island, wx, wz);
        for (var y = lo; y <= hi; y++)
        {
            var i = Chunk.Idx(x, y, z);
            if (blocks[i] != BlockType.Air) continue;
            var block = ColumnBlock(palette, wx, worldY0 + y, wz, bottom, top, water);
            if (block != BlockType.Air) blocks[i] = block;
        }
    }

    // The one cell rule of an island column: its lake's water over the top (no plant grows under it), else its biome's
    // blocks, plant and vine
    private static ushort ColumnBlock(SkyIslandPalette palette, int x, int y, int z, int bottom, int top, int water)
    {
        if (y > top && y <= water) return WaterBlock;
        return SkyFlora.BlockAt(palette, x, y, z, bottom, top);
    }
}

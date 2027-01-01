using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky.Ground;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The sky islands' trees (<c>L-13</c>): the broad sky oak of the meadow and the glowing
/// crystal tree of the frost highland (<see cref="SkyIslandPalette.Tree"/>). The sky has no heightmap, so
/// they do not go through <see cref="TreeGenerator"/>: the sky is cut into square cells of
/// <see cref="SkyIslandConfig.SkyTreeCellBlocks"/> columns, and each cell roots at most one tree, a pure
/// function of (cell, seed). A hash picks the root column (at least <see cref="SkyIslandConfig.SkyTreeCellMargin"/>
/// inside the cell); it must be an island column whose top cell is its biome's plain top (not a sparkle), the
/// island's biome picks the species and its chance, and the tree roots in the cell over that top. It grows to
/// maturity in a <see cref="SkyTreeSpace"/>: the band's open sky inside its own cell's columns only, so two
/// trees never meet, a tree never enters an island and never leaves the band. The grown shape is cached
/// (<see cref="GenerationalCache{TKey, TValue}"/>, a pure function of its key) and every chunk it crosses
/// stamps the part inside itself, so a tree is the same whichever chunk stamps it. Every storey of the sky
/// (<see cref="SkyStoreys"/>) has its own trees: a cell roots at most one per storey, on that storey's islands only and
/// inside its band (in a Dynamic world, whose islands stand at any height, the land whose top belongs to the storey,
/// <see cref="SkyStoreys.OfHeight"/>), the first band's with the salt and the roll they always had, so the storeys over it move none of its
/// trees. That is a Legacy world's rule; a Dynamic world's cell roots several trees, its woods and its lone ones
/// (<see cref="SkyStands"/>), and everything else here is the same.
/// </summary>
internal static class SkyTrees
{
    private const int CellBlocks = SkyIslandConfig.SkyTreeCellBlocks;
    private const int Margin = SkyIslandConfig.SkyTreeCellMargin;
    private const int RootSpan = CellBlocks - 2 * Margin;
    private const int Salt = 0x534B5452; // "SKTR"

    private static readonly GenerationalCache<(int X, int Z, int Storey), TreeBatches.TreeShape[]> Cache =
        new(WorldGenerationConfig.SkyTreeCacheCapacity, WorldGenerationConfig.SkyTreeCacheGenerations);

    // A static field, not a lambda at the call site: a closure would allocate on every call (see
    // TreeBatches.BuildShapeFor)
    private static readonly Func<(int X, int Z, int Storey), TreeBatches.TreeShape[]> BuildFor =
        static key => BuildCell(key.X, key.Z, key.Storey);

    static SkyTrees()
    {
        if (Chunk.Size % CellBlocks != 0)
            throw new InvalidOperationException($"SkyTreeCellBlocks ({CellBlocks}) must divide the chunk size.");
        if (RootSpan < 1)
            throw new InvalidOperationException("SkyTreeCellMargin leaves no root column in a sky tree cell.");
    }

    /// <summary>Drops every cached tree (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>Which tree cell world column coordinate <paramref name="v"/> lies in.</summary>
    internal static int CellOf(int v) => (int)Math.Floor((double)v / CellBlocks);

    /// <summary>The trees of <paramref name="storey"/> rooted in cell (cellX, cellZ): at most one in a Legacy world.</summary>
    internal static TreeBatches.TreeShape[] TreesOf(int cellX, int cellZ, int storey = 0) =>
        Cache.GetOrAdd((cellX, cellZ, storey), BuildFor);

    /// <summary>
    /// Writes the part of every sky tree inside the chunk whose minimum corner is (worldX0, worldY0, worldZ0)
    /// into <paramref name="blocks"/>, with each cell's state byte into <paramref name="state"/> (allocated on
    /// the first write). Runs after <see cref="SkyIslandGenerator.Stamp"/>; a tree cell is open sky before the
    /// flora, so it only ever writes over air or a plant or vine, and leaves anything solid alone.
    /// </summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (!WriteBand().Reaches(worldY0)) return;
        // A chunk no island reaches, and none under it by a tree's height, holds no part of a tree
        var buffer = new SkyIslandBuffer();
        if (SkyIslands.CollectIslands(worldX0, worldZ0, worldX0 + Chunk.Size - 1, worldZ0 + Chunk.Size - 1, buffer, worldY0 - SkyIslandConfig.SkyTreeRows,
                worldY0 + Chunk.Size - 1) == 0)
            return;

        var yTop = worldY0 + Chunk.Size - 1;
        var live = SkyStoreys.Live;
        for (var storey = 0; storey < live; storey++)
        {
            // An organic island's tree roots in its storey and may grow out of it
            var headroom = SkyIslands.Organic ? SkyIslandConfig.SkyTreeRows : 0;
            if (SkyStoreys.Top(storey) + headroom < worldY0 || SkyStoreys.Bottom(storey) > yTop) continue;
            StampStorey(blocks, ref state, worldX0, worldY0, worldZ0, storey);
        }
    }

    // Writes the part of every tree of the storey inside the chunk
    private static void StampStorey(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0, int storey)
    {
        var yTop = worldY0 + Chunk.Size - 1;
        for (var cx = CellOf(worldX0); cx <= CellOf(worldX0 + Chunk.Size - 1); cx++)
        for (var cz = CellOf(worldZ0); cz <= CellOf(worldZ0 + Chunk.Size - 1); cz++)
        foreach (var tree in TreesOf(cx, cz, storey))
        {
            if (tree.MaxY < worldY0 || tree.MinY > yTop) continue;

            foreach (var cell in tree.Cells)
            {
                var y = cell.Y - worldY0;
                if (y < 0 || y >= Chunk.Size) continue;
                var index = Chunk.Idx(cell.X - worldX0, y, cell.Z - worldZ0);
                if (BlockType.IsSolid(blocks[index])) continue;
                blocks[index] = cell.Block;
                state ??= new byte[Chunk.BlockCount];
                state[index] = cell.State;
            }
        }
    }

    /// <summary>Every world y <see cref="Stamp"/> can write: the island band (the tree space never leaves it).</summary>
    internal static StampBand WriteBand() => SkyIslandGenerator.WriteBand();

    /// <summary>The cache's factory: the trees of one cell and storey. An upper storey's roll takes a salt of its own.</summary>
    private static TreeBatches.TreeShape[] BuildCell(int cellX, int cellZ, int storey)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ (Salt + 0x100 * storey));
        var x0 = cellX * CellBlocks;
        var z0 = cellZ * CellBlocks;
        if (SkyBiomes.OnSkyGround) return SkyStands.Grow(x0, z0, storey, hash);
        return Build(x0, z0, storey, hash) is { } tree ? [tree] : [];
    }

    // A Legacy world's one tree of a cell, or null
    private static TreeBatches.TreeShape? Build(int x0, int z0, int storey, ulong hash)
    {
        // The root point, and while it misses (under water, or in open sky) in a cell a lake island crosses, a few more
        // hashed points, so a lake island's thin rim ring is wooded nearly cell by cell; any other cell keeps its one point
        int x = 0, z = 0, top = -1;
        SkyIsland island = default;
        var rooted = false;
        var tries = CrossesLake(x0, z0, storey) ? SkyIslandConfig.LakeRootTries : 1;
        for (var attempt = 0; attempt < tries && !rooted; attempt++)
        {
            x = x0 + Margin + (int)(SplitMix64.Unit(hash, attempt == 0 ? 0 : 10 + 2 * attempt) * RootSpan);
            z = z0 + Margin + (int)(SplitMix64.Unit(hash, attempt == 0 ? 1 : 11 + 2 * attempt) * RootSpan);
            rooted = TryPickRootIsland(x, z, storey, SplitMix64.Unit(hash, 3), out island, out top);
        }
        if (!rooted) return null;
        var palette = SkyBiomes.PaletteOfColumn(island, x, z);
        var chance = island.IsLandmass ? GardenPlacement.TreeChanceAt(island, x, z, palette.TreeChance) : palette.TreeChance;
        if (palette.Tree is not { } species || SplitMix64.Unit(hash, 2) >= chance) return null;
        if (SkyFlora.IsSparkle(palette, x, z)) return null;

        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var space = new SkyTreeSpace(x0, z0, CellBlocks, SkyStoreys.Bottom(storey), SkyStoreys.Top(storey));
        var graph = TreeGrower.GrowToMaturity(species, x, top + 1, z, space);
        var cells = TreeRasterizer.Rasterize(graph, species, space, out var woodCount).ToArray();
        WorldgenStats.AddGrow(System.Diagnostics.Stopwatch.GetTimestamp() - start);
        return TreeBatches.TreeShape.Build(species, x, top + 1, z, cells, woodCount);
    }

    // Whether a lake island of the storey reaches into the tree cell whose west-north corner is (x0, z0)
    private static bool CrossesLake(int x0, int z0, int storey)
    {
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(x0, z0, x0 + CellBlocks - 1, z0 + CellBlocks - 1, islands,
            SkyStoreys.Bottom(storey), SkyStoreys.Top(storey));
        for (var k = 0; k < count; k++)
            if (islands[k].Storey == storey && islands[k].HasLake) return true;
        return false;
    }

    /// <summary>The island of <paramref name="storey"/> a tree in column (x, z) roots on and its top there: where the
    /// storey's land stacks, islands or the spans of one, the 0..1 <paramref name="roll"/> picks one of them, so land under
    /// an overhang grows trees too, but no cave does. False in open sky and under a lake's water.</summary>
    internal static bool TryPickRootIsland(int x, int z, int storey, float roll, out SkyIsland island, out int top)
    {
        var buffer = new SkyIslandBuffer();
        Span<SkyIsland> islands = buffer;
        var count = SkyIslands.CollectIslands(x, z, x, z, islands, SkyStoreys.Bottom(storey), SkyStoreys.Top(storey));
        Span<(int Island, int Top)> land = stackalloc (int, int)[SkyIslandGenerator.MaxSpans];
        var holding = 0;
        for (var k = 0; k < count; k++)
        {
            if (islands[k].Plan is { } plan)
            {
                foreach (ref readonly var span in plan.Body.At(x, z))
                    if (span.Water == span.Top && SkyStoreys.OfHeight(span.Top) == storey && plan.Body.Caves?.IsFloor(x, z, span.Top) != true)
                        land[holding++] = (k, span.Top);
            }
            else if (SkyIslandGenerator.TryGetColumn(islands[k], x, z, out _, out var columnTop, out var water)
                     && (islands[k].IsLandmass && SkyIslands.Organic ? SkyStoreys.OfHeight(columnTop) : islands[k].Storey) == storey)
            {
                land[holding++] = (k, water == columnTop ? columnTop : Flooded);
            }
        }

        island = default;
        top = -1;
        if (holding == 0) return false;

        var (picked, rootTop) = land[(int)(roll * holding)];
        (island, top) = (islands[picked], rootTop);
        return rootTop != Flooded;
    }

    // The top of a column that holds water: nothing roots there
    private const int Flooded = -1;
}

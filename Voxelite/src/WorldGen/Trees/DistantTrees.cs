using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Sources;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// The forests as the outermost far-LOD ring reads them (<see cref="DistantTerrainFill"/>): every tree stands where
/// worldgen roots one (<see cref="TreeGenerator.TryGetSite"/>), wearing one of a few shapes of its species grown once on
/// open ground instead of its own. Growing each tree is most of a surface chunk's cost, and which branch it grew cannot
/// be told in a cell a whole chunk wide; how many trees there are, how tall and how wide, can. Thread-safe.
/// </summary>
internal static class DistantTrees
{
    /// <summary>How many shapes a species has; a tree's own column picks one.</summary>
    private const int Variants = 4;

    // One tree: its root cell and the shape it wears
    private readonly record struct Site(int X, int BaseY, int Z, Shape Shape);

    // A grown tree's cells relative to its root cell, with the rows they span
    private sealed record Shape(TreeCell[] Cells, int WoodCount, int MinY, int MaxY);

    private static readonly ConcurrentDictionary<(TreeSpecies Species, int Variant), Shape> Shapes = new();
    private static readonly Func<(TreeSpecies Species, int Variant), Shape> GrowShape = static key => Grow(key.Species, key.Variant);

    // The trees rooted in each chunk column: a column's chunks and its eight neighbors all ask for them
    private static readonly GenerationalCache<(int X, int Z), Site[]> Sites =
        new(WorldGenerationConfig.DistantTreeColumnCacheCapacity, WorldGenerationConfig.CellCacheGenerations);
    private static readonly Func<(int X, int Z), Site[]> FindSites = static key => Find(key.X, key.Z);

    /// <summary>Forgets every column's trees; only <see cref="WorldSeed.Apply"/> calls it (the shapes do not depend on
    /// the seed).</summary>
    internal static void ResetCache() => Sites.Clear();

    /// <summary>Writes every tree crossing the chunk whose minimum corner is (<paramref name="worldX0"/>,
    /// <paramref name="worldY0"/>, <paramref name="worldZ0"/>) into its air cells, wood before leaves.</summary>
    internal static void Stamp(ushort[] blocks, int worldX0, int worldY0, int worldZ0)
    {
        var reach = TreeGenerator.ReachChunkRadius;
        var cx = worldX0 >> Chunk.SizeShift;
        var cz = worldZ0 >> Chunk.SizeShift;
        for (var pass = 0; pass < 2; pass++)
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
            foreach (var site in Sites.GetOrAdd((cx + dx, cz + dz), FindSites))
                if (!SuppliedColumns.Holds(site.X, site.Z))
                    StampTree(blocks, site, wood: pass == 0, worldX0, worldY0, worldZ0);
    }

    private static void StampTree(ushort[] blocks, in Site site, bool wood, int worldX0, int worldY0, int worldZ0)
    {
        var shape = site.Shape;
        if (site.BaseY + shape.MaxY < worldY0 || site.BaseY + shape.MinY >= worldY0 + Chunk.Size) return;
        var cells = wood ? shape.Cells.AsSpan(0, shape.WoodCount) : shape.Cells.AsSpan(shape.WoodCount);
        var (x0, y0, z0) = (site.X - worldX0, site.BaseY - worldY0, site.Z - worldZ0);
        foreach (ref readonly var cell in cells)
        {
            var (x, y, z) = (x0 + cell.X, y0 + cell.Y, z0 + cell.Z);
            if (((x | y | z) & ~Chunk.SizeMask) != 0) continue;
            ref var block = ref blocks[Chunk.Idx(x, y, z)];
            if (block == BlockType.Air) block = cell.Block;
        }
    }

    private static Site[] Find(int cx, int cz)
    {
        List<Site>? found = null;
        for (var x = cx * Chunk.Size; x < (cx + 1) * Chunk.Size; x++)
        for (var z = cz * Chunk.Size; z < (cz + 1) * Chunk.Size; z++)
            if (TreeGenerator.TryGetSite(x, z, out var species, out var baseY))
                (found ??= []).Add(new Site(x, baseY, z,
                    Shapes.GetOrAdd((species, (int)(SplitMix64.Hash(x, z, 0) % Variants)), GrowShape)));
        return found?.ToArray() ?? [];
    }

    private static Shape Grow(TreeSpecies species, int variant)
    {
        // Far enough apart that every variant draws its own stream; the ground is flat, just under the root
        var x = variant * 4096;
        var space = new VirtualTreeSpace(static (_, _) => -1);
        var graph = TreeGrower.GrowToMaturity(species, x, 0, 0, space, worldSeed: 0);
        var cells = TreeRasterizer.Rasterize(graph, species, space, out var woodCount).ToArray();
        int minY = 0, maxY = 0;
        for (var i = 0; i < cells.Length; i++)
        {
            cells[i] = cells[i] with { X = cells[i].X - x };
            minY = Math.Min(minY, cells[i].Y);
            maxY = Math.Max(maxY, cells[i].Y);
        }

        return new Shape(cells, woodCount, minY, maxY);
    }
}

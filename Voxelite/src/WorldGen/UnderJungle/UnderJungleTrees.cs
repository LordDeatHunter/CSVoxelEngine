using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Shrines;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Logics;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// The underground jungle's trees, grown by the tree system like every other: at most one large duskfig to a
/// <see cref="UnderJungleConfig.LargeTreeCell"/> square of columns, where the roof is high enough for the whole of it,
/// and many small jungle trees, one to a <see cref="UnderJungleConfig.SmallTreeCell"/> square, grown round the large
/// ones. Each tree stays inside its own square, so it is a pure function of the square and the seed.
/// </summary>
internal static class UnderJungleTrees
{
    private const int LargeSalt = 0x6B41;
    private const int SmallSalt = 0x6B42;
    private const string LargeSpecies = "duskfig";
    private const string SmallSpecies = "jungle_tree";

    // A large tree's trunk keeps this far from its square's edge, so its crown fits inside
    private const int LargeMargin = 15;
    private const int SmallMargin = 3;
    private const int SmallHeadroom = 13;

    private sealed record Grown(TreeBatches.TreeShape Shape, HashSet<long> Cells);

    private static readonly GenerationalCache<(int X, int Z), Grown?> Large =
        new(WorldGenerationConfig.HellTreeCacheCapacity, WorldGenerationConfig.HellTreeCacheGenerations);

    private static readonly GenerationalCache<(int X, int Z), TreeBatches.TreeShape?> Small =
        new(WorldGenerationConfig.HellTreeCacheCapacity, WorldGenerationConfig.HellTreeCacheGenerations);

    private static readonly Func<(int X, int Z), Grown?> BuildLargeFor = static key => BuildLarge(key.X, key.Z);
    private static readonly Func<(int X, int Z), TreeBatches.TreeShape?> BuildSmallFor = static key => BuildSmall(key.X, key.Z);

    internal static void ResetCache()
    {
        Large.Clear();
        Small.Clear();
    }

    /// <summary>Writes the part of every tree inside the chunk.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        ForSquares(worldX0, worldZ0, UnderJungleConfig.LargeTreeCell, out var x0, out var x1, out var z0, out var z1);
        for (var x = x0; x <= x1; x++)
        for (var z = z0; z <= z1; z++)
            Write(blocks, ref state, Large.GetOrAdd((x, z), BuildLargeFor)?.Shape, worldX0, worldY0, worldZ0);

        ForSquares(worldX0, worldZ0, UnderJungleConfig.SmallTreeCell, out x0, out x1, out z0, out z1);
        for (var x = x0; x <= x1; x++)
        for (var z = z0; z <= z1; z++)
            Write(blocks, ref state, Small.GetOrAdd((x, z), BuildSmallFor), worldX0, worldY0, worldZ0);
    }

    /// <summary>The root of the large tree of the square holding column (<paramref name="x"/>, <paramref name="z"/>), or false.</summary>
    internal static bool TryLargeRoot(int x, int z, out (int X, int Y, int Z) root)
    {
        const int cell = UnderJungleConfig.LargeTreeCell;
        var tree = Large.GetOrAdd((Square(x, cell), Square(z, cell)), BuildLargeFor);
        root = tree == null ? default : (tree.Shape.Cells[0].X, tree.Shape.Cells[0].Y, tree.Shape.Cells[0].Z);
        return tree != null;
    }

    private static int Square(int world, int cell) => MathUtils.FloorToInt(world / (float)cell);

    private static void ForSquares(int worldX0, int worldZ0, int cell, out int x0, out int x1, out int z0, out int z1)
    {
        (x0, x1) = (Square(worldX0, cell), Square(worldX0 + Chunk.SizeMask, cell));
        (z0, z1) = (Square(worldZ0, cell), Square(worldZ0 + Chunk.SizeMask, cell));
    }

    private static void Write(ushort[] blocks, ref byte[]? state, TreeBatches.TreeShape? tree, int worldX0, int worldY0, int worldZ0)
    {
        if (tree == null || tree.MaxY < worldY0 || tree.MinY > worldY0 + Chunk.SizeMask) return;
        foreach (var c in tree.Cells)
        {
            int x = c.X - worldX0, y = c.Y - worldY0, z = c.Z - worldZ0;
            if ((uint)x >= Chunk.Size || (uint)y >= Chunk.Size || (uint)z >= Chunk.Size) continue;
            var i = Chunk.Idx(x, y, z);
            blocks[i] = c.Block;
            (state ??= new byte[Chunk.BlockCount])[i] = c.State;
        }
    }

    private static Grown? BuildLarge(int squareX, int squareZ)
    {
        const int cell = UnderJungleConfig.LargeTreeCell;
        var hash = SplitMix64.Hash(squareX, squareZ, WorldGenerationConfig.Seed ^ LargeSalt);
        if (SplitMix64.Unit(hash, 0) >= UnderJungleConfig.LargeTreeChance) return null;
        if (TreeSpeciesRegistry.TryGet(LargeSpecies) is not { } species) return null;
        for (var i = 0; i < UnderJungleConfig.LargeTreeTries; i++)
        {
            var x = squareX * cell + LargeMargin + (int)(SplitMix64.Unit(hash, 1 + 2 * i) * (cell - 2 * LargeMargin));
            var z = squareZ * cell + LargeMargin + (int)(SplitMix64.Unit(hash, 2 + 2 * i) * (cell - 2 * LargeMargin));
            var column = UnderJungleLand.ColumnAt(x, z);
            if (!IsFooting(column, x, z, 2) || JungleShrinePlacement.MeetsGate(x - LargeMargin, z - LargeMargin, x + LargeMargin, z + LargeMargin)) continue;
            // The tree's own rolled height, its crown included, has to fit under the roof over its trunk
            var height = GnarledTreePlan.HeightOf(TreeGrower.TreeEnergyAt(species, x, column.Floor, z, WorldGenerationConfig.Seed))
                         + species.LeafReach;
            if (column.Roof - column.Floor + 1 < height + UnderJungleConfig.TreeRoofGap) continue;

            var shape = Grow(species, x, column.Floor, z, new LandSpace(squareX * cell, squareZ * cell, cell, null));
            if (shape == null) return null;
            var cells = new HashSet<long>(shape.Cells.Length);
            foreach (var c in shape.Cells) cells.Add(CellKey.Pack(c.X, c.Y, c.Z));
            return new Grown(shape, cells);
        }
        return null;
    }

    private static TreeBatches.TreeShape? BuildSmall(int squareX, int squareZ)
    {
        const int cell = UnderJungleConfig.SmallTreeCell;
        var hash = SplitMix64.Hash(squareX, squareZ, WorldGenerationConfig.Seed ^ SmallSalt);
        var x = squareX * cell + SmallMargin + (int)(SplitMix64.Unit(hash, 1) * (cell - 2 * SmallMargin));
        var z = squareZ * cell + SmallMargin + (int)(SplitMix64.Unit(hash, 2) * (cell - 2 * SmallMargin));
        var column = UnderJungleLand.ColumnAt(x, z);
        // Few in the plains, many round water, pillars and in thickets
        if (SplitMix64.Unit(hash, 0) >= UnderJungleConfig.SmallTreeChance * (0.4f + 1.4f * column.Thicket / 255f)) return null;
        if (!IsFooting(column, x, z, 1) || column.Roof - column.Floor < SmallHeadroom) return null;
        if (JungleShrinePlacement.MeetsGate(squareX * cell, squareZ * cell, (squareX + 1) * cell - 1, (squareZ + 1) * cell - 1)) return null;
        if (TreeSpeciesRegistry.TryGet(SmallSpecies) is not { } species) return null;
        var large = Large.GetOrAdd((Square(x, UnderJungleConfig.LargeTreeCell), Square(z, UnderJungleConfig.LargeTreeCell)), BuildLargeFor);
        if (large != null && large.Cells.Contains(CellKey.Pack(x, column.Floor, z))) return null;
        return Grow(species, x, column.Floor, z, new LandSpace(squareX * cell, squareZ * cell, cell, large?.Cells));
    }

    private static TreeBatches.TreeShape? Grow(TreeSpecies species, int x, int y, int z, LandSpace space)
    {
        var graph = TreeGrower.GrowToMaturity(species, x, y, z, space);
        var cells = TreeRasterizer.Rasterize(graph, species, space, out var wood).ToArray();
        return cells.Length == 0 ? null : TreeBatches.TreeShape.Build(species, x, y, z, cells, wood);
    }

    // Dry, whole ground at one height, give or take a block, radius round the column, and no pit in it
    private static bool IsFooting(in LandColumn column, int x, int z, int radius)
    {
        for (var dx = -radius; dx <= radius; dx++)
        for (var dz = -radius; dz <= radius; dz++)
        {
            var beside = UnderJungleLand.ColumnAt(x + dx, z + dz);
            if (!beside.IsOpen || beside.HasWater || beside.Burrowed || Math.Abs(beside.Floor - column.Floor) > 1
                || UnderJungleMires.Holds(x + dx, z + dz)) return false;
        }
        return true;
    }

    // The space a tree of the land grows in: the open, dry cells of its own square, less another tree's
    private sealed class LandSpace : ITreeSpace
    {
        private readonly int _x0, _z0, _size;
        private readonly LandColumn[] _columns;
        private readonly HashSet<long>? _taken;

        internal LandSpace(int x0, int z0, int size, HashSet<long>? taken)
        {
            (_x0, _z0, _size, _taken) = (x0, z0, size, taken);
            _columns = new LandColumn[size * size];
            for (var x = 0; x < size; x++)
            for (var z = 0; z < size; z++)
                _columns[x * size + z] = UnderJungleLand.ColumnAt(x0 + x, z0 + z);
        }

        public bool IsFree(int x, int y, int z)
        {
            int lx = x - _x0, lz = z - _z0;
            if ((uint)lx >= (uint)_size || (uint)lz >= (uint)_size) return false;
            var column = _columns[lx * _size + lz];
            return column.Opens(y) && y > column.WaterTop && y > column.FallTop && column.Spring == LandColumn.None
                   && (_taken == null || !_taken.Contains(CellKey.Pack(x, y, z)));
        }
    }
}

using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Ground;

/// <summary>
/// The trees of one sky tree cell of a Dynamic world (<see cref="SkyTrees"/>): several root spots are tried one after the
/// other, each taking the tree and the chance <see cref="SkyWoods.TreeAt"/> gives it there, on turf alone and apart from
/// each other. They grow one after the other in one space, each round those before it and round the balancing stones, so a
/// wood stands as thick as the surface's and no two trees share a cell. A pure function of (cell, storey, seed).
/// </summary>
internal static class SkyStands
{
    private const int CellBlocks = SkyIslandConfig.SkyTreeCellBlocks;
    private const int Room = CellBlocks - 2 * SkyGroundConfig.TreeMargin;

    private static readonly ushort Turf = ContentRegistry.RequireBlock("sky_grass").Id;

    /// <summary>The trees of the cell whose west-north corner is (<paramref name="x0"/>, <paramref name="z0"/>), none where no
    /// land of the storey reaches it.</summary>
    internal static TreeBatches.TreeShape[] Grow(int x0, int z0, int storey, ulong hash)
    {
        var buffer = new SkyIslandBuffer();
        if (SkyIslands.CollectIslands(x0, z0, x0 + CellBlocks - 1, z0 + CellBlocks - 1, buffer, SkyStoreys.Bottom(storey),
                SkyStoreys.Top(storey)) == 0) return [];

        List<TreeBatches.TreeShape>? trees = null;
        StandSpace? space = null;
        for (var attempt = 0; attempt < SkyGroundConfig.TreeTries; attempt++)
        {
            var roll = SplitMix64.Mix(hash + (ulong)attempt);
            var x = x0 + SkyGroundConfig.TreeMargin + (int)(SplitMix64.Unit(roll, 0) * Room);
            var z = z0 + SkyGroundConfig.TreeMargin + (int)(SplitMix64.Unit(roll, 1) * Room);
            if (!SkyTrees.TryPickRootIsland(x, z, storey, SplitMix64.Unit(roll, 3), out var island, out var top)) continue;
            // A tree in a hollow's room would fill it
            if (island.Plan?.Body.Room?.IsFloor(x, z, top) == true) continue;
            var palette = SkyBiomes.PaletteOfColumn(island, x, z);
            var (tree, chance) = SkyWoods.TreeAt(island, palette, SkyBiomes.OfColumn(island, x, z), x, z, SplitMix64.Unit(roll, 4));
            if (island.IsLandmass) chance = GardenPlacement.TreeChanceAt(island, x, z, chance);
            if (tree == null || SplitMix64.Unit(roll, 2) >= chance || IsCrowded(trees, x, top, z)) continue;
            if (SkyCover.Of(island, x, z, top, top, SkySlope.Of(island, x, z, top)).Top != Turf) continue;

            space ??= new StandSpace(x0, z0, storey);
            space.GrowFrom(top);
            if (!space.IsFree(x, top + 1, z) || !space.IsFree(x, top + 2, z)) continue;
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var graph = TreeGrower.GrowToMaturity(tree, x, top + 1, z, space);
            var cells = TreeRasterizer.Rasterize(graph, tree, space, out var woodCount).ToArray();
            WorldgenStats.AddGrow(System.Diagnostics.Stopwatch.GetTimestamp() - start);
            space.Take(cells);
            (trees ??= []).Add(TreeBatches.TreeShape.Build(tree, x, top + 1, z, cells, woodCount));
        }

        return trees?.ToArray() ?? [];
    }

    private static bool IsCrowded(List<TreeBatches.TreeShape>? trees, int x, int top, int z)
    {
        if (trees == null) return false;
        foreach (var tree in trees)
            if (Math.Max(Math.Abs(tree.X - x), Math.Abs(tree.Z - z)) < SkyGroundConfig.TreeSpacing
                && Math.Abs(tree.BaseY - 1 - top) < SkyIslandConfig.IslandFloraHeadroom) return true;
        return false;
    }

    /// <summary>The cell's one space: a sky tree's own (<see cref="SkyTreeSpace"/>) less what the stones and the trees before
    /// this one hold.</summary>
    private sealed class StandSpace : ITreeSpace
    {
        private readonly SkyTreeSpace _sky;
        private readonly HashSet<long> _taken = [];
        private int _minY, _maxY;

        internal StandSpace(int x0, int z0, int storey)
        {
            _sky = new SkyTreeSpace(x0, z0, CellBlocks, SkyStoreys.Bottom(storey),
                Math.Min(WorldGenerationConfig.SkyIslandTopY, SkyStoreys.Top(storey) + SkyIslandConfig.SkyTreeRows));
            BalancingStones.CollectCells(x0, z0, CellBlocks, storey, _taken);
        }

        internal void GrowFrom(int top) => (_minY, _maxY) = (top, top + SkyIslandConfig.SkyTreeRows);

        internal void Take(TreeCell[] cells)
        {
            foreach (var cell in cells) _taken.Add(CellKey.Pack(cell.X, cell.Y, cell.Z));
        }

        public bool IsFree(int x, int y, int z) =>
            y >= _minY && y <= _maxY && !_taken.Contains(CellKey.Pack(x, y, z)) && _sky.IsFree(x, y, z);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>Rules of the per-cell tree batches (<see cref="TreeBatch"/>, <see cref="TreeBatches.BatchOf"/>).</summary>
[Collection("Worldgen shape cache")]
public sealed class TreeBatchTests
{
    public TreeBatchTests() => TestContent.EnsureLoaded();

    private static int CellTrunks(int cellX, int cellZ)
    {
        var x0 = cellX << WorldGenerationConfig.TreeCellShift;
        var z0 = cellZ << WorldGenerationConfig.TreeCellShift;
        var count = 0;
        for (var x = x0; x < x0 + WorldGenerationConfig.TreeCellBlocks; x++)
        for (var z = z0; z < z0 + WorldGenerationConfig.TreeCellBlocks; z++)
            if (TreeGenerator.TryGetTree(x, z, out _, out _))
                count++;
        return count;
    }

    /// <summary>A forest cell rooting at least <paramref name="minTrunks"/> trees, searched outward from the origin.</summary>
    private static (int CellX, int CellZ) FindForestCellWithTrunks(int minTrunks = 2)
    {
        const int maxRadius = 24;
        var half = WorldGenerationConfig.TreeCellBlocks / 2;
        for (var r = 0; r <= maxRadius; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != r) continue;
            var centerX = (cx << WorldGenerationConfig.TreeCellShift) + half;
            var centerZ = (cz << WorldGenerationConfig.TreeCellShift) + half;
            if (TerrainGenerator.BiomeAt(centerX, centerZ) != Biome.Forest) continue;
            if (CellTrunks(cx, cz) >= minTrunks)
                return (cx, cz);
        }

        throw new InvalidOperationException($"no forest cell with {minTrunks} trunks within {maxRadius} cells");
    }

    /// <summary>The forest cell and its +X neighbor, the cells every fact samples.</summary>
    private static (int CellX, int CellZ)[] SampleCells()
    {
        var (cx, cz) = FindForestCellWithTrunks();
        return [(cx, cz), (cx + 1, cz)];
    }

    private static long Key(in TreeCell cell) => CellKey.Pack(cell.X, cell.Y, cell.Z);

    private static List<(int X, int Z, int BaseY, string Species, TreeCell[] Cells)> Snapshot(TreeBatch batch) =>
        batch.Trees.Select(t => (t.X, t.Z, t.BaseY, t.Species.Name, t.Cells)).ToList();

    private static void AssertSameBatch(
        List<(int X, int Z, int BaseY, string Species, TreeCell[] Cells)> expected,
        List<(int X, int Z, int BaseY, string Species, TreeCell[] Cells)> actual)
    {
        Assert.Equal(expected.Count, actual.Count);
        for (var i = 0; i < expected.Count; i++)
        {
            Assert.Equal((expected[i].X, expected[i].Z, expected[i].BaseY, expected[i].Species),
                (actual[i].X, actual[i].Z, actual[i].BaseY, actual[i].Species));
            Assert.Equal(expected[i].Cells, actual[i].Cells);
        }
    }

    [Fact]
    public void BatchIsIndependentOfTheOrderCellsAreRequested()
    {
        var (ax, az) = FindForestCellWithTrunks();
        var (bx, bz) = (ax + 1, az);

        TreeGenerator.ResetCaches();
        var a1 = Snapshot(TreeBatches.BatchOf(ax, az));
        var b1 = Snapshot(TreeBatches.BatchOf(bx, bz));

        TreeGenerator.ResetCaches();
        var b2 = Snapshot(TreeBatches.BatchOf(bx, bz));
        var a2 = Snapshot(TreeBatches.BatchOf(ax, az));

        Assert.NotEmpty(a1);
        AssertSameBatch(a1, a2);
        AssertSameBatch(b1, b2);
        Assert.Same(TreeBatches.BatchOf(ax, az), TreeBatches.BatchOf(ax, az));
    }

    [Fact]
    public void GrownCellsOfOneBatchNeverShareACell()
    {
        foreach (var (cx, cz) in SampleCells())
        {
            var batch = TreeBatches.BatchOf(cx, cz);
            var grown = new HashSet<long>();
            var bases = new HashSet<long>();
            foreach (var tree in batch.Trees)
            {
                Assert.True(bases.Add(Key(tree.Cells[0])), $"two trees share the base cell of ({tree.X}, {tree.Z})");

                // The base cell (index 0) is excluded: the grower takes it as given and never
                // checks it, so it may sit in an earlier tree's crown. Every cell it grows is checked.
                for (var i = 1; i < tree.Cells.Length; i++)
                {
                    var c = tree.Cells[i];
                    Assert.True(grown.Add(Key(c)),
                        $"cell ({c.X}, {c.Y}, {c.Z}) of the tree at ({tree.X}, {tree.Z}) is grown twice in cell ({cx}, {cz})");
                }
            }
        }
    }

    /// <summary>
    /// A forest trunk within <see cref="TreeGenerator.ReachHorizontal"/> of a cell border whose
    /// batch shape crosses into a neighbor cell and whose 3x3 chunk-column neighborhood is forest,
    /// searched in rings of cells outward from the origin, then by column.
    /// </summary>
    private static (int X, int Z) FindForestTrunkNearCellBorder()
    {
        const int maxRadius = 24;
        var size = WorldGenerationConfig.TreeCellBlocks;
        var mask = size - 1;
        var r = TreeGenerator.ReachHorizontal;
        for (var ring = 0; ring <= maxRadius; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            var x0 = cx << WorldGenerationConfig.TreeCellShift;
            var z0 = cz << WorldGenerationConfig.TreeCellShift;
            for (var x = x0; x < x0 + size; x++)
            for (var z = z0; z < z0 + size; z++)
            {
                var nearBorder = (x & mask) < r || (x & mask) > mask - r || (z & mask) < r || (z & mask) > mask - r;
                if (!nearBorder || !TreeGenerator.TryGetTree(x, z, out _, out _)) continue;

                var chunkX = x >> Chunk.SizeShift;
                var chunkZ = z >> Chunk.SizeShift;
                var allForest = true;
                for (var dx = -1; dx <= 1 && allForest; dx++)
                for (var dz = -1; dz <= 1 && allForest; dz++)
                    allForest = TerrainGenerator.BiomeAt((chunkX + dx) * Chunk.Size + 8, (chunkZ + dz) * Chunk.Size + 8)
                                == Biome.Forest;
                if (!allForest) continue;

                // Only a tree whose batch shape really crosses into another cell tests the border
                var crosses = TreeBatches.BatchShapeOf(x, z).Cells.Any(c =>
                    TreeGenerator.CellOf(c.X) != cx || TreeGenerator.CellOf(c.Z) != cz);
                if (crosses)
                    return (x, z);
            }
        }

        throw new InvalidOperationException($"no forest trunk near a cell border within {maxRadius} cells");
    }

    [Fact]
    public void BatchTreesAreStampedWholeAcrossCellBorders()
    {
        var (x, z) = FindForestTrunkNearCellBorder();
        var tree = TreeBatches.BatchShapeOf(x, z);
        var world = TreeWorldgenFixture.Generate(x >> Chunk.SizeShift, z >> Chunk.SizeShift, reverse: false);
        var woodIds = TreeWorldgenFixture.WoodIds();

        // A tree reaches at most one chunk from its trunk, so the 3x3 columns hold all of it. Wood
        // is first-come at a border, so a cell may hold another tree's wood, but it is always wood;
        // a leaf may lose its cell to wood, never to air.
        for (var i = 0; i < tree.Cells.Length; i++)
        {
            var c = tree.Cells[i];
            Assert.True(world.TryGetValue((c.X, c.Y, c.Z), out var cell),
                $"cell ({c.X}, {c.Y}, {c.Z}) of the tree at ({x}, {z}) lies outside the generated band");
            if (i < tree.WoodCount)
                Assert.True(woodIds.Contains(cell.Block),
                    $"wood cell ({c.X}, {c.Y}, {c.Z}) of the tree at ({x}, {z}) was stamped as block {cell.Block}");
            else
                Assert.True(cell.Block != BlockType.Air,
                    $"leaf cell ({c.X}, {c.Y}, {c.Z}) of the tree at ({x}, {z}) was left air");
        }
    }
}

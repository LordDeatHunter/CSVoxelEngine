using System;
using System.Linq;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>The profile tree tables, deterministic species roll and distinct emergent ownership.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DynamicTreeProfileTests
{
    public DynamicTreeProfileTests() => TestContent.EnsureLoaded();

    [Fact]
    public void DynamicJungleSpeciesHaveDistinctRuntimeOwnersAndFitTheSharedBatchCell()
    {
        var legacy = TreeSpeciesRegistry.Require("jungle_tree");
        var canopy = TreeSpeciesRegistry.Require("mahogany");
        var giant = TreeSpeciesRegistry.Require("jungle_giant");
        Assert.True(legacy.Worldgen!.Allows(WorldGenProfile.Legacy));
        Assert.False(legacy.Worldgen.Allows(WorldGenProfile.Dynamic));
        foreach (var dynamic in new[] { canopy, giant })
        {
            Assert.False(dynamic.Worldgen!.Allows(WorldGenProfile.Legacy));
            Assert.True(dynamic.Worldgen.Allows(WorldGenProfile.Dynamic));
            Assert.Same(dynamic, TreeSpeciesRegistry.ForBlock(dynamic.WoodId));
            Assert.Same(dynamic, TreeSpeciesRegistry.ForBlock(dynamic.LeavesId));
            Assert.True(TreeGenerator.IsLeaf(dynamic.LeavesId));
            Assert.True(2 * TreeRasterizer.ReachOf(dynamic).Horizontal <= WorldGenerationConfig.TreeCellBlocks);
            foreach (var id in new[] { dynamic.WoodId, dynamic.LeavesId })
            {
                var name = SaveNames.NameOf(id);
                Assert.NotNull(name);
                Assert.True(SaveNames.TryResolve(name, out var restored));
                Assert.Equal(id, restored);
            }
        }
        Assert.Equal(3, new[] { legacy.WoodId, canopy.WoodId, giant.WoodId }.Distinct().Count());
        Assert.Equal(3, new[] { legacy.LeavesId, canopy.LeavesId, giant.LeavesId }.Distinct().Count());
        // The decay schedule reaches one past the widest crown any species wears
        Assert.Equal(TreeSpeciesRegistry.All.Where(s => s.HasLeaves).Max(s => s.LeafReach) + 1,
            new LeafDecayManager().ScheduleReach);

        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            Assert.Same(legacy, TreeGenerator.SpeciesByBiome[(int)Biome.Jungle]);
            var legacyReach = TreeGenerator.ReachHorizontal;
            Assert.Equal((legacyReach + Chunk.Size - 1) / Chunk.Size, TreeGenerator.ReachChunkRadius);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.True(TreeGenerator.ReachHorizontal >= TreeRasterizer.ReachOf(giant).Horizontal);
            Assert.True(TreeGenerator.ReachHorizontal >= TreeRasterizer.ReachOf(canopy).Horizontal);
            Assert.True(TreeGenerator.ReachUp >= TreeRasterizer.ReachOf(giant).Up);
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            Assert.Equal(legacyReach, TreeGenerator.ReachHorizontal);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void StockUnweightedRowsKeepTheirPrimaryAndJungleOptsIntoWeightedChoice()
    {
        var ordinary = TreeSpeciesRegistry.Require("mahogany");
        var giant = TreeSpeciesRegistry.Require("jungle_giant");
        foreach (var biome in Enum.GetValues<Biome>())
        {
            var row = TreeGenerator.DynamicRowFor(biome);
            if (biome == Biome.Jungle)
            {
                // The mahogany shares the jungle's weighted row with the giant and the uncommon rubber tree
                Assert.Contains(ordinary, row);
                Assert.Contains(giant, row);
                Assert.Contains(TreeSpeciesRegistry.Require("rubber_tree"), row);
                continue;
            }
            if (biome == Biome.Savanna)
            {
                // The stone pine keeps the legacy primary and shares the weighted row with the rare baobab
                Assert.Contains(TreeGenerator.SpeciesByBiome[(int)biome]!, row);
                Assert.Contains(TreeSpeciesRegistry.Require("baobab"), row);
                continue;
            }
            if (biome == Biome.Forest)
            {
                // The oak keeps the legacy primary and shares the weighted row with its rare violet variant
                Assert.Contains(TreeGenerator.SpeciesByBiome[(int)biome]!, row);
                Assert.Contains(TreeSpeciesRegistry.Require("violet_oak"), row);
                continue;
            }
            var primary = TreeGenerator.SpeciesByBiome[(int)biome];
            // A biome without a Legacy primary (charred, the wetlands) grows only Dynamic-only species, if any
            if (primary == null)
                Assert.All(row, s => Assert.False(s.Worldgen!.Allows(WorldGenProfile.Legacy), s.Name));
            else Assert.Equal([primary], row);
        }
        Assert.Null(TreeSpeciesRegistry.Require("dead_tree").Worldgen!.DynamicWeight);
        Assert.NotNull(ordinary.Worldgen!.DynamicWeight);
        Assert.NotNull(giant.Worldgen!.DynamicWeight);
        Assert.Same(TreeSpeciesRegistry.Require("cactus"), TreeGenerator.DynamicSpeciesFor(Biome.Desert, 0, 0));
    }

    [Fact]
    public void RealJungleRowChoiceIsDeterministicAcrossProfileReset()
    {
        var ordinary = TreeSpeciesRegistry.Require("mahogany");
        var giant = TreeSpeciesRegistry.Require("jungle_giant");
        var first = new TreeSpecies[128];
        try
        {
            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            for (var i = 0; i < first.Length; i++)
                first[i] = TreeGenerator.DynamicSpeciesFor(Biome.Jungle, -160 + i * 7, 320 - i * 11)!;
            Assert.Contains(ordinary, first);
            Assert.Contains(giant, first);

            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            for (var i = 0; i < first.Length; i++)
                Assert.Same(first[i], TreeGenerator.DynamicSpeciesFor(Biome.Jungle, -160 + i * 7, 320 - i * 11));
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void EmergentGiantGrowsAboveTheOrdinaryJungleCanopyOnFlatGround()
    {
        var ordinary = TreeSpeciesRegistry.Require("mahogany");
        var giant = TreeSpeciesRegistry.Require("jungle_giant");
        foreach (var (x, z) in new[] { (0, 0), (37, -12), (-200, 91), (5, 5) })
        {
            var ordinarySpace = new VirtualTreeSpace((_, _) => 0);
            var giantSpace = new VirtualTreeSpace((_, _) => 0);
            var ordinaryGraph = TreeGrower.GrowToMaturity(ordinary, x, 1, z, ordinarySpace, 1337);
            var giantGraph = TreeGrower.GrowToMaturity(giant, x, 1, z, giantSpace, 1337);
            var ordinaryCells = TreeRasterizer.Rasterize(ordinaryGraph, ordinary, ordinarySpace);
            var giantCells = TreeRasterizer.Rasterize(giantGraph, giant, giantSpace);
            Assert.True(giantCells.Where(c => c.Block == giant.WoodId).Max(c => c.Y)
                > ordinaryCells.Where(c => c.Block == ordinary.WoodId).Max(c => c.Y));
            Assert.True(giantCells.Where(c => c.Block == giant.LeavesId).Max(c => c.Y)
                > ordinaryCells.Where(c => c.Block == ordinary.LeavesId).Max(c => c.Y));
            Assert.True(giantGraph.MaxY <= 1 + TreeRasterizer.ReachOf(giant).Up);
        }
    }
}

using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>
/// Fruit on trees: a species' <c>fruitLeaves</c> scatter a minority of fruiting leaves through a crown of plain ones,
/// and its <c>vines.treeChance</c> hangs fruit on some trees and none on others, one roll per tree, both pure
/// functions of where the tree stands.
/// </summary>
public sealed class FruitTreeTests
{
    private const int Seed = 1337;

    public FruitTreeTests() => TestContent.EnsureLoaded();

    private static IEnumerable<(int X, int Z)> Roots(int count) =>
        Enumerable.Range(0, count).Select(i => (i * 61 - 900, i * -37 + 400));

    private static List<TreeCell> Grow(TreeSpecies species, int x, int z)
    {
        var space = new VirtualTreeSpace((_, _) => 0);
        return TreeRasterizer.Rasterize(TreeGrower.GrowToMaturity(species, x, 1, z, space, Seed), species, space);
    }

    private static IEnumerable<TreeSpecies> FruitingSpecies => TreeSpeciesRegistry.All.Where(s => s.FruitLeavesId != 0);

    [Fact]
    public void AFruitingCrownHoldsBothLeavesWithTheFruitAMinority()
    {
        Assert.NotEmpty(FruitingSpecies);
        foreach (var species in FruitingSpecies)
        {
            int fruit = 0, plain = 0;
            foreach (var (x, z) in Roots(6))
            {
                var cells = Grow(species, x, z);
                var treeFruit = cells.Count(c => c.Block == species.FruitLeavesId);
                var treePlain = cells.Count(c => c.Block == species.LeavesId);
                Assert.True(treeFruit > 0 && treePlain > 0,
                    $"{species.Name} at ({x}, {z}): {treeFruit} fruit and {treePlain} plain leaves, not both");
                fruit += treeFruit;
                plain += treePlain;
            }
            Assert.True(fruit < plain, $"{species.Name}: {fruit} fruit leaves against {plain} plain ones");
        }
    }

    [Fact]
    public void AFruitingCrownComesOutTheSameEveryTimeItGrows()
    {
        foreach (var species in FruitingSpecies)
        {
            var (x, z) = Roots(1).Single();
            Assert.Equal(Grow(species, x, z), Grow(species, x, z));
        }
    }

    [Fact]
    public void SomeTreesOfARolledSpeciesHangFruitAndOthersNone()
    {
        var rolled = TreeSpeciesRegistry.All.Where(s => s.VineId != 0 && s.VineTreeChance < 1f).ToList();
        Assert.NotEmpty(rolled);
        foreach (var species in rolled)
        {
            int bearing = 0, bare = 0;
            foreach (var (x, z) in Roots(24))
            {
                var hangs = Grow(species, x, z).Any(c => c.Block == species.VineId);
                if (hangs) bearing++;
                else bare++;

                // One roll per tree, a function of the spot: the same tree rolls the same again
                Assert.Equal(hangs, Grow(species, x, z).Any(c => c.Block == species.VineId));
                var space = new VirtualTreeSpace((_, _) => 0);
                if (!TreeRasterizer.HangsVines(TreeGrower.GrowToMaturity(species, x, 1, z, space, Seed), species))
                    Assert.False(hangs, $"{species.Name} at ({x}, {z}) lost its roll yet hangs fruit");
            }
            Assert.True(bearing > 0 && bare > 0, $"{species.Name}: {bearing} bearing and {bare} bare trees of 24");
        }
    }

    [Fact]
    public void NearTrunkFruitHangsCloseToTheTrunksTop()
    {
        foreach (var species in TreeSpeciesRegistry.All.Where(s => s.VineId != 0 && s.VineNearTrunk != int.MaxValue))
            foreach (var (x, z) in Roots(24))
            {
                var space = new VirtualTreeSpace((_, _) => 0);
                var graph = TreeGrower.GrowToMaturity(species, x, 1, z, space, Seed);
                var top = Enumerable.Range(0, graph.Count).Where(i => !graph[i].IsFeature)
                    .OrderByDescending(i => graph[i].Y).ThenBy(i => i).First();
                foreach (var c in TreeRasterizer.Rasterize(graph, species, space).Where(c => c.Block == species.VineId))
                {
                    var reach = System.Math.Max(System.Math.Abs(c.X - graph[top].X), System.Math.Abs(c.Z - graph[top].Z));
                    Assert.True(reach <= species.VineNearTrunk, $"{species.Name}: fruit {reach} blocks from the trunk's top");
                }
            }
    }
}

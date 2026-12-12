using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>
/// Rules of the <c>tiered</c> growth logic (<see cref="TreeTiers"/>, the spruce) and its root flares: a straight
/// trunk whose arms leave it only at tier heights and run level (bar a long arm's drooped tip), arms that reach
/// further low on the tree than near its top, no arm in a bare spike, height variety with taller trees
/// spreading wider, tiers that a tree rebuilt from the world
/// keeps, and flares that stand on the ground beside a thick root only. Every shipped tiered species is checked at
/// several roots and seeds on flat ground; nothing pins a height, a length or a count.
/// </summary>
public sealed class TieredGrowthTests
{
    private static readonly (int X, int Z, int Seed)[] Samples =
    [
        (0, 0, 11), (37, -12, 222), (-200, 91, 3333), (5, 5, 44444), (640, -310, 5), (-77, -77, 66),
        (1024, 2048, 777), (-512, 300, 8888), (90, 17, 1337), (-3, 400, 1338), (12, -900, 99), (777, 3, 4242),
    ];

    private const int RootY = 1;

    public TieredGrowthTests() => TestContent.EnsureLoaded();

    private static IEnumerable<TreeSpecies> TieredSpecies
    {
        get
        {
            var all = TreeSpeciesRegistry.All.Where(s => s.Tiers != null).ToList();
            Assert.NotEmpty(all);
            return all;
        }
    }

    /// <summary>A flat world whose ground top is y = 0, so a root stands at y = 1.</summary>
    private static VirtualTreeSpace Flat() => new((_, _) => 0);

    private static TreeGraph Mature(TreeSpecies species, (int X, int Z, int Seed) at) =>
        TreeGrower.GrowToMaturity(species, at.X, RootY, at.Z, Flat(), at.Seed);

    private static int Energy(TreeSpecies species, (int X, int Z, int Seed) at) =>
        TreeGrower.TreeEnergyAt(species, at.X, RootY, at.Z, at.Seed);

    // Horizontal (Chebyshev) distance of a node from the root column
    private static int Reach(TreeGraph graph, int i) =>
        Math.Max(Math.Abs(graph[i].X - graph.RootX), Math.Abs(graph[i].Z - graph.RootZ));

    private static bool OnTrunk(TreeGraph graph, int i) => graph[i].X == graph.RootX && graph[i].Z == graph.RootZ;

    [Fact]
    public void ArmsLeaveTheStraightTrunkOnlyAtTiersAndRunLevelWithinTheirReach()
    {
        foreach (var species in TieredSpecies)
        foreach (var at in Samples)
        {
            var graph = Mature(species, at);
            var key = TreeTiers.KeyOf(at.X, RootY, at.Z, Energy(species, at));
            for (var i = 1; i < graph.Count; i++)
            {
                var node = graph[i];
                if (node.IsFeature)
                    continue;
                var where = $"{species.Name} at ({at.X}, {at.Z}) seed {at.Seed}, node {i}";
                if (OnTrunk(graph, i))
                {
                    Assert.True(node.ParentDir == TreeDirections.Down, $"{where}: the trunk bends");
                    continue;
                }

                Assert.True(Reach(graph, i) <= species.Logic.MaxSpread(species),
                    $"{where}: reaches {Reach(graph, i)}, past the species' spread");
                var height = node.Y - RootY;
                if (node.ParentDir == TreeDirections.Up)
                {
                    // A drooped tip: one block under a level arm cell, childless, over the levels read back as features
                    var parent = graph[node.Parent];
                    Assert.True(node.ChildCount == 0 && TreeDirections.IsSide(parent.ParentDir)
                                && height >= TreeGraph.FeatureLevels(species),
                        $"{where}: a sinking branch that is no drooped arm tip");
                    continue;
                }

                // Off the trunk: a level arm (or its twig) at a tier, never further out than the species' longest arm
                Assert.True(height >= species.LowestBranchHeight
                            && species.Tiers!.IsTier(key, species.LowestBranchHeight, height),
                    $"{where}: an arm at height {height}, which is no tier");
                Assert.True(TreeDirections.IsSide(node.ParentDir), $"{where}: an arm climbs");
            }
        }
    }

    [Fact]
    public void NoArmGrowsInTheSpikeAndOnlyLongArmsDroop()
    {
        foreach (var species in TieredSpecies)
        {
            var drooped = 0;
            foreach (var at in Samples)
            {
                var graph = Mature(species, at);
                var where = $"{species.Name} at ({at.X}, {at.Z}) seed {at.Seed}";
                var energy = Energy(species, at);
                // The spike starts its tree's spike under the trunk's full height, whatever the trunk reached so far
                var spikeFoot = energy - species.Tiers!.SpikeOf(TreeTiers.KeyOf(at.X, RootY, at.Z, energy));
                for (var i = 1; i < graph.Count; i++)
                {
                    if (graph[i].IsFeature || OnTrunk(graph, i))
                        continue;
                    Assert.True(graph[i].Y - RootY < spikeFoot, $"{where}: an arm in the bare spike");
                    if (graph[i].ParentDir != TreeDirections.Up)
                        continue;
                    drooped++;
                    // The arm the tip hangs from runs at least the droop length, counting the tip
                    Assert.True(Reach(graph, i) + 1 >= species.Tiers.DroopLength, $"{where}: a short arm droops");
                }
            }
            if (species.Tiers!.DroopLength > 0)
                Assert.True(drooped > 0, $"{species.Name}: no arm droops");
        }
    }

    [Fact]
    public void ArmsReachFurtherLowOnTheTreeThanNearItsTop()
    {
        foreach (var species in TieredSpecies)
        {
            var tapered = 0;
            foreach (var at in Samples)
            {
                var graph = Mature(species, at);
                var height = graph.MaxY - RootY;
                int Widest(Func<int, bool> band) => Enumerable.Range(1, graph.Count - 1)
                    .Where(i => !graph[i].IsFeature && band(graph[i].Y - RootY))
                    .Select(i => Reach(graph, i)).DefaultIfEmpty(0).Max();

                var low = Widest(h => h < height / 3);
                var high = Widest(h => h >= height * 2 / 3);
                Assert.True(low >= high,
                    $"{species.Name} at ({at.X}, {at.Z}) seed {at.Seed}: the top third reaches {high}, the bottom {low}");
                if (low > high) tapered++;
            }
            Assert.True(tapered > Samples.Length / 2, $"{species.Name}: only {tapered} trees taper toward the top");
        }
    }

    [Fact]
    public void HeightsVaryAndATallerTreeSpreadsWider()
    {
        foreach (var species in TieredSpecies)
        {
            var trees = Samples.Select(at =>
            {
                var graph = Mature(species, at);
                var width = Enumerable.Range(0, graph.Count).Select(i => Reach(graph, i)).Max();
                return (Height: graph.MaxY - RootY, Width: width);
            }).ToList();

            Assert.True(trees.Select(t => t.Height).Distinct().Count() >= 3, $"{species.Name}: the heights barely vary");
            var shortest = trees.MinBy(t => t.Height);
            var tallest = trees.MaxBy(t => t.Height);
            // The arms scale with the tree's height, so a tall tree is a broad cone and a short one a small one
            Assert.True(tallest.Width > shortest.Width,
                $"{species.Name}: the tallest tree ({tallest}) spreads no wider than the shortest ({shortest})");
        }
    }

    [Fact]
    public void ATreeRebuiltFromTheWorldGrowsOnIntoTheSameTiers()
    {
        foreach (var species in TieredSpecies)
        foreach (var at in Samples.Take(6))
        {
            var mature = TreeGrower.MaturityStepsAt(species, at.X, RootY, at.Z, at.Seed);
            var energy = Energy(species, at);
            // Long enough that both grows finish the shape the tiers describe
            var finished = TreeGrower.GrowSteps(species, at.X, RootY, at.Z, Flat(), at.Seed, mature * 4,
                applyFeatures: false);

            var stamped = StampedTree.Stamp(species, at.Seed, at.X, RootY, at.Z, mature / 3);
            stamped.LoadAround(2 * VoxelEngine.WorldGen.Trees.Shape.TreeRasterizer.ReachOf(species).Horizontal);
            var rebuilt = TreeGraph.FromWorld(stamped.Chunks.TryGetCell, species, at.X, RootY, at.Z);
            Assert.NotNull(rebuilt);
            TreeGrower.GrowFurther(rebuilt, species, Flat(), new SplitMix64((ulong)at.Seed * 31UL + 7UL), energy,
                mature * 4, int.MaxValue);

            Assert.True(CellsOf(finished).SetEquals(CellsOf(rebuilt)),
                $"{species.Name} at ({at.X}, {at.Z}) seed {at.Seed}: regrown from the world it grew {rebuilt.Count} nodes, "
                + $"from its seed {finished.Count}");
        }
    }

    private static HashSet<(int, int, int)> CellsOf(TreeGraph graph) =>
        Enumerable.Range(0, graph.Count).Select(i => (graph[i].X, graph[i].Y, graph[i].Z)).ToHashSet();

    [Fact]
    public void FlaresStandOnTheGroundBesideAThickRootOnly()
    {
        foreach (var species in TieredSpecies.Where(s => s.Features.Any(f => f.Feature.Name == "root_flares")))
        {
            var depth = species.Features.First(f => f.Feature.Name == "root_flares").Depth;
            var flared = 0;
            foreach (var at in Samples)
            {
                var graph = Mature(species, at);
                var where = $"{species.Name} at ({at.X}, {at.Z}) seed {at.Seed}";
                for (var i = 1; i < graph.Count; i++)
                {
                    var node = graph[i];
                    if (!node.IsFeature || node.Y < RootY || OnTrunk(graph, i))
                        continue;
                    flared++;
                    Assert.True(Reach(graph, i) == 1 && node.Y < RootY + depth, $"{where}: a flare at {node.X},{node.Y},{node.Z}");
                    Assert.True(node.Y == RootY ? TreeDirections.IsSide(node.ParentDir) : node.ParentDir == TreeDirections.Down,
                        $"{where}: a flare not carried by the root or the flare under it");
                    Assert.True(node.ThicknessPx >= WorldGenerationConfig.TreeRootFlareMinRootPx
                                && node.ThicknessPx <= graph[TreeGraph.Root].ThicknessPx, $"{where}: a flare thinner than the gate or thicker than its root");
                }
            }
            Assert.True(flared > 0, $"{species.Name}: no tree grew a flare");

            // A freshly planted sapling's thin root grows none
            foreach (var at in Samples)
            {
                var sapling = new TreeGraph(at.X, RootY, at.Z, species.TipPx);
                var flare = species.Features.First(f => f.Feature.Name == "root_flares");
                flare.Feature.Apply(sapling, species, Flat(), flare.Depth, new SplitMix64((ulong)at.Seed));
                Assert.Equal(1, sapling.Count);
            }
        }
    }
}

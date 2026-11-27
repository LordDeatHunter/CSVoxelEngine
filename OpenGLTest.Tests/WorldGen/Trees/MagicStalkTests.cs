using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Trees;

/// <summary>
/// The magic stalk (<c>trees/magic_stalk.json</c>, the <c>stalk</c> growth logic, <c>growth.maxY</c>, the helix): no
/// growth node ever rises above the species' absolute ceiling, from any root height, and a root at or over the ceiling
/// grows only its minimum height; feeding never thins the trunk's base and never widens it past the trunk cap; and the
/// climbing spiral is a ramp a player can walk, every height's pads beside the next height's with headroom over them.
/// </summary>
public sealed class MagicStalkTests
{
    private const int Seed = 1337;
    private const int FullyFed = 1000;

    public MagicStalkTests() => TestContent.EnsureLoaded();

    private static TreeSpecies Stalk => TreeSpeciesRegistry.Require("magic_stalk");

    private static TreeGraph Grow(int rootY, int steps) =>
        TreeGrower.GrowSteps(Stalk, 0, rootY, 0, new VirtualTreeSpace((_, _) => rootY - 1), Seed, steps, applyFeatures: true);

    [Theory]
    [InlineData(64)]
    [InlineData(250)]
    [InlineData(400)]
    public void NoNodeRisesAboveTheCeiling(int rootY)
    {
        var graph = Grow(rootY, FullyFed);
        var ceiling = Stalk.CeilingFor(rootY);
        for (var i = 0; i < graph.Count; i++)
            Assert.True(graph[i].Y <= ceiling, $"node {i} at y {graph[i].Y} over the ceiling {ceiling}");
        Assert.True(graph.MaxY > rootY, "the stalk never grew");
    }

    [Fact]
    public void ARootOverTheCeilingGrowsOnlyItsMinimumHeight()
    {
        var rootY = Stalk.MaxY + 50;
        var graph = Grow(rootY, FullyFed);
        Assert.Equal(rootY + Stalk.MinHeight, graph.MaxY);
        Assert.True(Grow(64, FullyFed).MaxY - 64 > Stalk.MinHeight * 10, "a low stalk grows no taller than a high one");
    }

    [Fact]
    public void FeedingNeverThinsTheBaseAndStopsAtTheTrunkCap()
    {
        var previous = 0f;
        var reachedWide = false;
        foreach (var steps in new[] { 12, 50, 100, 200, 400, 600, 800, FullyFed })
        {
            var root = Grow(64, steps)[TreeGraph.Root];
            Assert.True(root.ThicknessPx >= previous, $"{steps} pulses thinned the base to {root.ThicknessPx} px from {previous}");
            Assert.True(root.ThicknessPx <= Stalk.MaxPx);
            Assert.True(2 * TreeRasterizer.BlockRadius(root.ThicknessPx) + 1 <= 16, "the trunk passed sixteen blocks");
            reachedWide |= TreeRasterizer.BlockRadius(root.ThicknessPx) >= 5;
            previous = root.ThicknessPx;
        }

        Assert.True(reachedWide, "a fully fed stalk never grew wide");
    }

    [Fact]
    public void TheSpiralIsAWalkableRamp()
    {
        var species = Stalk;
        var space = new VirtualTreeSpace((_, _) => 63);
        var graph = Grow(64, FullyFed);
        var cells = TreeRasterizer.Rasterize(graph, species, space);
        // A pad or a shoot crossing the spiral is something to stand on; either is solid over a step
        var solid = cells.Where(c => c.Block == species.WoodId || c.Block == species.HelixId)
            .Select(c => (c.X, c.Y, c.Z)).ToHashSet();

        var byHeight = solid.GroupBy(p => p.Y).ToDictionary(g => g.Key, g => g.ToList());
        var top = graph.MaxY - 1;
        for (var y = 64 + species.LowestBranchHeight; y < top; y++)
        {
            Assert.Contains(byHeight[y], p => cells.Any(c => c.Block == species.HelixId && (c.X, c.Y, c.Z) == p));
            var step = byHeight[y].Any(a => byHeight[y + 1].Any(b =>
                Math.Max(Math.Abs(a.X - b.X), Math.Abs(a.Z - b.Z)) == 1
                && !solid.Contains((b.X, b.Y + 1, b.Z)) && !solid.Contains((b.X, b.Y + 2, b.Z))
                && !solid.Contains((a.X, a.Y + 1, a.Z)) && !solid.Contains((a.X, a.Y + 2, a.Z))));
            Assert.True(step, $"no walkable step from y {y} to y {y + 1}");
        }
    }
}

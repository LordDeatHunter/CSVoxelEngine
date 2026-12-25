using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// A falling tree is fragile: whatever runs into a block breaks loose from the rest, trunk included, no block is lost
/// or doubled by it, and nothing breaks before it has hit something.
/// </summary>
public sealed class FellBreakTests
{
    private const int GroundTop = 10;
    private const float Dt = 1f / 60f;

    public FellBreakTests() => TestContent.EnsureLoaded();

    private static List<TopplingTree.FellBlock> Trunk(int height)
    {
        var log = ContentRegistry.RequireBlock("oak_log").Id;
        return Enumerable.Range(0, height).Select(y => new TopplingTree.FellBlock(new Vector3(4, GroundTop + y, 4), log,
            WoodState.Encode(WoodState.FullCube, y == 0 ? WoodState.ParentRoot : 5, false))).ToList();
    }

    private static TopplingTree Fell(List<TopplingTree.FellBlock> blocks, Func<int, int, int, bool> isSolid) =>
        new(blocks, new Vector3(4.5f, GroundTop, 4.5f), Vector3.UnitX, drops: false, isSolid: isSolid);

    private static void AssertHoldsEveryBlockOnce(TopplingTree tree, int count) =>
        Assert.Equal(Enumerable.Range(0, count), tree.Parts.SelectMany(p => p.Blocks).Order());

    [Fact]
    public void ABareTrunkBreaksIntoSegmentsWhenItLandsAndNotBefore()
    {
        var blocks = Trunk(12);
        var tree = Fell(blocks, (_, y, _) => y < GroundTop);
        var landed = false;
        for (var i = 0; i < 60 * 12 && !tree.IsDone; i++)
        {
            tree.Update(Dt);
            landed |= tree.TryTakeLanding();
            if (!landed) Assert.Single(tree.Parts);
            AssertHoldsEveryBlockOnce(tree, blocks.Count);
        }

        Assert.True(tree.IsDone);
        Assert.True(tree.Parts.Count > 2, $"the trunk landed in {tree.Parts.Count} pieces");
        tree.Dispose();
    }

    [Fact]
    public void ATrunkFallingAcrossAWallBreaksOverIt()
    {
        // A wall across the fall, lower than the tree is tall: the wood past it cannot stay on the wood before it
        var blocks = Trunk(14);
        var tree = Fell(blocks, (x, y, _) => y < GroundTop || (x == 10 && y < GroundTop + 4));
        for (var i = 0; i < 60 * 12 && !tree.IsDone; i++)
            tree.Update(Dt);

        Assert.True(tree.IsDone);
        Assert.True(tree.Parts.Count > 1, "the trunk lies whole across the wall");
        var landed = new List<TopplingTree.FellBlock>();
        tree.GatherLanded(landed);
        Assert.Contains(landed, b => b.Cell.X > 10 && b.Cell.Y <= GroundTop + 1);
        tree.Dispose();
    }

    [Fact]
    public void OnlyTheStruckSegmentComesLooseAndTheWoodBetweenStaysWhole()
    {
        var blocks = Trunk(30);
        var segments = new FellSegments(blocks, new Vector3(4.5f, GroundTop, 4.5f));
        var all = Enumerable.Range(0, blocks.Count).ToList();

        Assert.Single(segments.Split(all, new HashSet<int>()));
        var struck = segments.SegmentOf(15);
        var pieces = segments.Split(all, new HashSet<int> { struck });

        Assert.Equal(3, pieces.Count);
        Assert.Contains(0, pieces[0]);
        Assert.Single(pieces, p => p.All(i => segments.SegmentOf(i) == struck));
        Assert.Equal(all, pieces.SelectMany(p => p).Order());
    }

    // A trunk with a six-block branch leaving it toward +X near its top
    private static List<TopplingTree.FellBlock> BranchedTrunk(int height, int branchAt)
    {
        var blocks = Trunk(height);
        for (var x = 5; x < 11; x++)
            blocks.Add(new TopplingTree.FellBlock(new Vector3(x, GroundTop + branchAt, 4), blocks[0].Id, WoodState.Encode(3, 2, false)));
        return blocks;
    }

    [Fact]
    public void AStruckBranchShattersWholeAndLeavesTheTrunkWhole()
    {
        var blocks = BranchedTrunk(20, 15);
        var segments = new FellSegments(blocks, new Vector3(4.5f, GroundTop, 4.5f));
        Assert.True(segments.IsBranch(25));
        Assert.False(segments.IsBranch(19));

        // Only its tip is hit
        var pieces = segments.Split(Enumerable.Range(0, blocks.Count).ToList(), new HashSet<int> { segments.SegmentOf(25) });

        Assert.Equal(Enumerable.Range(0, 20), pieces[0].Order());
        Assert.True(pieces.Count > 2, "the branch came off in one piece");
    }

    [Fact]
    public void AFallingTreesBranchBreaksBeforeItsTrunkDoes()
    {
        // The branch points the way the tree falls, so it meets the ground first
        var tree = Fell(BranchedTrunk(20, 15), (_, y, _) => y < GroundTop);
        for (var i = 0; i < 60 * 12 && tree.Parts.Count == 1; i++)
            tree.Update(Dt);

        Assert.True(tree.Parts.Count > 2, "the branch came off in one piece");
        Assert.Equal(Enumerable.Range(0, 20), tree.Parts[0].Blocks.Order());
        tree.Dispose();
    }

    [Fact]
    public void EverySpeciesBreaksIntoABoundedNumberOfSegmentsAndAWideTrunkIntoSlices()
    {
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var tree = StampedTree.Stamp(species, 4242, 40, 20, 40);
            var blocks = tree.Wood.Concat(tree.Leaves)
                .Select(c => new TopplingTree.FellBlock(new Vector3(c.Key.Item1, c.Key.Item2, c.Key.Item3), c.Value.Item1, c.Value.Item2))
                .ToList();
            var segments = new FellSegments(blocks, new Vector3(40.5f, 20f, 40.5f));
            Assert.InRange(segments.Count, 1, SimulationConfig.TreeFellMaxSegments);

            var at = Enumerable.Range(0, blocks.Count).ToDictionary(i => blocks[i].Cell);
            for (var i = 0; i < blocks.Count; i++)
            {
                // A shell never parts from the wood it grows on
                if (!BlockType.IsTreeWood(blocks[i].Id) || !WoodState.IsShell(blocks[i].State)
                    || !WoodState.TryParentOffset(blocks[i].State, out var dx, out var dy, out var dz)
                    || !at.TryGetValue(blocks[i].Cell + new Vector3(dx, dy, dz), out var core)) continue;
                Assert.Equal(segments.SegmentOf(core), segments.SegmentOf(i));
            }
        }
    }
}

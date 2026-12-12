using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Threading;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The falling tree's mesh is built on a worker (<see cref="TopplingTree.StartMesh"/>), and the world keeps the standing
/// tree's chunks drawn until <see cref="TopplingTree.IsMeshReady"/>. Rules: the fall is the same whether or not the
/// tree is drawn (a dedicated server builds none, its clients do, and both must land it in the same place), a drawn
/// tree is ready only once its meshes are taken in on the main thread, and a branch snapping off starts a new build
/// that gates readiness again, all parts swapping in together.
/// </summary>
public sealed class FallingTreeMeshTests
{
    private const int Seed = 4242;
    private const int RootX = 40, RootY = 20, RootZ = 40;
    private const float Frame = 1f / 60f;

    public FallingTreeMeshTests() => TestContent.EnsureLoaded();

    /// <summary>The mahogany (a big crown on a tall trunk, the tree whose fell used to hitch) stamped on a stone floor
    /// wide enough for it to land on, cut at its root: the collected blocks, the pivot and the terrain.</summary>
    private static (List<TopplingTree.FellBlock> Blocks, Vector3 Pivot, FellTerrain Terrain) CutMahogany()
    {
        var tree = StampedTree.Stamp(TreeSpeciesRegistry.Require("mahogany"), Seed, RootX, RootY, RootZ);
        var chunks = tree.Chunks;
        var (min, max) = (tree.Min, tree.Max);
        var margin = Math.Max(16, max.Y - RootY + 4);
        tree.LoadAround(margin);
        StampedTree.Fill(chunks, (min.X - margin, RootY - 4, min.Z - margin), (max.X + margin, RootY - 1, max.Z + margin),
            ContentRegistry.RequireBlock("stone").Id);

        var root = tree.CellOf(TreeGraph.Root);
        var (rootId, rootState) = tree.Read(((int)root.X, (int)root.Y, (int)root.Z));
        var collected = TopplingTree.Collect(chunks, root, rootId, rootState);
        var stump = TreeStump.TryFind(rootId, rootState, out _);
        if (stump) collected.RemoveAll(b => b.Cell == root);
        foreach (var block in collected)
            StampedTree.WriteCell(chunks, ((int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z), 0, 0);
        var pivot = new Vector3(root.X + 0.5f, root.Y + (stump ? 1 : 0), root.Z + 0.5f);
        return (collected, pivot, FellTerrain.Of(chunks));
    }

    private static void WaitForMeshes(TopplingTree tree)
    {
        var clock = Stopwatch.StartNew();
        while (!tree.IsMeshReady)
        {
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), "the falling tree's mesh never finished building");
            Thread.Sleep(1);
            tree.PollMeshes();
        }
    }

    [Fact]
    public void AFallIsTheSameWhetherOrNotTheTreeIsDrawn()
    {
        var (blocks, pivot, terrain) = CutMahogany();
        var undrawn = new TopplingTree(blocks, pivot, Vector3.UnitX, drops: false, terrain: terrain);
        var drawn = new TopplingTree(blocks, pivot, Vector3.UnitX, drops: false, terrain: terrain, meshed: true);

        var snapped = false;
        for (var frame = 0; frame < 60 * 12 && !undrawn.IsDone; frame++)
        {
            // Some frames take in finished meshes and some wait on the worker: neither may touch the fall
            if (frame % 7 == 0) WaitForMeshes(drawn);
            drawn.PollMeshes();
            undrawn.Update(Frame);
            drawn.Update(Frame);

            Assert.Equal(undrawn.Parts.Count, drawn.Parts.Count);
            snapped |= drawn.Parts.Count > 1;
            for (var p = 0; p < undrawn.Parts.Count; p++)
            {
                Assert.Equal(undrawn.Parts[p].Blocks, drawn.Parts[p].Blocks);
                Assert.Equal(undrawn.Parts[p].Model, drawn.Parts[p].Model);
            }
        }

        Assert.True(undrawn.IsDone, "the mahogany never came to rest");
        Assert.Equal(undrawn.IsDone, drawn.IsDone);
        var undrawnLanded = new List<TopplingTree.FellBlock>();
        var drawnLanded = new List<TopplingTree.FellBlock>();
        undrawn.GatherLanded(undrawnLanded);
        drawn.GatherLanded(drawnLanded);
        Assert.Equal(undrawnLanded, drawnLanded);
        Assert.True(snapped, "no branch snapped off, so the rebuild path went untested");
        undrawn.Dispose();
        drawn.Dispose();
    }

    [Fact]
    public void ATreeThatIsNeverDrawnIsReadyAtOnce()
    {
        var (blocks, pivot, terrain) = CutMahogany();
        var tree = new TopplingTree(blocks, pivot, Vector3.UnitX, drops: false, terrain: terrain);

        Assert.True(tree.IsMeshReady);
        tree.Dispose();
    }

    [Fact]
    public void ADrawnTreeIsReadyOnlyOnceItsMeshesAreTakenInAndEverySnapGatesItAgain()
    {
        var (blocks, pivot, terrain) = CutMahogany();
        var tree = new TopplingTree(blocks, pivot, Vector3.UnitX, drops: false, terrain: terrain, meshed: true);

        // A finished build is not enough: only the main thread's poll takes it in
        Assert.False(tree.IsMeshReady);
        WaitForMeshes(tree);

        var parts = tree.Parts.Count;
        var gated = false;
        for (var frame = 0; frame < 60 * 12 && !tree.IsDone; frame++)
        {
            tree.Update(Frame);
            if (tree.Parts.Count == parts) continue;

            // A snap rebuilt the parent and added the branch: neither is drawable until both are taken in
            parts = tree.Parts.Count;
            Assert.False(tree.IsMeshReady);
            gated = true;
            WaitForMeshes(tree);
        }

        Assert.True(gated, "no branch snapped off, so readiness was never gated by a rebuild");
        tree.Dispose();
    }
}

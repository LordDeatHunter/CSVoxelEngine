using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>Rules of <see cref="LeafDecayManager"/>.</summary>
public sealed class LeafDecayTests
{
    private const int Seed = 4242;
    private const int RootX = 400_008, RootY = 1, RootZ = -300_008;

    // Hand-built cells sit in the chunk holding the root column, at local x 0 so a cell can sit
    // on that chunk's -X border
    private const int BaseX = RootX & ~Chunk.SizeMask, BaseZ = RootZ;

    public LeafDecayTests() => TestContent.EnsureLoaded();

    private static IEnumerable<TreeSpecies> LeafySpecies => StampedTree.WorldgenSpecies.Where(s => s.HasLeaves);

    /// <summary>Runs exactly <paramref name="ticks"/> whole ticks: one tick's worth of time
    /// starts each, and zero-time frames finish its slices without letting the next one start
    /// (a frame that finishes a tick with time in hand would otherwise begin another).</summary>
    private static void RunTicks(LeafDecayManager m, ChunkManager c, DropManager d, int ticks)
    {
        for (var i = 0; i < ticks; i++)
        {
            var before = m.TickIndex;
            m.Update(SimulationConfig.LeafDecayTickSeconds, c, d);
            while (m.TickInProgress)
                m.Update(0f, c, d);
            Assert.True(m.TickIndex == before + 1, "a tick's worth of time did not run exactly one tick");
        }
    }

    /// <summary>Ticks enough for <paramref name="removals"/> cells under the per-tick budget,
    /// plus the tick that finds them and one of slack.</summary>
    private static int Bound(int removals) => removals / SimulationConfig.LeafDecayMaxRemovalsPerTick + 2;

    /// <summary>The graph rule's live tips among the nodes still standing: childless (among
    /// the remaining nodes), non-feature and no thicker than the species' tip limit.</summary>
    private static List<int> LiveTipsAmong(TreeGraph g, TreeSpecies s, HashSet<int> remaining)
    {
        var hasChild = new HashSet<int>();
        foreach (var j in remaining)
            if (g[j].Parent >= 0 && remaining.Contains(g[j].Parent))
                hasChild.Add(g[j].Parent);

        return remaining
            .Where(i => !g[i].IsFeature && g[i].ThicknessPx <= s.TipMaxPx && !hasChild.Contains(i))
            .ToList();
    }

    private static int ExpectedHydration(TreeGraph g, TreeSpecies s, List<int> tips, (int X, int Y, int Z) cell)
    {
        // The root is never cut away, so the tree's cluster radius still reads from g
        var radius = LeafCluster.ClusterRadius(s, g);
        var best = 0;
        foreach (var t in tips)
            best = Math.Max(best, LeafCluster.HydrationFromTip(s, radius, LeafCluster.IsLeader(g, t), cell.X - g[t].X, cell.Y - g[t].Y, cell.Z - g[t].Z));
        return Math.Min(best, LeafState.MaxHydration);
    }

    /// <summary>The graph skips feature nodes as tips while the world reads any childless wood no thicker than the
    /// species' tip limit as one, so the two rules name the same cells only while every feature node on flat ground
    /// (a prop root; flat ground grows no root walk) is thicker than that limit.</summary>
    private static void AssertNoTipThinFeatures(StampedTree tree)
    {
        for (var i = 0; i < tree.Graph.Count; i++)
            Assert.False(tree.Graph[i].IsFeature && tree.Graph[i].ThicknessPx <= tree.Species.TipMaxPx,
                $"{tree.Species.Name}: feature node {i} is tip-thin; the graph rule no longer matches the world rule");
    }

    /// <summary>Stamps the species and loads empty chunks over its cells grown by twice the
    /// schedule reach, so no decision the facts expect is frozen by an unloaded scan box.</summary>
    private static StampedTree StampLoaded(TreeSpecies species, LeafDecayManager manager)
    {
        var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
        tree.LoadAround(2 * manager.ScheduleReach);
        return tree;
    }

    private static bool IsAir(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && id == 0;

    /// <summary>A leaf between two thin tips over full-cube roots, all in one chunk: the offset
    /// (±1, 0, 0) from either tip lies inside both the blob and the cone cluster.</summary>
    private static (ChunkManager Chunks, (int X, int Y, int Z) Leaf, (int X, int Y, int Z) TipA, (int X, int Y, int Z) TipB)
        TwoTips(TreeSpecies s, byte leafState)
    {
        var chunks = new ChunkManager(null!);
        var leaf = (BaseX + 8, 8, BaseZ);
        var tipA = (BaseX + 7, 8, BaseZ);
        var tipB = (BaseX + 9, 8, BaseZ);
        var tipState = WoodState.Encode(0, TreeDirections.Down, false);
        var rootState = WoodState.Encode(WoodState.FullCube, WoodState.ParentRoot, false);

        StampedTree.WriteCell(chunks, leaf, s.LeavesId, leafState);
        foreach (var tip in new[] { tipA, tipB })
        {
            StampedTree.WriteCell(chunks, tip, s.WoodId, tipState);
            StampedTree.WriteCell(chunks, (tip.Item1, tip.Item2 - 1, tip.Item3), s.WoodId, rootState);
        }

        return (chunks, leaf, tipA, tipB);
    }

    [Fact]
    public void AnIntactCanopyKeepsEveryLeafAndThenSchedulesNothing()
    {
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var manager = new LeafDecayManager();
            var drops = new DropManager();
            var tree = StampLoaded(species, manager);
            AssertNoTipThinFeatures(tree);

            var (min, max) = StampedTree.Bounds(tree.Wood.Keys.Concat(tree.Leaves.Keys));
            manager.ScheduleBox(min, max);

            var guard = manager.TickIndex + 32;
            while (manager.PendingCells > 0)
            {
                Assert.True(manager.TickIndex < guard, $"{species.Name}: an intact tree never settled");
                RunTicks(manager, tree.Chunks, drops, 1);
            }

            void AssertIntact(string when)
            {
                foreach (var (cell, expected) in tree.Wood.Concat(tree.Leaves))
                    Assert.True(expected == tree.Read(cell),
                        $"{species.Name}: {cell} changed {when}: stamped {expected}, now {tree.Read(cell)}");
                Assert.True(drops.Drops.Count == 0, $"{species.Name}: an intact tree dropped loot {when}");
            }

            AssertIntact("after its canopy was re-derived");

            RunTicks(manager, tree.Chunks, drops, 1);
            Assert.True(manager.PendingCells == 0, $"{species.Name}: a settled canopy scheduled more work");
            AssertIntact("on a settled tick");
        }
    }

    [Fact]
    public void CuttingAwayATipsBranchDecaysItsLeavesOverSeveralTicks()
    {
        var checkedAny = false;
        var decayedAny = false;
        foreach (var species in LeafySpecies)
        {
            var manager = new LeafDecayManager();
            var drops = new DropManager();
            var tree = StampLoaded(species, manager);
            AssertNoTipThinFeatures(tree);

            var limb = StampedTree.PickLimb(tree.Graph);
            if (limb < 0)
                continue;
            checkedAny = true;

            var subtree = StampedTree.SubtreeOf(tree.Graph, limb);
            var subtreeCells = subtree.Select(i => (tree.Graph[i].X, tree.Graph[i].Y, tree.Graph[i].Z)).ToList();
            foreach (var cell in subtreeCells)
                tree.Write(cell, 0, 0);

            var remaining = Enumerable.Range(0, tree.Graph.Count).Where(i => !subtree.Contains(i)).ToHashSet();
            var tips = LiveTipsAmong(tree.Graph, species, remaining);
            var expected = tree.Leaves.Keys.ToDictionary(c => c, c => ExpectedHydration(tree.Graph, species, tips, c));
            var doomed = expected.Where(e => e.Value == 0).Select(e => e.Key).ToList();

            var (min, max) = StampedTree.Bounds(subtreeCells);
            manager.ScheduleBox(min, max);

            if (doomed.Count > SimulationConfig.LeafDecayMaxRemovalsPerTick)
            {
                RunTicks(manager, tree.Chunks, drops, 1);
                Assert.True(doomed.Any(c => !IsAir(tree.Chunks, c)),
                    $"{species.Name}: {doomed.Count} leaves decayed in a single tick, past the per-tick budget");
            }

            RunTicks(manager, tree.Chunks, drops, Bound(doomed.Count));

            foreach (var (cell, hydration) in expected)
            {
                var (id, state) = tree.Read(cell);
                if (hydration == 0)
                {
                    Assert.True(id == 0, $"{species.Name}: the leaf at {cell} lost its tip but still stands");
                    continue;
                }

                Assert.True(species.IsOwnLeaf(id), $"{species.Name}: the leaf at {cell} still held by a tip is gone");
                Assert.False(LeafState.IsPersistent(state), $"{species.Name}: the leaf at {cell} turned persistent");
                Assert.True(LeafState.Hydration(state) == hydration,
                    $"{species.Name}: the leaf at {cell} holds hydration {LeafState.Hydration(state)}, its tips give {hydration}");
            }

            foreach (var i in remaining)
            {
                var cell = (tree.Graph[i].X, tree.Graph[i].Y, tree.Graph[i].Z);
                Assert.True(tree.Wood[cell] == tree.Read(cell), $"{species.Name}: connected wood at {cell} changed");
            }

            decayedAny |= doomed.Count > 0;
        }

        Assert.True(checkedAny, "no leafy worldgen species grew a limb with children");
        Assert.True(decayedAny, "no limb cut left a single leaf without a tip");
    }

    [Fact]
    public void PersistentLeavesNeverDecay()
    {
        foreach (var species in LeafySpecies)
        {
            var persistent = LeafState.Encode(0, true);

            // Alone, with no wood anywhere
            var manager = new LeafDecayManager();
            var drops = new DropManager();
            var chunks = new ChunkManager(null!);
            var cell = (BaseX + 8, 8, BaseZ);
            StampedTree.WriteCell(chunks, cell, species.LeavesId, persistent);
            manager.ScheduleAround(cell.Item1, cell.Item2, cell.Item3);
            RunTicks(manager, chunks, drops, Bound(1) + 2);

            Assert.True(chunks.TryGetCell(cell.Item1, cell.Item2, cell.Item3, out var id, out var state));
            Assert.True(id == species.LeavesId && state == persistent,
                $"{species.Name}: a lone persistent leaf became ({id}, {state})");
            Assert.True(drops.Drops.Count == 0, $"{species.Name}: a persistent leaf dropped loot");

            // Beside a live tip, whose hydration it would otherwise take: never rewritten
            var held = TwoTips(species, persistent);
            manager.ScheduleAround(held.Leaf.Item1, held.Leaf.Item2, held.Leaf.Item3);
            RunTicks(manager, held.Chunks, drops, Bound(1) + 2);

            Assert.True(held.Chunks.TryGetCell(held.Leaf.Item1, held.Leaf.Item2, held.Leaf.Item3, out id, out state));
            Assert.True(id == species.LeavesId && state == persistent,
                $"{species.Name}: a persistent leaf beside a tip was rewritten to ({id}, {state})");
        }
    }

    [Fact]
    public void AnUnloadedNeighborFreezesTheCell()
    {
        var cell = (X: BaseX, Y: 8, Z: BaseZ);
        var cx = cell.X >> Chunk.SizeShift;
        var cz = cell.Z >> Chunk.SizeShift;

        void AssertFreezesThenGoes(string what, ushort id, byte state)
        {
            var manager = new LeafDecayManager();
            var drops = new DropManager();
            var chunks = new ChunkManager(null!);
            StampedTree.WriteCell(chunks, cell, id, state);

            manager.ScheduleAround(cell.X, cell.Y, cell.Z);
            RunTicks(manager, chunks, drops, Bound(1) + 2);

            Assert.True(chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var now, out var nowState));
            Assert.True(now == id && nowState == state, $"{what} beside an unloaded chunk became ({now}, {nowState})");
            Assert.True(drops.Drops.Count == 0, $"{what} beside an unloaded chunk dropped loot");
            Assert.True(manager.PendingCells == 0, $"{what} beside an unloaded chunk kept rescheduling itself");

            StampedTree.EnsureChunk(chunks, cx - 1, 0, cz);
            manager.ScheduleAround(cell.X, cell.Y, cell.Z);
            RunTicks(manager, chunks, drops, Bound(1));

            Assert.True(IsAir(chunks, cell), $"{what} still stands once its neighborhood loaded");
        }

        foreach (var species in LeafySpecies)
            AssertFreezesThenGoes($"{species.Name}: a tipless leaf", species.LeavesId, LeafState.Encode(0, false));

        // Parent across the -X border, in the absent chunk
        foreach (var species in StampedTree.WorldgenSpecies)
            AssertFreezesThenGoes($"{species.Name}: thin wood", species.WoodId, WoodState.Encode(0, 2, false));
    }

    /// <summary>Stamps the species loaded wide enough for every scan box and support search, with
    /// real ground (rock) in every free cell one below the root across the tree's footprint, so
    /// a wide trunk's root-level shells stand on ground exactly as they would in the world.</summary>
    private static StampedTree StampGrounded(TreeSpecies species, LeafDecayManager manager)
    {
        var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
        tree.LoadAround(Math.Max(2 * manager.ScheduleReach, TreeRasterizer.MaxShellRadius + 2));
        var (min, max) = (tree.Min, tree.Max);
        for (var x = min.X - 1; x <= max.X + 1; x++)
        for (var z = min.Z - 1; z <= max.Z + 1; z++)
        {
            var cell = (x, RootY - 1, z);
            if (!tree.Wood.ContainsKey(cell) && !tree.Leaves.ContainsKey(cell))
                tree.Write(cell, TerrainGenerator.RockBlock, 0);
        }

        return tree;
    }

    /// <summary>
    /// The cells of the lowest shell-ringed trunk slice above the root (whose slices below and
    /// above are ringed too) in cut order, with one on-axis shell standing in all three slices
    /// last: cutting all but that last cell leaves the slice partly standing, cutting all of
    /// them severs it whole.
    /// </summary>
    private static List<(int X, int Y, int Z)> SliceCuts(StampedTree tree)
    {
        var chain = new List<int>();
        TreeRasterizer.TrunkChain(tree.Graph, tree.Species, chain);
        for (var i = 1; i + 1 < chain.Count; i++)
        {
            var core = tree.Graph[chain[i]];
            if (TreeRasterizer.BlockRadius(core.ThicknessPx) < 1
                || TreeRasterizer.BlockRadius(tree.Graph[chain[i + 1]].ThicknessPx) < 1)
                continue;

            for (var dir = 0; dir < TreeDirections.Count; dir++)
            {
                if (TreeDirections.IsVertical(dir))
                    continue;
                var (ox, oz) = (core.X + TreeDirections.Dx[dir], core.Z + TreeDirections.Dz[dir]);
                var column = Enumerable.Range(core.Y - 1, 3).Select(y => (ox, y, oz)).ToList();
                if (!column.All(c => tree.Wood.TryGetValue(c, out var w) && WoodState.IsShell(w.State)))
                    continue;

                var kept = column[1];
                return tree.Wood.Keys.Where(k => k.Y == core.Y && k != kept)
                    .OrderBy(k => k.X).ThenBy(k => k.Z).Append(kept).ToList();
            }
        }

        throw new InvalidOperationException($"{tree.Species.Name} has no shell-ringed slice above its root");
    }

    /// <summary>The wood a sequence of fells drops besides the cut cells themselves: each cut is
    /// felled through <see cref="TopplingTree.Collect"/> and everything it took is cleared, as
    /// <c>BlockEditor.FellWood</c> would, before the next cut.</summary>
    private static HashSet<(int X, int Y, int Z)> FelledBy(StampedTree tree, List<(int X, int Y, int Z)> cuts)
    {
        var felled = new HashSet<(int X, int Y, int Z)>();
        foreach (var cut in cuts)
        {
            var (id, state) = tree.Read(cut);
            if (!BlockType.IsTreeWood(id))
                continue;

            foreach (var block in TopplingTree.Collect(tree.Chunks, new Vector3(cut.X, cut.Y, cut.Z), id, state))
            {
                if (!BlockType.IsTreeWood(block.Id))
                    continue;
                var cell = ((int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z);
                felled.Add(cell);
                tree.Write(cell, 0, 0);
            }
        }

        felled.ExceptWith(cuts);
        return felled;
    }

    /// <summary>Runs ticks until nothing is scheduled any more, failing past a bound that covers
    /// one crumbled layer per tick plus every removal under the per-tick budget.</summary>
    private static void RunUntilSettled(LeafDecayManager m, StampedTree tree, DropManager d, string what)
    {
        var guard = m.TickIndex + tree.Wood.Count + Bound(tree.Wood.Count + tree.Leaves.Count);
        while (m.PendingCells > 0)
        {
            Assert.True(m.TickIndex < guard, $"{what}: the decay never settled");
            RunTicks(m, tree.Chunks, d, 1);
        }
    }

    [Fact]
    public void OrphanCrumbleAgreesWithFelling()
    {
        var cases = new List<(string What, TreeSpecies Species, Func<StampedTree, List<(int X, int Y, int Z)>> Cuts, bool ExpectFall)>();

        var thin = StampedTree.WorldgenSpecies.First(s => StampedTree.PickLimb(
            TreeGrower.GrowToMaturity(s, RootX, RootY, RootZ, new VirtualTreeSpace((_, _) => RootY - 1), Seed)) >= 0);
        cases.Add(($"{thin.Name} limb", thin, t =>
        {
            var limb = StampedTree.PickLimb(t.Graph);
            return [(t.Graph[limb].X, t.Graph[limb].Y, t.Graph[limb].Z)];
        }, true));

        foreach (var wide in WideTreeSpecies.AllShapes)
        {
            cases.Add(($"{wide.Name} whole slice", wide, SliceCuts, true));
            cases.Add(($"{wide.Name} partial slice", wide, t => SliceCuts(t).SkipLast(1).ToList(), false));
        }

        foreach (var (what, species, cutsOf, expectFall) in cases)
        {
            var manager = new LeafDecayManager();
            var drops = new DropManager();

            var felledCopy = StampGrounded(species, manager);
            var expected = FelledBy(felledCopy, cutsOf(felledCopy));
            Assert.True(expectFall == expected.Count > 0,
                $"{what}: the fells dropped {expected.Count} wood cells besides the cuts");

            var tree = StampGrounded(species, manager);
            var cuts = cutsOf(tree);
            foreach (var cut in cuts)
                tree.Write(cut, 0, 0);
            var (min, max) = StampedTree.Bounds(tree.Wood.Keys.Concat(tree.Leaves.Keys));
            manager.ScheduleBox(min, max);
            RunUntilSettled(manager, tree, drops, what);

            var crumbled = tree.Wood.Keys.Where(c => !cuts.Contains(c) && tree.Read(c) != tree.Wood[c]).ToHashSet();
            Assert.True(expected.SetEquals(crumbled),
                $"{what}: the decay crumbled {crumbled.Count} wood cells, felling the same cuts drops {expected.Count}"
                + $" ({crumbled.Except(expected).Count()} extra, {expected.Except(crumbled).Count()} missing)");
            foreach (var cell in crumbled)
                Assert.True(IsAir(tree.Chunks, cell), $"{what}: crumbled wood at {cell} was rewritten, not removed");
        }
    }
}

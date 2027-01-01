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

/// <summary>Rules of graph felling (<see cref="TopplingTree.Collect"/>).</summary>
public sealed class TreeFellingTests
{
    private const int Seed = 4242;
    private const int RootX = 8, RootY = 1, RootZ = 8;

    public TreeFellingTests() => TestContent.EnsureLoaded();

    private static (int X, int Y, int Z) Key(Vector3 cell) => ((int)cell.X, (int)cell.Y, (int)cell.Z);

    /// <summary>A free cell face-adjacent to some wood cell of the tree, off the leaves.</summary>
    private static (int X, int Y, int Z) FreeCellBesideWood(StampedTree tree)
    {
        foreach (var (x, y, z) in tree.Wood.Keys.OrderBy(k => k.Y).ThenBy(k => k.X).ThenBy(k => k.Z))
            for (var dir = 0; dir < TreeDirections.Count; dir++)
            {
                var cell = (x + TreeDirections.Dx[dir], y + TreeDirections.Dy[dir], z + TreeDirections.Dz[dir]);
                if (cell.Item2 >= RootY && !tree.Wood.ContainsKey(cell) && !tree.Leaves.ContainsKey(cell))
                    return cell;
            }

        throw new InvalidOperationException($"{tree.Species.Name} has no free cell beside its wood");
    }

    private static List<TopplingTree.FellBlock> CollectAt(StampedTree tree, Vector3 cell)
    {
        var (id, state) = tree.Read(Key(cell));
        return TopplingTree.Collect(tree.Chunks, cell, id, state);
    }

    [Fact]
    public void CuttingTheRootTakesEveryWoodCell()
    {
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
            var detached = FreeCellBesideWood(tree);
            tree.Write(detached, species.WoodId, WoodState.Detached);

            var collected = CollectAt(tree, tree.CellOf(TreeGraph.Root));
            var wood = collected.Where(b => b.Id == species.WoodId).Select(b => Key(b.Cell)).ToHashSet();

            Assert.True(tree.Wood.Keys.ToHashSet().SetEquals(wood),
                $"{species.Name}: cutting the root collected {wood.Count} wood cells of {tree.Wood.Count}");
            Assert.DoesNotContain(detached, wood);
            foreach (var block in collected.Where(b => b.Id == species.WoodId))
                Assert.Equal(tree.Wood[Key(block.Cell)].State, block.State);
        }
    }

    [Fact]
    public void CuttingALimbTakesOnlyItsSubtree()
    {
        var checkedAny = false;
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
            var limb = StampedTree.PickLimb(tree.Graph);
            if (limb < 0)
                continue;
            checkedAny = true;

            var expected = StampedTree.SubtreeOf(tree.Graph, limb)
                .Select(i => Key(tree.CellOf(i)))
                .ToHashSet();
            Assert.True(expected.Count < tree.Wood.Count, $"{species.Name}: the picked limb is the whole tree");

            var collected = CollectAt(tree, tree.CellOf(limb));
            var wood = collected.Where(b => b.Id == species.WoodId).Select(b => Key(b.Cell)).ToHashSet();
            Assert.True(expected.SetEquals(wood),
                $"{species.Name}: cutting node {limb} collected {wood.Count} wood cells, its subtree holds {expected.Count}");

            // Collect only reads: every wood cell of the tree still stands as it grew
            foreach (var (cell, (id, state)) in tree.Wood)
                Assert.Equal((id, state), tree.Read(cell));
        }

        Assert.True(checkedAny, "no worldgen species grew a limb with children");
    }

    private static StampedTree StampWideGrounded(TreeSpecies species)
    {
        var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
        tree.LoadAround(TreeRasterizer.MaxShellRadius + 2);
        var (min, max) = (tree.Min, tree.Max);
        for (var x = min.X - 1; x <= max.X + 1; x++)
        for (var z = min.Z - 1; z <= max.Z + 1; z++)
        {
            var cell = (x, RootY - 1, z);
            if (!tree.Wood.ContainsKey(cell) && !tree.Leaves.ContainsKey(cell))
                tree.Write(cell, TerrainGenerator.RockBlock, 0);
        }

        Assert.Contains(tree.Wood.Values, w => WoodState.IsShell(w.State));
        return tree;
    }

    /// <summary>
    /// Mines one wood cell the way <c>BlockEditor.FellWood</c> does: the severed part (the cut cell
    /// included) is cleared, except a trunk root, which turns into the wood's stump. Returns the
    /// cells that fell, the cut cell among them unless it became the stump.
    /// </summary>
    private static List<TopplingTree.FellBlock> MineWood(StampedTree tree, (int X, int Y, int Z) cell)
    {
        var at = new Vector3(cell.X, cell.Y, cell.Z);
        var (id, state) = tree.Read(cell);
        var collected = TopplingTree.Collect(tree.Chunks, at, id, state);
        var stump = TreeStump.TryFind(id, state, out var stumpId);
        if (stump) collected.RemoveAll(b => b.Cell == at);
        foreach (var block in collected)
            tree.Write(Key(block.Cell), 0, 0);
        if (stump) tree.Write(cell, stumpId, 0);
        return collected;
    }

    [Fact]
    public void AWideTrunkCutThroughAtItsBaseFallsWholeLeavingItsStumpAndNoLeaf()
    {
        var wide = StampedTree.WorldgenSpecies.Where(s => TreeRasterizer.BlockRadius(s.MaxPx) >= 1).ToList();
        Assert.NotEmpty(wide);
        foreach (var species in wide)
        {
            var tree = StampWideGrounded(species);
            var root = Key(tree.CellOf(TreeGraph.Root));
            Assert.True(TreeStump.TryFind(species.WoodId, tree.Wood[root].State, out var stumpId),
                $"{species.Name}: a natural root leaves no stump");

            // The ring around the root core comes off cell by cell; a cut may take the rest of a buttress
            // fin with it, but nothing above the base falls while the core stands
            foreach (var cell in tree.Wood.Keys.Where(c => c.Y == RootY && c != root))
            {
                if (tree.Read(cell).Id != species.WoodId) continue;
                var lifted = MineWood(tree, cell).Count(b => b.Cell.Y > RootY);
                Assert.True(lifted == 0, $"{species.Name}: cutting {cell} of the base felled {lifted} blocks above it");
            }

            // The last cut, the root core, drops everything above at once and stays as the stump
            var fell = MineWood(tree, root).Where(b => BlockType.IsTreeWood(b.Id)).Select(b => Key(b.Cell)).ToHashSet();
            Assert.True(tree.Wood.Keys.Where(c => c.Y > RootY).ToHashSet().SetEquals(fell),
                $"{species.Name}: the root's cut felled {fell.Count} wood cells of the trunk above it");
            Assert.Equal((stumpId, (byte)0), tree.Read(root));

            // Whatever canopy did not fall with the wood decays away (BlockEditor.FellWood schedules the fell's box)
            var fallen = fell.Select(c => new Vector3(c.X, c.Y, c.Z)).ToList();
            var decay = new LeafDecayManager();
            decay.ScheduleBox(fallen.Aggregate(Vector3.Min), fallen.Aggregate(Vector3.Max));
            var drops = new DropManager();
            for (var tick = 0; decay.PendingCells > 0; tick++)
            {
                Assert.True(tick < 64, $"{species.Name}: the felled tree's canopy never settled");
                decay.Update(SimulationConfig.LeafDecayTickSeconds, tree.Chunks, drops);
            }
            foreach (var leaf in tree.Leaves.Keys)
                Assert.False(species.IsOwnLeaf(tree.Read(leaf).Id), $"{species.Name}: the leaf at {leaf} outlived its felled tree");
        }
    }

    [Fact]
    public void NoChoppingOrderLeavesWideWoodFloating()
    {
        // Every worldgen species with a wide trunk, mined cell by cell in random orders: whatever
        // the order (a core before its shells, a slice from the outside in, the crown first), each
        // cut either fells a part or leaves every standing wood cell with a path to an anchor
        var wide = StampedTree.WorldgenSpecies.Where(s => TreeRasterizer.BlockRadius(s.MaxPx) >= 1).ToList();
        Assert.NotEmpty(wide);
        foreach (var species in wide)
        for (var order = 0; order < 3; order++)
        {
            var tree = StampWideGrounded(species);
            var random = new Random(order);
            var support = new TreeSupport(SimulationConfig.TreeFellWoodCap);
            var standing = tree.Wood.Keys.ToHashSet();
            while (standing.Count > 0)
            {
                var cut = standing.ElementAt(random.Next(standing.Count));
                foreach (var block in MineWood(tree, cut))
                    standing.Remove(Key(block.Cell));
                standing.Remove(cut);

                var anchored = new HashSet<long>();
                foreach (var (x, y, z) in standing)
                {
                    var result = support.Search(tree.Chunks.TryGetCell, x, y, z,
                        hasExcluded: false, 0, 0, 0, unloadedIsUnknown: true, knownSupported: anchored);
                    Assert.True(result == TreeSupportResult.Supported,
                        $"{species.Name} (order {order}): cutting {cut} left {(x, y, z)} standing without an anchor");
                    foreach (var visited in support.VisitedKeys) anchored.Add(visited);
                }
            }
        }
    }
}

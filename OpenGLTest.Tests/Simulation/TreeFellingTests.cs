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

/// <summary>
/// Rules of graph felling (<see cref="TopplingTree.Collect"/>): what falls is the wood that loses
/// every path to an anchor (<see cref="TreeSupport"/>), so on a thin tree cutting the root takes
/// every wood cell, cutting a limb takes exactly that limb, detached wood is never pulled along
/// and drops alone, and the canopy that comes with the wood hugs it; a wide trunk falls only once
/// a whole slice is cut, and only real ground anchors its shells. Every worldgen species is grown on a flat
/// <see cref="VirtualTreeSpace"/> and stamped into a headless <see cref="ChunkManager"/>, so the
/// facts read the same wood and leaf state bytes worldgen writes.
/// </summary>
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

    [Fact]
    public void CollectedLeavesHugTheFallingWood()
    {
        var sawLeaves = false;
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
            var cuts = new List<int> { TreeGraph.Root };
            var limb = StampedTree.PickLimb(tree.Graph);
            if (limb >= 0)
                cuts.Add(limb);

            foreach (var cut in cuts)
            {
                var collected = CollectAt(tree, tree.CellOf(cut));
                var wood = collected.Where(b => BlockType.IsTreeWood(b.Id)).Select(b => Key(b.Cell)).ToList();
                Assert.All(wood, cell => Assert.True(tree.Wood.ContainsKey(cell),
                    $"{species.Name}: collected wood at {cell} is not part of the tree"));

                foreach (var block in collected.Where(b => !BlockType.IsTreeWood(b.Id)))
                {
                    Assert.True(TreeGenerator.IsLeaf(block.Id), $"{species.Name}: collected a non-leaf {block.Id}");
                    var (lx, ly, lz) = Key(block.Cell);
                    Assert.Contains(wood, w =>
                        Math.Max(Math.Abs(w.X - lx), Math.Max(Math.Abs(w.Y - ly), Math.Abs(w.Z - lz))) <= 2);
                    Assert.Equal(tree.Leaves[(lx, ly, lz)].State, block.State);
                    sawLeaves = true;
                }
            }
        }

        Assert.True(sawLeaves, "no fell collected a single leaf");
    }

    [Fact]
    public void DetachedWoodDropsAlone()
    {
        foreach (var species in StampedTree.WorldgenSpecies)
        {
            var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
            var detached = FreeCellBesideWood(tree);
            tree.Write(detached, species.WoodId, WoodState.Detached);

            // A tree-wood neighbor whose parent pointer lands on the detached cell still does
            // not make it a tree: the detached cell never fells anything
            var (dxn, dyn, dzn) = detached;
            var pointer = (dxn, dyn + 1, dzn);
            if (!tree.Wood.ContainsKey(pointer) && !tree.Leaves.ContainsKey(pointer))
                tree.Write(pointer, species.WoodId, WoodState.Encode(4, TreeDirections.Down, false));

            var cell = new Vector3(dxn, dyn, dzn);
            var collected = TopplingTree.Collect(tree.Chunks, cell, species.WoodId, WoodState.Detached);
            Assert.Equal(new[] { new TopplingTree.FellBlock(cell, species.WoodId, WoodState.Detached) }, collected);
        }
    }

    [Fact]
    public void EveryCellOfAFelledCrownIsMeshedWhereverItLies()
    {
        // A crown wider than a chunk, with its cells split over several chunks around the pivot:
        // the trunk-column cell, a cell half a chunk out and an outlier a chunk out the other way
        // must all be meshed, positioned relative to the pivot
        var leaves = ContentRegistry.RequireBlock("oak_leaves");
        var state = LeafState.Encode(1, false);
        var pivot = new Vector3(100.5f, 40, 100.5f);
        var near = new Vector3(100 + Chunk.Size / 2 - 2, 41, 100);
        var outlier = new Vector3(100 - Chunk.Size + 2, 41, 100);
        List<TopplingTree.FellBlock> blocks =
        [
            new(new Vector3(100, 40, 100), leaves.Id, state),
            new(near, leaves.Id, state),
            new(outlier, leaves.Id, state),
        ];

        var meshes = TopplingTree.BuildMeshData(blocks, pivot);
        var positions = meshes.SelectMany(mesh => mesh.Vertices.Concat(mesh.TranslucentVertices))
            .Select(v => v.Position + pivot).ToList();

        bool Meshed(Vector3 cell) => positions.Any(p =>
            p.X >= cell.X - 1e-4f && p.X <= cell.X + 1 + 1e-4f &&
            p.Y >= cell.Y - 1e-4f && p.Y <= cell.Y + 1 + 1e-4f &&
            p.Z >= cell.Z - 1e-4f && p.Z <= cell.Z + 1 + 1e-4f);

        Assert.True(Meshed(blocks[0].Cell), "the trunk-column cell is missing from the felled mesh");
        Assert.True(Meshed(near), "a cell half a chunk from the pivot is missing from the felled mesh");
        Assert.True(Meshed(outlier), "a cell a chunk out on the other side is missing from the felled mesh");
    }

    /// <summary>A wide-trunk species stamped and loaded with real ground (rock) filled into every
    /// free cell one below the root across the tree's footprint, so its root-level shells stand
    /// on ground exactly as they would in the world.</summary>
    private static StampedTree StampWideGrounded(TrunkShape shape) => StampWideGrounded(WideTreeSpecies.Default(shape));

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
    /// Picks the lowest trunk slice above the root that is ringed by shells, with the slices
    /// below and above it ringed too, and an on-axis shell offset standing in all three, then
    /// cuts every other wood cell of the slice one at a time (each must fell nothing but
    /// itself) and clears it. Returns the slice height and the one cell left standing in it.
    /// </summary>
    private static (int SliceY, (int X, int Y, int Z) Kept) CutSliceButOneShell(StampedTree tree)
    {
        var chain = new List<int>();
        TreeRasterizer.TrunkChain(tree.Graph, chain);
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
                var slice = tree.Wood.Keys.Where(k => k.Y == core.Y && k != kept)
                    .OrderBy(k => k.X).ThenBy(k => k.Z).ToList();
                Assert.Contains((core.X, core.Y, core.Z), slice);
                foreach (var cell in slice)
                {
                    var collected = CollectAt(tree, new Vector3(cell.X, cell.Y, cell.Z));
                    Assert.True(collected.Count == 1,
                        $"{tree.Species.Name}: cutting {cell} of a slice still holding {kept} felled {collected.Count} blocks");
                    tree.Write(cell, 0, 0);
                }

                return (core.Y, kept);
            }
        }

        throw new InvalidOperationException($"{tree.Species.Name} has no shell-ringed slice above its root");
    }

    [Fact]
    public void CuttingPartOfAWideSliceFellsNothing()
    {
        foreach (var shape in Enum.GetValues<TrunkShape>())
        {
            var tree = StampWideGrounded(shape);
            var (sliceY, kept) = CutSliceButOneShell(tree);

            // Everything above the slice still stands where it grew
            foreach (var (cell, wood) in tree.Wood.Where(kv => kv.Key.Y > sliceY))
                Assert.Equal(wood, tree.Read(cell));
            Assert.Equal(tree.Wood[kept], tree.Read(kept));
        }
    }

    [Fact]
    public void CuttingAWholeSliceFellsEverythingAbove()
    {
        foreach (var shape in Enum.GetValues<TrunkShape>())
        {
            var tree = StampWideGrounded(shape);
            var (sliceY, kept) = CutSliceButOneShell(tree);

            var collected = CollectAt(tree, new Vector3(kept.X, kept.Y, kept.Z));
            var wood = collected.Where(b => BlockType.IsTreeWood(b.Id)).Select(b => Key(b.Cell)).ToHashSet();
            var expected = tree.Wood.Keys.Where(k => k.Y > sliceY).Append(kept).ToHashSet();

            Assert.True(expected.SetEquals(wood),
                $"{tree.Species.Name}: the last cut of slice {sliceY} felled {wood.Count} wood cells, {expected.Count} stood on it");
            foreach (var block in collected.Where(b => BlockType.IsTreeWood(b.Id)))
                Assert.Equal(tree.Wood[Key(block.Cell)].State, block.State);
        }
    }

    [Fact]
    public void CuttingTheRootCoreOfAWideTrunkLeavesItStanding()
    {
        foreach (var shape in Enum.GetValues<TrunkShape>())
        {
            var tree = StampWideGrounded(shape);
            Assert.True(TreeRasterizer.BlockRadius(tree.Graph[TreeGraph.Root].ThicknessPx) >= 1,
                $"{tree.Species.Name}: the root core grew no shells");

            var collected = CollectAt(tree, tree.CellOf(TreeGraph.Root));
            var lifted = collected.Where(b => BlockType.IsTreeWood(b.Id) && b.Cell.Y > RootY).ToList();
            Assert.True(lifted.Count == 0,
                $"{tree.Species.Name}: cutting the root core felled {lifted.Count} wood cells above it");
        }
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

    [Fact]
    public void OnlyRealGroundAnchorsAShell()
    {
        var oak = WideTreeSpecies.LeafyBase;
        var otherWood = TreeSpeciesRegistry.All.First(s => s.WoodId != oak.WoodId).WoodId;
        // A lone ring stack whose parent (the core) is gone: only what it stands on can hold it
        var shell = WoodState.Encode(WoodState.FullCube, 2, true);
        (ushort Id, byte State, TreeSupportResult Expected)[] grounds =
        [
            (oak.LeavesId, LeafState.Encode(1, false), TreeSupportResult.Unsupported),
            (otherWood, WoodState.Encode(WoodState.FullCube, WoodState.ParentRoot, false), TreeSupportResult.Unsupported),
            (oak.WoodId, WoodState.Encode(WoodState.FullCube, WoodState.ParentRoot, false), TreeSupportResult.Unsupported),
            (TerrainGenerator.RockBlock, 0, TreeSupportResult.Supported),
        ];

        foreach (var (groundId, groundState, expected) in grounds)
        {
            var chunks = new ChunkManager(null!);
            var stack = Enumerable.Range(10, 3).Select(y => (8, y, 8)).ToList();
            StampedTree.LoadAround(chunks, stack, 2);
            foreach (var cell in stack)
                StampedTree.WriteCell(chunks, cell, oak.WoodId, shell);
            StampedTree.WriteCell(chunks, (8, 9, 8), groundId, groundState);

            var support = new TreeSupport(SimulationConfig.TreeFellWoodCap);
            var result = support.Search(chunks.TryGetCell, 8, 12, 8,
                hasExcluded: false, 0, 0, 0, unloadedIsUnknown: true);
            Assert.True(expected == result, $"a shell stack on block {groundId} searched {result}, expected {expected}");
            if (result == TreeSupportResult.Unsupported)
                Assert.Equal(stack.ToHashSet(), support.Component.Select(c => (c.X, c.Y, c.Z)).ToHashSet());
        }
    }
}

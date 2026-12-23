using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen.Trees;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// A tree felled at its stump falls downwind even through neighboring foliage and thin branches.
/// Full-thickness neighbors can physically brace the stem, but their contacts must never launch
/// a falling piece. The synthetic forest uses the live-world <see cref="FellTerrain.Of"/> rules.
/// </summary>
public sealed class ForestFellTests(ITestOutputHelper output)
{
    private const int Seed = 4242;
    private const int RootX = 40, RootY = 20, RootZ = 40;
    // How far a falling piece's center may rise above where it started: a pinned trunk tipping over
    // its stump lifts its center a hair, and a loose piece may vault a little off the end that lands
    // first, but nothing climbs a whole block (a launch went up by many)
    private const float RiseTolerance = 1f;
    // The top of the stem must travel at least this share of its height toward the fall
    private const float ForwardShare = 1f / 3f;

    private static readonly (int X, int Z)[] Neighbors =
        [(-6, 0), (6, 0), (0, -6), (0, 6), (-5, -5), (5, -5), (-5, 5), (5, 5), (4, 1), (-1, 4)];

    private static (StampedTree Tree, ChunkManager Chunks) Forest(TreeSpecies species, bool crowded, bool fullTrunks)
    {
        var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
        var chunks = tree.Chunks;
        foreach (var (dx, dz) in crowded ? Neighbors : [])
        {
            // The canopy case adds only the material a falling tree should pass through.
            // Wood never replaces the felled tree's wood; leaves only fill air.
            foreach (var ((x, y, z), (id, state)) in tree.Wood)
            {
                if (!fullTrunks && WoodState.IsFullCube(state)) continue;
                var cell = (x + dx, y, z + dz);
                if (!tree.Wood.ContainsKey(cell))
                    StampedTree.WriteCell(chunks, cell, id, state);
            }
            foreach (var ((x, y, z), (id, state)) in tree.Leaves)
            {
                var cell = (x + dx, y, z + dz);
                if (chunks.TryGetCell(cell.Item1, cell.Item2, cell.Item3, out var at, out _) && at == 0)
                    StampedTree.WriteCell(chunks, cell, id, state);
            }
        }

        var (min, max) = (tree.Min, tree.Max);
        // The floor reaches past where the tallest tree's top lands, whichever way it falls
        var margin = Math.Max(16, max.Y - RootY + 4);
        tree.LoadAround(margin);
        StampedTree.Fill(chunks, (min.X - margin, RootY - 4, min.Z - margin), (max.X + margin, RootY - 1, max.Z + margin),
            ContentRegistry.RequireBlock("stone").Id);
        return (tree, chunks);
    }

    /// <summary>Fells the tree at its root toward <paramref name="fall"/> and returns the most any
    /// piece's center rose above where that piece started, how far the tree's blocks ended below
    /// where they stood on average, and how far the top of the stem (the piece the tree started
    /// as, less the branches it shed) traveled toward the fall, as a share of its height. With solid
    /// neighbors, also records whether a collision query found one of their trunks.</summary>
    private static (float Rise, float Drop, float Forward, bool ContactedTrunk) Fell(
        TreeSpecies species, Vector3 fall, bool crowded, bool fullTrunks = false)
    {
        var (tree, chunks) = Forest(species, crowded, fullTrunks);
        var root = tree.CellOf(TreeGraph.Root);
        var (rootId, rootState) = tree.Read(((int)root.X, (int)root.Y, (int)root.Z));
        // A wide trunk stands on its shells until its whole base slice is cut, so the feller clears
        // every other wood cell of the root's level first, as a player would
        foreach (var cell in tree.Wood.Keys.Where(c => c.Y == (int)root.Y && c != ((int)root.X, (int)root.Y, (int)root.Z)))
            StampedTree.WriteCell(chunks, cell, 0, 0);
        var collected = TopplingTree.Collect(chunks, root, rootId, rootState);
        var stump = TreeStump.TryFind(rootId, rootState, out _);
        if (stump) collected.RemoveAll(b => b.Cell == root);
        foreach (var block in collected)
            StampedTree.WriteCell(chunks, ((int)block.Cell.X, (int)block.Cell.Y, (int)block.Cell.Z), 0, 0);

        var pivot = new Vector3(root.X + 0.5f, root.Y + (stump ? 1 : 0), root.Z + 0.5f);
        var terrain = FellTerrain.Of(chunks);
        var contactedTrunk = false;
        if (fullTrunks)
        {
            var stops = terrain.Stops;
            terrain = terrain with
            {
                Stops = (x, y, z) =>
                {
                    var solid = stops(x, y, z);
                    if (solid && y >= RootY && !tree.Wood.ContainsKey((x, y, z))
                        && chunks.TryGetCell(x, y, z, out var id, out _) && BlockType.IsTreeWood(id))
                        contactedTrunk = true;
                    return solid;
                }
            };
        }
        var toppling = new TopplingTree(collected, pivot, fall, drops: false, terrain: terrain);

        var start = new Dictionary<FellBody, float>();
        var standing = MeanBlockY(toppling);
        var stem = toppling.Parts[0];
        var stood = new Dictionary<int, Vector3>();
        for (var k = 0; k < stem.Blocks.Count; k++)
            stood[stem.Blocks[k]] = stem.Body.PointNow(k);
        var worst = 0f;
        for (var frame = 0; frame < 60 * 10 && !toppling.IsDone; frame++)
        {
            toppling.Update(1f / 60f);
            foreach (var part in toppling.Parts)
            {
                if (!start.TryGetValue(part.Body, out var y))
                    start[part.Body] = y = part.Body.Center.Y;
                worst = MathF.Max(worst, part.Body.Center.Y - y);
            }
        }

        var top = 0;
        for (var k = 1; k < stem.Blocks.Count; k++)
            if (stood[stem.Blocks[k]].Y > stood[stem.Blocks[top]].Y) top = k;
        var from = stood[stem.Blocks[top]];
        var forward = Vector3.Dot(stem.Body.PointNow(top) - from, fall) / (from.Y - pivot.Y);
        return (worst, standing - MeanBlockY(toppling), forward, contactedTrunk);
    }

    private static float MeanBlockY(TopplingTree tree)
    {
        var sum = 0f;
        var count = 0;
        foreach (var part in tree.Parts)
            for (var k = 0; k < part.Blocks.Count; k++, count++)
                sum += part.Body.PointNow(k).Y;
        return sum / count;
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFelledTreeNeverRisesAndComesDownTheWayItWasPushed(bool crowded)
    {
        TestContent.EnsureLoaded();
        var failures = new List<string>();
        foreach (var species in StampedTree.WorldgenSpecies)
        foreach (var fall in new[] { Vector3.UnitX, -Vector3.UnitX, Vector3.UnitZ, -Vector3.UnitZ })
        {
            var (rise, drop, forward, _) = Fell(species, fall, crowded);
            output.WriteLine($"{species.Name} toward {fall}: rose {rise:0.00}, dropped {drop:0.00}, stem top went {forward:0.00} of its height forward");
            if (rise > RiseTolerance)
                failures.Add($"{species.Name} toward {fall} rose {rise:0.00}");
            if (drop < 1f)
                failures.Add($"{species.Name} toward {fall} stayed up (dropped {drop:0.00})");
            if (forward < ForwardShare)
                failures.Add($"{species.Name} toward {fall} did not fall forward (stem top went {forward:0.00} of its height)");
        }

        Assert.True(failures.Count == 0, string.Join("; ", failures));
    }

    [Fact]
    public void AFelledGiantDoesNotLaunchAgainstNeighboringTrunks()
    {
        TestContent.EnsureLoaded();
        var giant = TreeSpeciesRegistry.Require("jungle_giant");
        var (rise, drop, forward, contactedTrunk) = Fell(giant, Vector3.UnitX, crowded: true, fullTrunks: true);
        output.WriteLine($"Giant against solid trunks: rose {rise:0.00}, dropped {drop:0.00}, stem top went {forward:0.00} of its height forward");
        Assert.True(contactedTrunk, "the fall did not encounter a neighboring solid trunk");
        Assert.InRange(rise, 0f, RiseTolerance);
    }
}

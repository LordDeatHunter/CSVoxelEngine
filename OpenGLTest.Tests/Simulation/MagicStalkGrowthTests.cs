using System.Linq;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// Feeding a magic stalk in a loaded world (<see cref="TreeGrowthWriter"/>): growth aimed at the stalk's topmost wood reaches
/// its root through the wood's parent chain; it breaks through a solid cloud slab; no wood ever rises over the species' ceiling; the base never thins from one
/// feeding to the next; and the widening trunk takes its old spiral over, so no spiral pad is left inside the trunk's
/// footprint. In the LOD column caps collection, because a grow poisons the process-global canopy markers of its columns;
/// the stalk roots on its own far column.
/// </summary>
[Collection("LOD column caps")]
public sealed class MagicStalkGrowthTests
{
    private const int Seed = 4242;
    private const int RootX = 700_008, RootY = 290, RootZ = -600_008;

    public MagicStalkGrowthTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ABeanPlantsOnTheAimedGroundEvenUnderACloudSlab()
    {
        var species = TreeSpeciesRegistry.Require("magic_stalk");
        const int x = 700_408, groundY = 64, z = -600_408, cloudY = groundY + 40;
        var chunks = new ChunkManager(null!);
        for (var cy = (groundY - 2) >> Chunk.SizeShift; cy <= species.CeilingFor(groundY + 1) >> Chunk.SizeShift; cy++)
        for (var cx = (x - 2) >> Chunk.SizeShift; cx <= (x + 2) >> Chunk.SizeShift; cx++)
        for (var cz = (z - 2) >> Chunk.SizeShift; cz <= (z + 2) >> Chunk.SizeShift; cz++)
            StampedTree.EnsureChunk(chunks, cx, cy, cz);
        StampedTree.Fill(chunks, (x - 2, groundY, z - 2), (x + 2, groundY, z + 2), ContentRegistry.RequireBlock("dirt").Id);
        // A solid cloud far over the aimed ground, inside the stalk's reach
        StampedTree.Fill(chunks, (x - 2, cloudY, z - 2), (x + 2, cloudY + 1, z + 2), ContentRegistry.RequireBlock("cloud_block").Id);

        var result = new TreeGrowthWriter().Grow(chunks, species, x, groundY, z, 0, Seed);
        Assert.Equal(TreeGrowthStatus.Planted, result.Status);
        Assert.Equal(groundY + 1, result.RootY);
        Assert.True(chunks.TryGetCell(x, cloudY + 2, z, out var above, out _) && above != species.WoodId);
    }

    [Fact]
    public void FeedingAtTheTopGrowsTheStalkUnderItsCeilingAndItsTrunkSwallowsItsOldSpiral()
    {
        var species = TreeSpeciesRegistry.Require("magic_stalk");
        var tree = StampedTree.Stamp(species, Seed, RootX, RootY, RootZ);
        var ceiling = species.CeilingFor(RootY);
        const int side = 14;
        for (var cx = (RootX - side) >> Chunk.SizeShift; cx <= (RootX + side) >> Chunk.SizeShift; cx++)
        for (var cy = (RootY - 2) >> Chunk.SizeShift; cy <= (ceiling + 4) >> Chunk.SizeShift; cy++)
        for (var cz = (RootZ - side) >> Chunk.SizeShift; cz <= (RootZ + side) >> Chunk.SizeShift; cz++)
            StampedTree.EnsureChunk(tree.Chunks, cx, cy, cz);

        // A solid cloud slab over the sprout, like the cloud sea under the sky islands
        var cloud = ContentRegistry.RequireBlock("cloud_block").Id;
        const int cloudY = RootY + 12;
        StampedTree.Fill(tree.Chunks, (RootX - side, cloudY, RootZ - side), (RootX + side, cloudY + 1, RootZ + side), cloud);

        var writer = new TreeGrowthWriter();
        var previousBase = 0f;
        for (var feed = 0; feed < 8; feed++)
        {
            var top = RootY;
            while (tree.Chunks.TryGetCell(RootX, top + 1, RootZ, out var id, out _) && id == species.WoodId) top++;

            var result = writer.Grow(tree.Chunks, species, RootX, top, RootZ, SimulationConfig.TreeGrowMaxPulsesPerCall, Seed);
            Assert.Equal(TreeGrowthStatus.Grew, result.Status);
            Assert.Equal((RootX, RootY, RootZ), (result.RootX, result.RootY, result.RootZ));
            Assert.True(feed > 0 || result.NodesAdded > 0, $"the first feeding added nothing ({result})");

            // A graph read back carries the stored diameters; thickening gives the trunk the width its shells show
            var graph = TreeGraph.FromWorld(tree.Chunks.TryGetCell, species, RootX, RootY, RootZ)!;
            TreeGrower.Thicken(graph, species);
            Assert.True(graph.MaxY <= ceiling, $"feeding {feed} grew wood to y {graph.MaxY}, over the ceiling {ceiling}");
            var baseDiameter = graph[TreeGraph.Root].ThicknessPx;
            Assert.True(baseDiameter >= previousBase, $"feeding {feed} thinned the base from {previousBase} to {baseDiameter}");
            previousBase = baseDiameter;

            var chain = new System.Collections.Generic.List<int>();
            TreeRasterizer.TrunkChain(graph, chain);
            foreach (var core in chain.Select(i => graph[i]))
            {
                var r = TreeRasterizer.BlockRadius(core.ThicknessPx);
                for (var dx = -r; dx <= r; dx++)
                for (var dz = -r; dz <= r; dz++)
                {
                    if (!TreeRasterizer.InFootprint(species.TrunkShape, r, dx, dz)) continue;
                    tree.Chunks.TryGetCell(core.X + dx, core.Y, core.Z + dz, out var id, out _);
                    Assert.NotEqual(species.HelixId, id);
                }
            }
        }

        var final = TreeGraph.FromWorld(tree.Chunks.TryGetCell, species, RootX, RootY, RootZ)!;
        // The far LOD gets the trunk, not only a cap on the top: the root column's record runs wood down to the root
        Assert.True(TreeCanopy.TryGetAdded(RootX, RootZ, out var lodTop, out var lodBottom, out var lodWood, out _));
        Assert.True(lodWood && lodBottom <= RootY && lodTop > RootY, $"the far LOD sees {lodBottom}..{lodTop}, wood {lodWood}");
        Assert.True(final.MaxY > cloudY + 1, $"the stalk stopped under the cloud slab at y {final.MaxY}");
        Assert.True(TreeRasterizer.BlockRadius(previousBase) >= 1,
            $"eight feedings never widened the stalk: {final.Count} nodes, {final.MaxY - RootY} tall, base {previousBase} px");
    }
}

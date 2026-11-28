using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using VoxelEngine.Rendering;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// The bushy canopy outline (<c>LeafFringe</c>): a fringe leaf block grows an X of sparse fins out
/// of every face that looks out of the canopy and none between two fringe blocks; the fins stand
/// out of its face and reach past the cell's edges, but never past the mesh overhang the culls allow
/// for; and the greedy pass and the per-voxel replay grow the very same fringe.
/// </summary>
public sealed class LeafFringeTests
{
    public LeafFringeTests() => TestContent.EnsureLoaded();

    private static IEnumerable<BlockType> FringeBlocks() => BlockType.Types.Values.Where(t => t.HasFringe);

    private static List<Vertex> FringeVertices(BlockType type, bool greedy, params Vector3[] cells)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        foreach (var cell in cells)
            center.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, type.Id, 0);
        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        return mesh.Vertices.Concat(mesh.TranslucentVertices).Where(v => v.Layer == type.FringeTile).ToList();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ALoneLeafGrowsAFringeOnEverySideReachingPastItsCell(bool greedy)
    {
        var blocks = FringeBlocks().ToList();
        Assert.NotEmpty(blocks);
        foreach (var leaves in blocks)
        {
            var cell = new Vector3(8, 8, 8);
            var fringe = FringeVertices(leaves, greedy, cell);
            // Every one of the six faces grows the same fins
            Assert.NotEmpty(fringe);
            Assert.Equal(0, fringe.Count % 6);

            Assert.True(LeafFringe.ReachBlocks <= ReflectionCull.MeshOverhangBlocks,
                "the fringe reaches further past a chunk's box than its culls allow for");
            var reach = LeafFringe.ReachBlocks + 1e-4f;
            Assert.All(fringe, v =>
            {
                var local = v.Position - cell;
                // Off the cell, so it can break the outline...
                Assert.True(local.X < 0 || local.X > 1 || local.Y < 0 || local.Y > 1 || local.Z < 0 || local.Z > 1,
                    $"{leaves.Name} fringe vertex {local} sits inside its cell");
                // ...but within what the culls let a chunk's vertices reach past its box
                Assert.True(local.X >= -reach && local.X <= 1 + reach && local.Y >= -reach && local.Y <= 1 + reach
                            && local.Z >= -reach && local.Z <= 1 + reach,
                    $"{leaves.Name} fringe vertex {local} reaches past the mesh overhang");
            });
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoFringeGrowsBetweenTwoLeaves(bool greedy)
    {
        foreach (var leaves in FringeBlocks())
        {
            var lone = FringeVertices(leaves, greedy, new Vector3(8, 8, 8)).Count;
            var pair = FringeVertices(leaves, greedy, new Vector3(8, 8, 8), new Vector3(9, 8, 8)).Count;
            // Two cells show 12 faces, two of which face each other inside the crown
            Assert.Equal(lone * 2 - 2 * (lone / 6), pair);
        }
    }

    [Fact]
    public void BothMeshPathsGrowTheSameFringe()
    {
        var cells = new[] { new Vector3(8, 8, 8), new Vector3(9, 8, 8), new Vector3(9, 9, 8), new Vector3(4, 3, 12) };
        foreach (var leaves in FringeBlocks())
        {
            var greedy = FringeVertices(leaves, true, cells).Select(Describe).Order().ToList();
            var scalar = FringeVertices(leaves, false, cells).Select(Describe).Order().ToList();
            Assert.Equal(scalar, greedy);
        }

        static string Describe(Vertex v) =>
            $"{v.Position} {v.PackedColor} {v.Uv} {v.Sun} {v.Block} {v.Normal} {v.LightTint}";
    }
}

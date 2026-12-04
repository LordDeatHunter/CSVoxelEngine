using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// The Fancy Leaves setting (<see cref="LeafStyle"/>): the fast style grows no fringe, hides a leaf
/// face against another leaf (the crown closes) and flags every leaf face opaque so the shader fills
/// its holes; the fancy style keeps both faces between leaves and never flags them. Both mesh paths
/// agree either way, and a style change remeshes exactly the chunks that may hold leaves. Runs alone:
/// the style is process-wide.
/// </summary>
[Collection("Leaf style")]
public sealed class LeafStyleTests : IDisposable
{
    public LeafStyleTests() => TestContent.EnsureLoaded();

    public void Dispose() => LeafStyle.Fancy = true;

    private static IEnumerable<BlockType> FringeBlocks() => BlockType.Types.Values.Where(t => t.HasFringe);

    // Every vertex of a mesh of the given leaf cells in an empty sky chunk: nothing else is there
    private static List<Vertex> Mesh(BlockType type, bool greedy, params Vector3[] cells)
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        foreach (var cell in cells)
            center.SetBlockRaw((int)cell.X, (int)cell.Y, (int)cell.Z, type.Id, 0);
        var mesh = center.GenerateMeshData(manager, greedy);
        Assert.NotNull(mesh);
        return mesh.Vertices.Concat(mesh.TranslucentVertices).ToList();
    }

    // The total area of the cube-face quads (fringe fins left out), in block faces: merging changes
    // the quad count but never the area
    private static float FaceArea(BlockType type, List<Vertex> vertices)
    {
        var area = 0f;
        for (var q = 0; q + 3 < vertices.Count; q += 4)
        {
            if (vertices[q].Layer == type.FringeTile) continue;
            var a = vertices[q].Position;
            area += Vector3.Cross(vertices[q + 1].Position - a, vertices[q + 3].Position - a).Length();
        }
        return area;
    }

    private static byte Alpha(Vertex v) => (byte)(v.PackedColor >> 24);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FastLeavesGrowNoFringeAndCloseTheCrown(bool greedy)
    {
        var blocks = FringeBlocks().ToList();
        Assert.NotEmpty(blocks);
        Vector3[] pair = [new(8, 8, 8), new(9, 8, 8)];
        foreach (var leaves in blocks)
        {
            LeafStyle.Fancy = true;
            var fancy = Mesh(leaves, greedy, pair);
            LeafStyle.Fancy = false;
            var fast = Mesh(leaves, greedy, pair);

            Assert.Contains(fancy, v => v.Layer == leaves.FringeTile);
            Assert.DoesNotContain(fast, v => v.Layer == leaves.FringeTile);
            // The fancy pair keeps the two faces that look at each other; the fast pair hides them
            Assert.Equal(FaceArea(leaves, fancy) - 2f, FaceArea(leaves, fast), 3);
            Assert.All(fast, v => Assert.Equal(Vertex.OpaqueFoliageAlpha, Alpha(v)));
            Assert.DoesNotContain(fancy, v => Alpha(v) == Vertex.OpaqueFoliageAlpha);
        }
    }

    [Fact]
    public void FastLeavesStillShowTheirFacesAgainstOtherBlocksAndKeepSwaying()
    {
        foreach (var leaves in FringeBlocks())
        {
            LeafStyle.Fancy = false;
            var lone = Mesh(leaves, greedy: true, new Vector3(8, 8, 8));
            LeafStyle.Fancy = true;
            var fancyLone = Mesh(leaves, greedy: true, new Vector3(8, 8, 8));
            Assert.Equal(FaceArea(leaves, fancyLone), FaceArea(leaves, lone), 3);
            if (leaves.Sway)
                Assert.All(lone, v => Assert.Equal(1f, v.SwayWeight));
        }
    }

    [Fact]
    public void BothMeshPathsBakeTheSameFastLeaves()
    {
        Vector3[] cells = [new(8, 8, 8), new(9, 8, 8), new(9, 9, 8), new(4, 3, 12)];
        LeafStyle.Fancy = false;
        foreach (var leaves in FringeBlocks())
        {
            var greedy = Mesh(leaves, true, cells);
            var scalar = Mesh(leaves, false, cells);
            Assert.Equal(FaceArea(leaves, scalar), FaceArea(leaves, greedy), 3);
            Assert.Equal(scalar.Select(Alpha).Distinct().Order(), greedy.Select(Alpha).Distinct().Order());
        }
    }

    [Fact]
    public void AStyleChangeRemeshesOnlyChunksThatMayHoldLeaves()
    {
        var leaves = FringeBlocks().First();
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        center.SetBlockRaw(8, 8, 8, leaves.Id, 0);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var bare = manager.Chunks.Values.First(c => !ReferenceEquals(c, center));
        bare.SetBlockRaw(1, 1, 1, stone, 0);

        Assert.Equal(1, manager.RemeshFoliage());
        Assert.True(manager.IsChunkDirty(ChunkKey.Pack(center.Position)));
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(bare.Position)));
    }
}

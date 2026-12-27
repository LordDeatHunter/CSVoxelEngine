using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Data;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// The Leaves setting (<see cref="LeafStyle"/>): the closed styles (fast and balanced) hide a leaf
/// face against another leaf and flag every leaf face opaque so the shader fills its holes; the fancy
/// style keeps both faces between leaves and never flags them. Fast alone grows no fringe and hangs no
/// grass skirts. Both mesh paths agree in every style, and a style change remeshes exactly the chunks it alters. Runs alone:
/// the style is process-wide.
/// </summary>
[Collection("Leaf style")]
public sealed class LeafStyleTests : IDisposable
{
    public LeafStyleTests() => TestContent.EnsureLoaded();

    public void Dispose() => LeafStyle.Current = LeafStyle.Fancy;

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

    private static List<Vertex> Fins(BlockType type, List<Vertex> vertices) =>
        vertices.Where(v => v.Layer == type.FringeTile).ToList();

    [Theory]
    [InlineData(LeafStyle.Fast, true)]
    [InlineData(LeafStyle.Fast, false)]
    [InlineData(LeafStyle.Balanced, true)]
    [InlineData(LeafStyle.Balanced, false)]
    public void AClosedStyleHidesTheFacesBetweenLeavesAndFillsTheRest(int style, bool greedy)
    {
        var blocks = FringeBlocks().ToList();
        Assert.NotEmpty(blocks);
        Vector3[] pair = [new(8, 8, 8), new(9, 8, 8)];
        foreach (var leaves in blocks)
        {
            LeafStyle.Current = LeafStyle.Fancy;
            var fancy = Mesh(leaves, greedy, pair);
            LeafStyle.Current = style;
            var closed = Mesh(leaves, greedy, pair);

            // The fancy pair keeps the two faces that look at each other; the closed pair hides them
            Assert.Equal(FaceArea(leaves, fancy) - 2f, FaceArea(leaves, closed), 3);
            Assert.All(closed.Where(v => v.Layer != leaves.FringeTile),
                v => Assert.Equal(Vertex.OpaqueFoliageAlpha, Alpha(v)));
            Assert.DoesNotContain(fancy, v => Alpha(v) == Vertex.OpaqueFoliageAlpha);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyFastLeavesLoseTheFringe(bool greedy)
    {
        Vector3[] pair = [new(8, 8, 8), new(9, 8, 8)];
        foreach (var leaves in FringeBlocks())
        {
            LeafStyle.Current = LeafStyle.Fancy;
            var fancy = Fins(leaves, Mesh(leaves, greedy, pair));
            Assert.NotEmpty(fancy);
            LeafStyle.Current = LeafStyle.Balanced;
            Assert.Equal(fancy, Fins(leaves, Mesh(leaves, greedy, pair)));
            LeafStyle.Current = LeafStyle.Fast;
            Assert.Empty(Fins(leaves, Mesh(leaves, greedy, pair)));
        }
    }

    [Theory]
    [InlineData(LeafStyle.Fast)]
    [InlineData(LeafStyle.Balanced)]
    public void ClosedLeavesStillShowTheirFacesAgainstOtherBlocksAndKeepSwaying(int style)
    {
        foreach (var leaves in FringeBlocks())
        {
            LeafStyle.Current = style;
            var lone = Mesh(leaves, greedy: true, new Vector3(8, 8, 8));
            LeafStyle.Current = LeafStyle.Fancy;
            var fancyLone = Mesh(leaves, greedy: true, new Vector3(8, 8, 8));
            Assert.Equal(FaceArea(leaves, fancyLone), FaceArea(leaves, lone), 3);
            if (leaves.Sway)
                Assert.All(lone.Where(v => v.Layer != leaves.FringeTile), v => Assert.Equal(1f, v.SwayWeight));
        }
    }

    [Theory]
    [InlineData(LeafStyle.Fast)]
    [InlineData(LeafStyle.Balanced)]
    public void BothMeshPathsBakeTheSameClosedLeaves(int style)
    {
        Vector3[] cells = [new(8, 8, 8), new(9, 8, 8), new(9, 9, 8), new(4, 3, 12)];
        LeafStyle.Current = style;
        foreach (var leaves in FringeBlocks())
        {
            var greedy = Mesh(leaves, true, cells);
            var scalar = Mesh(leaves, false, cells);
            Assert.Equal(FaceArea(leaves, scalar), FaceArea(leaves, greedy), 3);
            Assert.Equal(Fins(leaves, scalar).Count, Fins(leaves, greedy).Count);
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

        Assert.Equal(1, manager.RemeshFoliage(turf: false));
        Assert.True(manager.IsChunkDirty(ChunkKey.Pack(center.Position)));
        Assert.False(manager.IsChunkDirty(ChunkKey.Pack(bare.Position)));
    }

    [Theory]
    [InlineData(LeafStyle.Fancy, LeafStyle.Fast, true)]
    [InlineData(LeafStyle.Fast, LeafStyle.Balanced, true)]
    [InlineData(LeafStyle.Fancy, LeafStyle.Balanced, false)]
    public void TurfRemeshesOnlyWhenItsSkirtsComeOrGo(int from, int to, bool remeshes)
    {
        var turf = BlockType.Types.Values.First(t => t.HasSkirt);
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        center.SetBlockRaw(8, 8, 8, turf.Id, 0);
        LeafStyle.Current = from;

        LeafStyle.Apply(to, manager);

        Assert.Equal(remeshes, manager.IsChunkDirty(ChunkKey.Pack(center.Position)));
    }
}

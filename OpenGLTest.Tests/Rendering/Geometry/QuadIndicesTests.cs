using System;
using System.Linq;
using System.Runtime.InteropServices;
using VoxelEngine.Rendering.Geometry;
using VoxelEngine.Tests.Chunks.Meshing;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Geometry;

/// <summary>The geometry pools upload no indices and draw every mesh through one quad pattern, so an emitter that indexes
/// anything else would draw as garbage.</summary>
[Collection("Leaf style")]
public sealed class QuadIndicesTests
{
    public QuadIndicesTests() => TestContent.EnsureLoaded();

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(5)]
    public void EveryBlocksMeshIsQuadsInOrder(byte state)
    {
        var (manager, center) = MeshTestWorld.DarkRoofArea(MeshTestWorld.HighAbove);
        // Every block in turn, a gap after each, so none hides another
        var cell = 0;
        foreach (var id in BlockType.Types.Keys.Order())
        {
            center.SetBlockRaw(cell % 8 * 2, cell / 64 * 2, cell / 8 % 8 * 2, (ushort)id, state);
            if (++cell < 512) continue;
            AssertQuads(manager, center);
            cell = 0;
        }
        AssertQuads(manager, center);
    }

    [Fact]
    public void AMeshIndexedAnyOtherWayIsRefused()
    {
        Assert.True(QuadIndices.Match(8, [0, 1, 2, 0, 2, 3, 4, 5, 6, 4, 6, 7]));
        Assert.False(QuadIndices.Match(8, [4, 5, 6, 4, 6, 7, 0, 1, 2, 0, 2, 3]));
        Assert.False(QuadIndices.Match(4, [0, 1, 3, 1, 2, 3]));
        Assert.False(QuadIndices.Match(3, [0, 1, 2]));
    }

    private static void AssertQuads(ChunkManager manager, Chunk center)
    {
        var mesh = center.GenerateMeshData(manager, greedy: true, shadowCasters: true)!;
        Assert.NotEmpty(mesh.Vertices);
        Assert.True(QuadIndices.Match(mesh.Vertices.Count, CollectionsMarshal.AsSpan(mesh.Indices)));
        Assert.True(QuadIndices.Match(mesh.TranslucentVertices.Count, CollectionsMarshal.AsSpan(mesh.TranslucentIndices)));
    }
}

using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>A server world builds no geometry, and its chunks are lit exactly as a drawn world's are.</summary>
public sealed class HeadlessLightTests
{
    public HeadlessLightTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AHeadlessBuildMakesNoGeometryAndTheSameLight()
    {
        var (manager, center) = MeshTestWorld.WalledArea(MeshTestWorld.HighAbove);
        var stone = ContentRegistry.RequireBlock("stone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            center.SetBlockRaw(x, 4, z, stone, 0);
            if (x < 10) center.SetBlockRaw(x, 9, z, stone, 0);
        }
        center.SetBlockRaw(3, 5, 3, ContentRegistry.RequireBlock("torch").Id, 0);

        var drawn = center.GenerateMeshData(manager)!;
        manager.BuildsLightOnly = true;
        var headless = center.GenerateMeshData(manager)!;

        Assert.NotEmpty(drawn.Vertices);
        Assert.Empty(headless.Vertices);
        Assert.Empty(headless.TranslucentVertices);
        Assert.Contains(drawn.Light!, level => (level & 15) != 0);
        Assert.Equal(drawn.Light, headless.Light);
        Assert.Equal(drawn.HasSkyLight, headless.HasSkyLight);
        Assert.Equal(drawn.Visibility, headless.Visibility);
    }
}

using System.Numerics;
using VoxelEngine.Chunks.Meshing;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>
/// The Leaf Fringe Distance rule (<see cref="FringeDistance.ShowsFins"/>): a chunk draws its fins while the nearest
/// point of its box lies within the reach, so the chunk the eye stands in always does, the levels nest, and the last
/// level draws every fin as before the option existed.
/// </summary>
public sealed class FringeDistanceTests
{
    private static readonly Vector3 ChunkMin = new(32, 64, -48);

    [Fact]
    public void TheChunkAroundTheEyeAlwaysDrawsItsFins()
    {
        var inside = ChunkMin + new Vector3(3, 9, 15);
        for (var level = 0; level < FringeDistance.Names.Length; level++)
            Assert.True(FringeDistance.ShowsFins(ChunkMin, inside, FringeDistance.BlocksOf(level)));
    }

    [Fact]
    public void TheReachIsMeasuredToTheNearestPointOfTheBox()
    {
        var reach = FringeDistance.BlocksOf(0);
        // Straight out from the box's +X face: the gap is what counts, not the distance to the chunk's corner or center
        var faceCenter = ChunkMin + new Vector3(Chunk.Size, Chunk.Size / 2f, Chunk.Size / 2f);
        Assert.True(FringeDistance.ShowsFins(ChunkMin, faceCenter + new Vector3(reach - 0.5f, 0, 0), reach));
        Assert.False(FringeDistance.ShowsFins(ChunkMin, faceCenter + new Vector3(reach + 0.5f, 0, 0), reach));
    }

    [Fact]
    public void FartherLevelsDrawEveryFinANearerOneDoes()
    {
        for (var level = 1; level < FringeDistance.Names.Length; level++)
            Assert.True(FringeDistance.BlocksOf(level) > FringeDistance.BlocksOf(level - 1));

        var far = ChunkMin + new Vector3(5000, 0, 0);
        Assert.True(FringeDistance.ShowsFins(ChunkMin, far, FringeDistance.BlocksOf(FringeDistance.All)));
        Assert.False(FringeDistance.ShowsFins(ChunkMin, far, FringeDistance.BlocksOf(FringeDistance.All - 1)));
    }
}

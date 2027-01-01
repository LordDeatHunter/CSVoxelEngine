using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>Which chunks a client is told cell changes for.</summary>
public sealed class HeldChunksTests
{
    [Fact]
    public void AStreamingClientIsToldOnlyOfTheChunksItWasSent()
    {
        var held = new HeldChunks();
        Assert.True(held.MayHold(5, 0, 5));

        held.StartStreaming();
        Assert.False(held.MayHold(5, 0, 5));
        held.Add(5, 0, 5);
        Assert.True(held.MayHold(5, 0, 5));
        Assert.False(held.MayHold(5, 1, 5));
    }

    [Fact]
    public void ALongWalkForgetsOnlyWhatTheClientCannotStillHold()
    {
        var held = new HeldChunks();
        held.StartStreaming();
        // Walls of chunks marching along x, far more than a client can hold
        const int side = 40;
        var x = 0;
        for (var added = 0; added < NetworkConfig.NetHeldChunksTrim * 4; x++)
        for (var y = 0; y < side; y++)
        for (var z = 0; z < side; z++, added++)
            held.Add(x, y, z);

        Assert.True(held.Count < NetworkConfig.NetHeldChunksTrim * 4);
        Assert.False(held.MayHold(0, 0, 0));
        // Two load radii behind the newest chunk is the farthest a client that asked for it can hold
        for (var back = 1; back <= StreamingConfig.ChunkRadius * 2; back++)
            Assert.True(held.MayHold(x - back, side - 1, side - 1));
    }
}

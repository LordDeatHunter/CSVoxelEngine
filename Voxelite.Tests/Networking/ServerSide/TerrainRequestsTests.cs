using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>What a client's waiting chunk and column requests promise: one answer each, in the order asked.</summary>
public sealed class TerrainRequestsTests
{
    [Fact]
    public void AFloodOfRequestsStaysBounded()
    {
        var requests = new TerrainRequests();
        for (var x = 0; x < NetworkConfig.NetMaxTerrainRequests * 2; x++)
            requests.Add(new TerrainRequests.Request(x, 0, 0));
        Assert.True(requests.Count <= NetworkConfig.NetMaxTerrainRequests);

        // Room made is room that can be asked for again
        Assert.True(requests.TryTake(out _));
        Assert.True(requests.Add(new TerrainRequests.Request(-1, 0, 0)));
    }
}

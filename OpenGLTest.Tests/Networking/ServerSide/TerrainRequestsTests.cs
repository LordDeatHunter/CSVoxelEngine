using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>What a client's waiting chunk and column requests promise: one answer each, in the order asked.</summary>
public sealed class TerrainRequestsTests
{
    [Fact]
    public void ARequestAskedAgainWhileItWaitsIsAnsweredOnce()
    {
        var requests = new TerrainRequests();
        var column = new TerrainRequests.Request(1, null, 2);
        var chunk = new TerrainRequests.Request(1, 0, 2);

        Assert.True(requests.Add(column));
        Assert.True(requests.Add(chunk));
        Assert.False(requests.Add(column));
        Assert.False(requests.Add(chunk));

        Assert.True(requests.TryTake(out var first));
        Assert.True(requests.TryTake(out var second));
        Assert.False(requests.TryTake(out _));
        Assert.Equal((column, chunk), (first, second));

        // Once taken it may be asked for again
        Assert.True(requests.Add(chunk));
    }

    [Fact]
    public void AnAnswerIsOnItsWayOnlyForAWhile()
    {
        var requests = new TerrainRequests();
        var chunk = new TerrainRequests.Request(1, 0, 2);
        Assert.False(requests.IsOnItsWay(chunk, 10));
        requests.NoteSent(chunk, 10);

        Assert.True(requests.IsOnItsWay(chunk, 11));
        Assert.False(requests.IsOnItsWay(chunk with { Y = 1 }, 11));
        Assert.False(requests.IsOnItsWay(chunk, 10 + NetworkConfig.NetTerrainRepeatSeconds));
    }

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

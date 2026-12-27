using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>When a client is due a station snapshot: on a change, after a prediction and now and then, not on a repeat.</summary>
public sealed class StationFeedTests
{
    private const double Tick = NetworkConfig.NetEntitySyncSeconds;

    [Fact]
    public void APredictionIsAnsweredByTheNextSnapshotEvenIfNothingChanged()
    {
        var feed = new StationFeed();
        feed.Sent([1, 2], 0);
        feed.Expect();
        Assert.True(feed.IsDue([1, 2], Tick));
    }
}

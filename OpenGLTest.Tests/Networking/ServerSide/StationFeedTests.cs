using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>When a client is due a station snapshot: on a change, after a prediction and now and then, not on a repeat.</summary>
public sealed class StationFeedTests
{
    private const double Tick = NetworkConfig.NetEntitySyncSeconds;

    [Fact]
    public void ARepeatedSnapshotWaitsForTheRefreshAndAChangedOneDoesNot()
    {
        var feed = new StationFeed();
        Assert.True(feed.IsDue([1, 2], 0));
        feed.Sent([1, 2], 0);

        Assert.False(feed.IsDue([1, 2], Tick));
        Assert.True(feed.IsDue([1, 3], Tick));
        Assert.True(feed.IsDue([1, 2], NetworkConfig.NetStationRefreshSeconds));
    }

    [Fact]
    public void APredictionIsAnsweredByTheNextSnapshotEvenIfNothingChanged()
    {
        var feed = new StationFeed();
        feed.Sent([1, 2], 0);
        feed.Expect();
        Assert.True(feed.IsDue([1, 2], Tick));
    }

    [Fact]
    public void ALargeWorldsSnapshotsKeepToTheirShareOfTheLine()
    {
        var feed = new StationFeed();
        long sent = 0;
        const double seconds = 20;
        const int size = 100_000;
        for (var tick = 0; tick * Tick < seconds; tick++)
        {
            // Something changes every time
            var snapshot = new byte[size];
            snapshot[0] = (byte)tick;
            if (!feed.IsDue(snapshot, tick * Tick)) continue;
            feed.Sent(snapshot, tick * Tick);
            sent += size;
        }

        Assert.InRange(sent, size + 1, NetworkConfig.NetStationBytesPerSecond * seconds + size);
    }
}

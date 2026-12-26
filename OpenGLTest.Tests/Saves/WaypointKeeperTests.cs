using System;
using System.IO;
using VoxelEngine.Map.Waypoints;
using VoxelEngine.Saves;
using VoxelEngine.Saves.Waypoints;
using Xunit;

namespace VoxelEngine.Tests.Saves;

/// <summary>Waypoints between sessions (<see cref="WaypointKeeper"/>): in a world's save folder, or for a client in a file
/// that goes with the server's map cache; written only when they changed.</summary>
public sealed class WaypointKeeperTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static void Fill(WaypointBook book)
    {
        book.Create(new WaypointShare("Home", 2, 10, 64, -300));
        book.MarkDeath(-5, 12, 7, "day 3 14:05");
    }

    // The same waypoints, whatever ids the session gave them
    private static void AssertSame(WaypointBook expected, WaypointBook actual)
    {
        Assert.Equal(expected.Items.Count, actual.Items.Count);
        for (var i = 0; i < expected.Items.Count; i++)
            Assert.Equal(expected.Items[i] with { Id = 0 }, actual.Items[i] with { Id = 0 });
    }

    [Fact]
    public void AWorldsWaypointsComeBackWithIt()
    {
        var book = new WaypointBook();
        var store = new ChunkSaveStore(_dir);
        var keeper = new WaypointKeeper(book, store);
        keeper.Load();
        Fill(book);
        keeper.SaveIfChanged();
        Assert.True(store.Shutdown(TimeSpan.FromSeconds(10)));

        var back = new WaypointBook();
        var reopened = new ChunkSaveStore(_dir);
        new WaypointKeeper(back, reopened).Load();
        Assert.True(reopened.Shutdown(TimeSpan.FromSeconds(10)));
        AssertSame(book, back);
    }

    [Fact]
    public void AClientsWaypointsAreKeptPerServerFile()
    {
        var map = Path.Combine(_dir, "aa.map");
        var book = new WaypointBook();
        var keeper = new WaypointKeeper(book, null);
        keeper.OpenBeside(map);
        // Nothing changed, nothing written
        keeper.SaveIfChanged();
        Assert.False(File.Exists(WaypointKeeper.PathBeside(map)));
        Fill(book);
        keeper.SaveIfChanged();

        var back = new WaypointBook();
        new WaypointKeeper(back, null).OpenBeside(map);
        AssertSame(book, back);
        var elsewhere = new WaypointBook();
        new WaypointKeeper(elsewhere, null).OpenBeside(Path.Combine(_dir, "bb.map"));
        Assert.Empty(elsewhere.Items);
    }

    [Fact]
    public void AClosedFileIsWrittenNoMore()
    {
        var map = Path.Combine(_dir, "aa.map");
        var book = new WaypointBook();
        var keeper = new WaypointKeeper(book, null);
        keeper.OpenBeside(map);
        keeper.CloseFile();
        Fill(book);
        keeper.SaveIfChanged();

        Assert.False(File.Exists(WaypointKeeper.PathBeside(map)));
    }

    [Fact]
    public void AFileThatIsNoWaypointListIsRejected()
    {
        Assert.Null(WaypointSaveCodec.TryParse("not json"u8.ToArray(), out var rejected));
        Assert.True(rejected);
        Assert.Null(WaypointSaveCodec.TryParse(null, out rejected));
        Assert.False(rejected);
    }
}

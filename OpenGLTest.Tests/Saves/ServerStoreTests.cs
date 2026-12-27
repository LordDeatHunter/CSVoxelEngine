using System;
using System.IO;
using System.Linq;
using VoxelEngine.Saves;
using Xunit;

namespace VoxelEngine.Tests.Saves;

public sealed class ServerStoreTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".json");
    private readonly ServerStore _store;
    private long _now = 100;

    public ServerStoreTests()
    {
        _store = new ServerStore(_path) { Clock = () => _now++ };
    }

    public void Dispose()
    {
        if (File.Exists(_path + ".tmp"))
            File.Delete(_path + ".tmp");
        if (File.Exists(_path))
            File.Delete(_path);
        if (Directory.Exists(_path + ".bak"))
            Directory.Delete(_path + ".bak", recursive: true);
        else if (File.Exists(_path + ".bak"))
            File.Delete(_path + ".bak");
    }

    [Fact]
    public void AddPersistsAndReloads()
    {
        var added = _store.Add("Home", "10.0.0.1", 25566);

        var reloaded = new ServerStore(_path).List();
        var only = Assert.Single(reloaded);
        Assert.Equal(added.Id, only.Id);
        Assert.Equal("Home", only.Name);
        Assert.Equal("10.0.0.1", only.Host);
        Assert.Equal(25566, only.Port);
        Assert.Equal(added.Address, only.Address);
    }

    [Fact]
    public void ABrokenFileIsSetAsideInsteadOfOverwritten()
    {
        File.WriteAllText(_path, "[{\"Name\":\"Home\",\"Host\":\"10.0.0.1\",\"Port\":\"not a number\"}]");
        Assert.Empty(_store.List());

        _store.Add("New", "10.0.0.2", 25566);
        Assert.True(File.Exists(_path + ".bak"), "the unreadable file was not kept");
        Assert.Contains("10.0.0.1", File.ReadAllText(_path + ".bak"));
        File.Delete(_path + ".bak");
        var only = Assert.Single(_store.List());
        Assert.Equal("New", only.Name);
    }

    [Theory]
    [InlineData("add", false)]
    [InlineData("delete", false)]
    [InlineData("touch", false)]
    [InlineData("add", true)]
    [InlineData("delete", true)]
    [InlineData("touch", true)]
    public void ReadFailureDoesNotReplaceSavedBytes(string mutation, bool unauthorized)
    {
        var server = _store.Add("Keep", "10.0.0.1", 25566);
        var original = File.ReadAllBytes(_path);
        var originalLastPlayed = server.LastPlayedUnixMs;
        _store.ReadAllText = _ =>
        {
            if (unauthorized)
                throw new UnauthorizedAccessException("injected server-list read failure");
            throw new IOException("injected server-list read failure");
        };

        Exception? failure = null;
        try
        {
            Mutate(mutation, server);
        }
        catch (Exception e)
        {
            failure = e;
        }

        var after = File.ReadAllBytes(_path);
        var bytesUnchanged = original.SequenceEqual(after);
        var timestampUnchanged = mutation != "touch" || server.LastPlayedUnixMs == originalLastPlayed;
        Assert.True(failure is IOException && bytesUnchanged && timestampUnchanged,
            $"exception={failure?.GetType().Name ?? "none"}; bytesUnchanged={bytesUnchanged}; " +
            $"beforeLength={original.Length}; afterLength={after.Length}; timestampUnchanged={timestampUnchanged}");
    }

    private void Mutate(string mutation, ServerInfo server)
    {
        switch (mutation)
        {
            case "add":
                _store.Add("New", "10.0.0.2", 25567);
                break;
            case "delete":
                _store.Delete(server);
                break;
            case "touch":
                _store.TouchLastPlayed(server);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(mutation), mutation, "Unknown mutation.");
        }
    }
}

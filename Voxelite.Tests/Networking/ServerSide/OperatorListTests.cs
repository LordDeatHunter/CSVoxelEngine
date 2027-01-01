using System;
using System.IO;
using VoxelEngine.Networking.ServerSide;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The dedicated server's operator list.</summary>
public sealed class OperatorListTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
                Directory.Delete(_dir, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void RemoveDropsEverySpellingOfANameAndTheFileRoundTrips()
    {
        var ops = new OperatorList();
        Assert.True(ops.Add("Alice"));
        Assert.False(ops.Add("ALICE!"));
        ops.Add("Bob");

        Assert.True(ops.Remove("alice"));
        Assert.False(ops.Contains("Alice"));
        Assert.False(ops.Remove("Alice"));
        Assert.True(ops.Contains("Bob"));

        // What /op and /deop save is what the server reads back on its next start
        var reread = OperatorList.Parse(ops.ToJson());
        Assert.Equal(ops.Names, reread.Names);
    }
}

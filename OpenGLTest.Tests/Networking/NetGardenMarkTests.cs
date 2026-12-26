using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>A garden boss's ground mark survives its entity entry, whatever its kind: a client draws and poses what the
/// server strikes with.</summary>
public sealed class NetGardenMarkTests
{
    [Fact]
    public void EveryKindOfMarkComesBackAsItWasSent()
    {
        var at = new Vector3(-812.25f, 143f, 6021.5f);
        foreach (var kind in Enum.GetValues<GardenMarkKind>())
        {
            var mark = new GardenMark(4095, kind, at, -2.2f, 1.25f, 15.5f, 0.75f, 9.216f, 4.032f, 3.5f);
            var entry = NetGardenMark.Pack(77, mark);
            Assert.Equal(NetEntityKind.GardenMark, entry.Kind);
            Assert.Equal(77, entry.Id);
            Assert.Equal(mark, NetGardenMark.Unpack(entry));
        }
    }

    [Fact]
    public void AWaveOverASectorStrikesAndShowsTheSameGroundOnAClient()
    {
        var wave = GardenMark.Wave(new Vector3(40f, 21f, -7f), -1.1f, 1f, 1.8f, 15f, 0.96f) with { Id = 3 };
        var running = wave.After(1.5f);
        var mirrored = NetGardenMark.Unpack(NetGardenMark.Pack(9, running));
        Assert.True(mirrored.IsRunning);
        Assert.Equal(running.WaveRadius, mirrored.WaveRadius, 0.05f);
        for (var x = -16; x <= 16; x++)
        for (var z = -16; z <= 16; z++)
        {
            var at = wave.Origin + new Vector3(x, 0f, z);
            Assert.Equal(running.Covers(at), mirrored.Covers(at));
        }
    }

    [Fact]
    public void AMarkOfAKindThisBuildDoesNotKnowStillMarksItsGround()
    {
        var unknown = (GardenMarkKind)(Enum.GetValues<GardenMarkKind>().Max(kind => (int)kind) + 1);
        var sent = GardenMark.Disc(unknown, new Vector3(3f, 60f, 4f), 2f, 1f) with { Id = 8 };
        var read = NetGardenMark.Unpack(NetGardenMark.Pack(1, sent));
        Assert.True(Enum.IsDefined(read.Kind));
        Assert.True(read.Covers(sent.Origin + new Vector3(1.5f, 0f, 0f)));
        Assert.False(read.Covers(sent.Origin + new Vector3(2.5f, 0f, 0f)));
    }
}

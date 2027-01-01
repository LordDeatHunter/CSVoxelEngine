using System;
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
}

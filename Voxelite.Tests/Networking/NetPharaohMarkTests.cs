using System;
using System.Numerics;
using VoxelEngine.Entities.PyramidMobs;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>One of a pharaoh's marks survives its entity entry, whatever its kind: a client draws, lights and poses what the
/// server strikes with.</summary>
public sealed class NetPharaohMarkTests
{
    [Fact]
    public void EveryKindOfMarkComesBackAsItWasSent()
    {
        var at = new Vector3(-963.25f, 31f, -7885.5f);
        foreach (var kind in Enum.GetValues<PharaohMarkKind>())
        {
            var mark = new PharaohMark(4095, kind, at, -2.2f, 1.25f, 15.5f, -0.75f, 9.216f, 4.032f, 3.5f);
            var entry = NetPharaohMark.Pack(77, mark);
            Assert.Equal(NetEntityKind.PharaohMark, entry.Kind);
            Assert.Equal(77, entry.Id);
            Assert.Equal(mark, NetPharaohMark.Unpack(entry));
        }
    }
}

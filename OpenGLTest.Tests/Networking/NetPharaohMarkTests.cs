using System;
using System.Linq;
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

    [Fact]
    public void ABeamATurningRayAndAThrownBladeStrikeTheSameGroundOnAClient()
    {
        var from = new Vector3(40f, 21f, -7f);
        PharaohMark[] marks =
        [
            PharaohMark.Obelisk(from + new Vector3(4f, 0f, 0f), 1f, 8f) with { Id = 1 },
            PharaohMark.Beam(from, 0f, 9f, 0f) with { Id = 2 },
            PharaohMark.Beam(from, 1.1f, 7f, -2.9f) with { Id = 3 },
            PharaohMark.Blade(from, 2f, 14f, -4f, 0.75f) with { Id = 4 },
        ];
        var running = marks.Select(mark => mark.After(mark.Total * 0.6f)).ToArray();
        var mirrored = running.Select(mark => NetPharaohMark.Unpack(NetPharaohMark.Pack(9, mark))).ToArray();
        for (var i = 0; i < running.Length; i++)
        {
            Assert.True(mirrored[i].IsRunning);
            Assert.True(Vector3.Distance(running[i].BladeAt(running[i].Run01), mirrored[i].BladeAt(mirrored[i].Run01)) < 0.05f);
            for (var x = -15; x <= 15; x++)
            for (var z = -15; z <= 15; z++)
            {
                var at = from + new Vector3(x + 0.3f, 0f, z + 0.3f);
                Assert.Equal(PharaohGround.Covers(running, running[i], at), PharaohGround.Covers(mirrored, mirrored[i], at));
            }
        }
    }

    [Fact]
    public void AMarkOfAKindThisBuildDoesNotKnowStillMarksItsGround()
    {
        var unknown = (PharaohMarkKind)(Enum.GetValues<PharaohMarkKind>().Max(kind => (int)kind) + 1);
        var sent = PharaohMark.Disc(unknown, new Vector3(3f, 60f, 4f), 2f, 1f) with { Id = 8 };
        var read = NetPharaohMark.Unpack(NetPharaohMark.Pack(1, sent));
        Assert.True(Enum.IsDefined(read.Kind));
        Assert.True(PharaohGround.Covers([read], read, sent.Origin + new Vector3(1.5f, 0f, 0f)));
        Assert.False(PharaohGround.Covers([read], read, sent.Origin + new Vector3(2.5f, 0f, 0f)));
    }
}

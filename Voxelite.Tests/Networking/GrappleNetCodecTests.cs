using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Player.Grapple;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The wire form of a grappling hook's look: every look comes back as sent and leaves the reader at the next
/// field, a put-away hook costs one byte, and a state or point a reader cannot use reads as no hook.</summary>
public sealed class GrappleNetCodecTests
{
    [Fact]
    public void EveryLookRoundTripsAndLeavesTheReaderAtTheNextOne()
    {
        GrappleLook[] sent =
        [
            GrappleLook.None,
            new(GrappleState.Flying, new Vector3(3.5f, 70.25f, -12f), 0f),
            new(GrappleState.Attached, new Vector3(-40f, 12.02f, 8.5f), 17.5f),
            new(GrappleState.Returning, new Vector3(1f, 2f, 3f), 0f),
        ];
        using var writer = new PacketWriter(NetMessage.PlayerList);
        foreach (var look in sent) GrappleNetCodec.Write(writer, look);
        writer.Write(42);

        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.PlayerList, reader.Message);
        foreach (var look in sent) Assert.Equal(look, GrappleNetCodec.Read(reader));
        Assert.Equal(42, reader.ReadInt());
    }

    [Fact]
    public void AnUnknownStateOrANonFinitePointReadsAsNoHook()
    {
        using var writer = new PacketWriter(NetMessage.PlayerList);
        writer.Write((byte)200).Write(new Vector3(1f, 2f, 3f)).Write(4f);
        writer.Write((byte)GrappleState.Attached).Write(new Vector3(float.NaN, 2f, 3f)).Write(4f);
        writer.Write(42);

        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.PlayerList, reader.Message);
        Assert.False(GrappleNetCodec.Read(reader).IsOut);
        Assert.False(GrappleNetCodec.Read(reader).IsOut);
        Assert.Equal(42, reader.ReadInt());
    }
}

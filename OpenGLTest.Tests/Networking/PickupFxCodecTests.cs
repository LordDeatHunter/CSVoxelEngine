using System.Collections.Generic;
using System.IO;
using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Juice;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>
/// The pickup frame (<see cref="PickupFxCodec"/>): a pickup round-trips what a client sparkles, a hostile frame is
/// refused, and each player is sent only the pickups near it.
/// </summary>
public sealed class PickupFxCodecTests
{
    private static byte[] Frame(params PickupFx[] pickups)
    {
        using var writer = new PacketWriter(NetMessage.PickupFx);
        PickupFxCodec.Write(writer, pickups);
        return writer.ToArray();
    }

    private static List<PickupFx> Read(byte[] frame)
    {
        using var reader = new PacketReader(frame);
        Assert.Equal(NetMessage.PickupFx, reader.Message);
        var read = new List<PickupFx>();
        PickupFxCodec.Read(reader, read);
        return read;
    }

    [Fact]
    public void APickupRoundTripsWhatAClientSparkles()
    {
        PickupFx[] sent = [new(12, Rarity.Common, new Vector3(1f, 64.5f, -3f)), new(300, Rarity.Epic, new Vector3(-8f, 2f, 9f))];
        Assert.Equal(sent, Read(Frame(sent)));
    }

    [Fact]
    public void AHostileFrameIsRefused()
    {
        Assert.Throws<InvalidDataException>(() => Read(Frame(new PickupFx(1, (Rarity)200, Vector3.Zero))));
        Assert.Throws<InvalidDataException>(() => Read(Frame(new PickupFx(1, Rarity.Common, new Vector3(float.NaN, 0f, 0f)))));
        var flood = new PickupFx[NetworkConfig.NetPickupFxPerBroadcast + 1];
        Assert.Throws<InvalidDataException>(() => Read(Frame(flood)));
    }

    [Fact]
    public void APlayerIsSentOnlyThePickupsNearIt()
    {
        var near = new PickupFx(1, Rarity.Common, new Vector3(2f, 0f, 0f));
        var far = new PickupFx(1, Rarity.Common, new Vector3(NetworkConfig.NetPickupFxRangeBlocks * 2f, 0f, 0f));
        var into = new List<PickupFx>();
        PickupFxCodec.SelectFor([near, far], Vector3.Zero, into);
        Assert.Equal([near], into);
    }
}

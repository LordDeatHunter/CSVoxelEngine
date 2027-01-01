using System.IO;
using System.Numerics;
using VoxelEngine.Magic.Channels;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Magic.Channels;

/// <summary>The wire form of what a staff shows: every look comes back as it was sent, to a byte's color precision,
/// several in a row, and a hostile frame is refused.</summary>
public sealed class StaffLookCodecTests
{
    private static readonly Vector3 Fire = new(1f, 0.4f, 0.2f);
    private static readonly Vector3 Frost = new(0.2f, 0.6f, 1f);

    private static void AssertColor(Vector3 expected, Vector3 actual) =>
        Assert.True(Vector3.Distance(expected, actual) < 0.01f, $"expected {expected}, got {actual}");

    [Fact]
    public void EveryLookRoundTripsAndLeavesTheReaderAtTheNextOne()
    {
        StaffLook[] sent =
        [
            default,
            new(Fire, default),
            new(Frost, new ChannelLook(ChannelForm.Beam, Fire, 0.75f, 30f)),
            new(null, new ChannelLook(ChannelForm.Beam, Frost, 0f, 12.5f)),
        ];
        using var writer = new PacketWriter(NetMessage.PlayerList);
        foreach (var look in sent) StaffLookCodec.Write(writer, look);
        writer.Write(42);

        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.PlayerList, reader.Message);
        foreach (var look in sent)
        {
            var read = StaffLookCodec.Read(reader);
            Assert.Equal(look.ReadyColorSrgb.HasValue, read.ReadyColorSrgb.HasValue);
            if (look.ReadyColorSrgb is { } ready) AssertColor(ready, read.ReadyColorSrgb!.Value);
            Assert.Equal(look.Channel.Form, read.Channel.Form);
            if (!look.Channel.IsHeld) continue;
            AssertColor(look.Channel.ColorSrgb, read.Channel.ColorSrgb);
            Assert.Equal(look.Channel.Glow, read.Channel.Glow, 2);
            Assert.Equal(look.Channel.Range, read.Channel.Range);
        }
        Assert.Equal(42, reader.ReadInt());
    }

    [Theory]
    [InlineData((byte)200, 10f)]
    [InlineData((byte)ChannelForm.Beam, float.NaN)]
    [InlineData((byte)ChannelForm.Beam, -1f)]
    [InlineData((byte)ChannelForm.Beam, 1e9f)]
    public void AnUnknownFormOrAWildRangeIsRefused(byte form, float range)
    {
        using var writer = new PacketWriter(NetMessage.PlayerList);
        writer.Write(false).Write(form).Write((byte)255).Write((byte)0).Write((byte)0).Write((byte)255).Write(range);

        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.PlayerList, reader.Message);
        Assert.Throws<InvalidDataException>(() => StaffLookCodec.Read(reader));
    }
}

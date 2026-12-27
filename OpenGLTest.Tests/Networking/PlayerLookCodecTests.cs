using System;
using System.Collections.Generic;
using System.IO;
using VoxelEngine.Data;
using VoxelEngine.Networking;
using VoxelEngine.Player.Look;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>Looks on the wire: every style id and color survives, one this build does not have included, and a frame that is
/// cut short, too long or holds something that is no id is refused without being taken in.</summary>
public sealed class PlayerLookCodecTests
{
    private static readonly PlayerLook Dressed = PlayerLook.Default
        .With(LookSlot.Hair, "from_the_future").With(LookSlot.Beard, new string('x', PlayerLook.MaxStyleLength))
        .With(LookColor.Skin, new Rgba(1, 2, 3)).With(LookColor.Shoes, new Rgba(255, 0, 128))
        .With(LookColor.SocksAccent, new Rgba(7, 8, 9)).With(BodyType.Female).WithBust(PlayerLook.MaxBust).With(LookSide.Left)
        .With(LookColor.LeftEye, new Rgba(4, 5, 6)).WithClosedEye(LookSide.Right)
        .WithScar("nose_cut").WithScar("scar_from_the_future");

    private static PacketReader ReaderOf(byte[] frame)
    {
        var reader = new PacketReader(frame);
        Assert.Equal(NetMessage.PlayerLooks, reader.Message);
        return reader;
    }

    private static byte[] Frame(Action<PacketWriter> body)
    {
        using var writer = new PacketWriter(NetMessage.PlayerLooks);
        body(writer);
        return writer.ToArray();
    }

    [Fact]
    public void LooksRoundTripByPlayer()
    {
        var sent = new Dictionary<int, PlayerLook> { [3] = Dressed, [5] = Dressed.WithClosedEye(LookSide.Left), [9] = PlayerLook.Default };
        using var reader = ReaderOf(Frame(writer => PlayerLookCodec.WriteAll(writer, sent)));

        var back = new Dictionary<int, PlayerLook> { [3] = PlayerLook.Default };
        PlayerLookCodec.ReadAll(reader, back);

        Assert.Equal(sent, back);
    }

    [Fact]
    public void AFrameCutShortAnywhereIsRefused()
    {
        var whole = Frame(writer => PlayerLookCodec.Write(writer, Dressed));
        for (var length = 1; length < whole.Length; length++)
        {
            using var reader = ReaderOf(whole[..length]);
            Assert.ThrowsAny<IOException>(() => PlayerLookCodec.Read(reader));
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MaxValue)]
    public void ACountTheFrameDoesNotHoldIsRefused(int count)
    {
        using var reader = ReaderOf(Frame(writer =>
        {
            writer.Write(count).Write(1);
            PlayerLookCodec.Write(writer, Dressed);
        }));

        var refusal = Record.Exception(() => PlayerLookCodec.ReadAll(reader, []));

        // The two a server drops the sender for and a client leaves the server for
        Assert.True(refusal is InvalidDataException or EndOfStreamException);
    }
}

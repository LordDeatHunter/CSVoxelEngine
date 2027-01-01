using System.Collections.Generic;
using System.IO;
using VoxelEngine.Networking;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The waystone messages on the wire.</summary>
public sealed class WaystoneNetCodecTests
{
    private static PacketReader ReaderOf(PacketWriter writer, NetMessage message)
    {
        var reader = new PacketReader(writer.ToArray());
        Assert.Equal(message, reader.Message);
        return reader;
    }

    [Fact]
    public void RowsRoundTripEveryField()
    {
        var rows = new List<WaystoneNetRow>
        {
            new(10, 64, -3, "Kafuziro", Lost: false, MayRename: true),
            new(-200, -400, 7, "Hell gate", Lost: true, MayRename: false),
        };
        using var writer = new PacketWriter(NetMessage.WaystoneRows);
        WaystoneNetCodec.WriteRows(writer, rows);
        using var reader = ReaderOf(writer, NetMessage.WaystoneRows);

        var back = new List<WaystoneNetRow> { new(1, 1, 1, "stale", false, false) };
        WaystoneNetCodec.ReadRows(reader, back);

        Assert.Equal(rows, back);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(WaystoneNetCodec.MaxRows + 1)]
    public void ARowCountOutOfRangeIsAMalformedFrame(int count)
    {
        using var writer = new PacketWriter(NetMessage.WaystoneRows);
        writer.Write(count);
        using var reader = ReaderOf(writer, NetMessage.WaystoneRows);

        Assert.Throws<InvalidDataException>(() => WaystoneNetCodec.ReadRows(reader, []));
    }
}

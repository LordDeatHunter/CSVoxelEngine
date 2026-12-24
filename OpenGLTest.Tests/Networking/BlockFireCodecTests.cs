using System.Collections.Generic;
using System.IO;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Fire;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The block fire frame (<see cref="BlockFireCodec"/>): what is written is what is read, a list longer than
/// one frame holds goes out in parts, and a frame that lies about itself is refused.</summary>
public sealed class BlockFireCodecTests
{
    private static List<FireChange> RoundTrip(IReadOnlyList<FireChange> changes, int start, out int written)
    {
        using var writer = new PacketWriter(NetMessage.BlockFire);
        written = BlockFireCodec.Write(writer, changes, start);
        using var reader = Open(writer);
        var read = new List<FireChange>();
        BlockFireCodec.Read(reader, read);
        return read;
    }

    // The frame as its receiver holds it: the message read, the body next
    private static PacketReader Open(PacketWriter writer)
    {
        var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.BlockFire, reader.Message);
        return reader;
    }

    [Fact]
    public void AStartASparkAndEveryKindOfEndComeBackAsWritten()
    {
        List<FireChange> sent =
        [
            new(1, -40, 3, new BurningCell { Elapsed = 2.5f, Duration = 31f }, FireEnd.Gone),
            new(-7, 200, 9, new BurningCell { Elapsed = 0f, Duration = 3.5f, Face = 4 }, FireEnd.Gone),
            new(1, 2, 3, null, FireEnd.Burnt),
            new(4, 5, 6, null, FireEnd.Doused),
            new(7, 8, 9, null, FireEnd.Gone),
        ];

        var read = RoundTrip(sent, 0, out var written);

        Assert.Equal(sent.Count, written);
        Assert.Equal(sent.Count, read.Count);
        for (var i = 0; i < sent.Count; i++)
        {
            Assert.Equal((sent[i].X, sent[i].Y, sent[i].Z), (read[i].X, read[i].Y, read[i].Z));
            Assert.Equal(sent[i].Cell == null, read[i].Cell == null);
            if (sent[i].Cell is not { } cell)
            {
                Assert.Equal(sent[i].End, read[i].End);
                continue;
            }
            Assert.Equal((cell.Elapsed, cell.Duration, cell.IsSpark, cell.Face),
                (read[i].Cell!.Elapsed, read[i].Cell!.Duration, read[i].Cell!.IsSpark, read[i].Cell!.Face));
        }
    }

    [Fact]
    public void ALongListGoesOutInFramesThatTogetherHoldEveryChangeOnce()
    {
        var sent = new List<FireChange>();
        for (var i = 0; i < BlockFireCodec.MaxChanges + 10; i++) sent.Add(new FireChange(i, 0, 0, null, FireEnd.Burnt));

        var seen = new List<int>();
        for (var start = 0; start < sent.Count;)
        {
            var read = RoundTrip(sent, start, out var written);
            Assert.InRange(written, 1, BlockFireCodec.MaxChanges);
            start += written;
            seen.AddRange(read.ConvertAll(change => change.X));
        }

        Assert.Equal(sent.ConvertAll(change => change.X), seen);
    }

    [Theory]
    [InlineData(float.NaN, 10f, (byte)255)]
    [InlineData(-1f, 10f, (byte)255)]
    [InlineData(1f, 0f, (byte)255)]
    [InlineData(1f, float.PositiveInfinity, (byte)255)]
    [InlineData(1f, 10f, (byte)17)]
    public void AFrameWithAnImpossibleFireIsRefused(float elapsed, float duration, byte face)
    {
        using var writer = new PacketWriter(NetMessage.BlockFire);
        BlockFireCodec.Write(writer, [new FireChange(0, 0, 0, new BurningCell { Elapsed = elapsed, Duration = duration, Face = face }, FireEnd.Gone)]);
        using var reader = Open(writer);
        Assert.Throws<InvalidDataException>(() => BlockFireCodec.Read(reader, []));
    }

    [Fact]
    public void AFrameClaimingMoreChangesThanOneHoldsIsRefused()
    {
        using var writer = new PacketWriter(NetMessage.BlockFire);
        writer.Write(BlockFireCodec.MaxChanges + 1);
        using var reader = Open(writer);
        Assert.Throws<InvalidDataException>(() => BlockFireCodec.Read(reader, []));
    }
}

using System.IO;
using VoxelEngine.Networking;
using VoxelEngine.Simulation.Dungeons.Readouts;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The wire form of what the dungeon strip says (<see cref="DungeonReadoutCodec"/>): every readout, and none, comes
/// back as sent; values no dungeon has are refused.</summary>
public sealed class DungeonReadoutCodecTests
{
    [Fact]
    public void EveryReadoutRoundTrips()
    {
        DungeonReadout?[] sent =
        [
            null,
            new DungeonReadout("igloo", ""),
            new DungeonReadout("battle_tower", "Floor 2/5", new DungeonRow(DungeonPiece.Skeleton, 3, DungeonRow.MaxTotal),
                new DungeonRow(DungeonPiece.Chest, 0, 1), DungeonDoor.Locked, DungeonBoss.Slain, 0),
            new DungeonReadout("lost_garden", "Floor 1/4", Door: DungeonDoor.Open, Keys: 7),
        ];
        foreach (var readout in sent)
        {
            using var writer = new PacketWriter(NetMessage.DungeonReadout);
            DungeonReadoutCodec.Write(writer, readout);
            writer.Write(42);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.DungeonReadout, reader.Message);
            Assert.Equal(readout, DungeonReadoutCodec.Read(reader));
            Assert.Equal(42, reader.ReadInt());
        }
    }

    [Theory]
    [InlineData("", 0, 0, 1, 0, 0)]
    [InlineData("igloo", 200, 0, 1, 0, 0)]
    [InlineData("igloo", 0, 2, 1, 0, 0)]
    [InlineData("igloo", 0, 0, 1, 200, 0)]
    [InlineData("igloo", 0, 0, 1, 0, 200)]
    public void ValuesNoDungeonHasAreRefused(string theme, int piece, int done, int total, int door, int boss)
    {
        using var writer = new PacketWriter(NetMessage.DungeonReadout);
        writer.Write(true);
        writer.Write(theme);
        writer.Write("");
        for (var row = 0; row < 2; row++)
        {
            writer.Write((byte)piece);
            writer.Write((byte)done);
            writer.Write((byte)total);
        }
        writer.Write((byte)door);
        writer.Write((byte)boss);
        writer.Write((byte)0);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.DungeonReadout, reader.Message);
        Assert.Throws<InvalidDataException>(() => DungeonReadoutCodec.Read(reader));
    }
}

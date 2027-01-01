using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Networking;

/// <summary>The stations a server runs reach its clients whole.</summary>
public sealed class StationNetCodecTests
{
    public StationNetCodecTests() => TestContent.EnsureLoaded();

    private static ushort Mudball => ContentRegistry.RequireItem("mudball").Id;
    private static ushort MalachiteChunk => ContentRegistry.RequireItem("malachite_ore").Id;
    private static Item Coal => ContentRegistry.RequireItem("coal");
    private static BlockType Kiln => ContentRegistry.RequireBlock("mud_brick_kiln");
    private static byte Copper => ContentRegistry.MoltenMaterialByName("copper")!.Id;
    private static byte Tin => ContentRegistry.MoltenMaterialByName("tin")!.Id;

    private sealed record Stations(CampfireManager Campfires, QuernManager Querns, KilnManager Kilns,
        CastingManager Casting)
    {
        public static Stations Empty() => new(new CampfireManager(), new QuernManager(), new KilnManager(),
            new CastingManager());
    }

    private static Stations RoundTrip(Stations from, Stations into)
    {
        using var writer = new PacketWriter(NetMessage.StationState);
        StationNetCodec.Write(writer, from.Campfires, from.Querns, from.Kilns, from.Casting);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        StationNetCodec.Read(reader, into.Campfires, into.Querns, into.Kilns, into.Casting);
        return into;
    }

    private static Stations Running()
    {
        var server = Stations.Empty();
        Assert.True(server.Campfires.Ignite(1, 2, 3));
        Assert.True(server.Campfires.TryPlaceFood(1, 2, 3, Mudball));
        Assert.True(server.Querns.TryInsert(5, 2, 3, MalachiteChunk));
        server.Querns.StartSpin(5, 2, 3);
        server.Kilns.Ensure(new Vector3(8, 2, 3), 2, Kiln.Id);
        Assert.True(server.Kilns.TryAddFuel(new Vector3(8, 2, 3), Coal));
        Assert.True(server.Kilns.Ignite(new Vector3(8, 2, 3)));
        // A mixed vessel, so every metal in it has to reach the mirror
        Assert.True(server.Kilns.TryPlaceCrucible(new Vector3(8, 2, 3), ContentRegistry.RequireItem("crucible").Id,
            new CrucibleComponent([new CrucibleMetal(Copper, 200, 100), new CrucibleMetal(Tin, 0, 100)], MalachiteChunk)));

        var moldId = ContentRegistry.RequireBlock("fired_mold_pickaxe").Id;
        var inventory = Inventory.Empty();
        var stack = CrucibleInventory.Add(inventory, ContentRegistry.RequireItem("crucible").Id,
            new CrucibleComponent(Copper, 500, 0));
        Assert.NotNull(stack);
        Assert.True(server.Casting.TryStartPour(new Vector3(12, 2, 3), moldId, stack!));
        // Running, as an Update leaves a pour whose button is held on the mold (no world here to aim at)
        server.Casting.StateAt(12, 2, 3)!.Flowing = true;
        return server;
    }

    [Fact]
    public void AMirrorShowsExactlyTheStationsTheServerRuns()
    {
        var server = Running();
        var client = RoundTrip(server, Stations.Empty());

        Assert.Equal(server.Campfires.LitCells, client.Campfires.LitCells);
        Assert.Equal(server.Campfires.CookingView().ToList(), client.Campfires.CookingView().ToList());
        Assert.Equal(server.Querns.QuernView().ToList(), client.Querns.QuernView().ToList());
        Assert.True(client.Querns.IsSpinning(5, 2, 3));
        Assert.Equal(server.Kilns.LitCells, client.Kilns.LitCells);
        var kiln = client.Kilns.StateAt(8, 2, 3);
        var original = server.Kilns.StateAt(8, 2, 3)!;
        Assert.NotNull(kiln);
        Assert.Equal(original.Facing, kiln!.Facing);
        Assert.Equal(original.Lit, kiln.Lit);
        Assert.Equal(original.Fuel, kiln.Fuel);
        Assert.Equal(original.Contents, kiln.Contents);
        Assert.Equal(server.Casting.CastingView().ToList(), client.Casting.CastingView().ToList());
    }

    [Fact]
    public void ALaterSnapshotReplacesWhatAnEarlierOneLeft()
    {
        var client = RoundTrip(Running(), Stations.Empty());
        Assert.NotEmpty(client.Campfires.LitCells);

        // Every station on the server went away: the next snapshot clears the mirror
        RoundTrip(Stations.Empty(), client);
        Assert.Empty(client.Campfires.LitCells);
        Assert.Empty(client.Kilns.LitCells);
    }

    [Theory]
    [InlineData(CrucibleComponent.MaxMetals + 1, 1, 1, 0)] // too many metals
    [InlineData(1, 0, 1, 0)]                               // a metal without a material
    [InlineData(1, 1, -1, 0)]                              // a negative amount
    [InlineData(2, 1, 1, 0)]                               // the same material twice
    public void AMalformedCrucibleIsRefused(int count, int material, int molten, int pending)
    {
        using var writer = new PacketWriter(NetMessage.StationState);
        writer.Write((byte)count);
        for (var i = 0; i < count; i++)
        {
            writer.Write((byte)material);
            writer.Write(molten);
            writer.Write(pending);
        }
        writer.WriteId(BlockType.Air);
        using var reader = new PacketReader(writer.ToArray());
        _ = reader.Message;
        Assert.Throws<InvalidDataException>(() => StationNetCodec.ReadCrucible(reader));
    }

    [Fact]
    public void AKilnWhoseCrucibleNamesAnIdPastTheLoadedContentIsRefused()
    {
        Assert.True(BlockTables.IdCount <= ushort.MaxValue, "the loaded content fills every id the id type holds");
        var server = Stations.Empty();
        server.Kilns.Ensure(new Vector3(8, 2, 3), 2, Kiln.Id);
        Assert.True(server.Kilns.TryPlaceCrucible(new Vector3(8, 2, 3), ContentRegistry.RequireItem("crucible").Id,
            new CrucibleComponent(Copper, 200, 100, (ushort)BlockTables.IdCount)));

        Assert.Throws<InvalidDataException>(() => RoundTrip(server, Stations.Empty()));
    }

    [Fact]
    public void AMalformedSnapshotIsRefused()
    {
        using var writer = new PacketWriter(NetMessage.StationState);
        writer.Write(StationNetCodec.MaxEntries + 1);
        using var reader = new PacketReader(writer.ToArray());
        _ = reader.Message;
        var client = Stations.Empty();
        Assert.Throws<InvalidDataException>(() =>
            StationNetCodec.Read(reader, client.Campfires, client.Querns, client.Kilns, client.Casting));
    }

    [Fact]
    public void TheTowerLocksRoundTripThroughTheStationFrame()
    {
        var server = new TowerManager(null, (_, _) => null);
        var record = server.Track(TowerRecord.Build((2, -1), 40, -20, 9,
        [
            (10, 18, new[] { (38, 11, -20), (42, 11, -20) }, new[] { (40, 13, -24) }),
            (18, 26, new[] { (38, 19, -20) }, new[] { (40, 21, -24) }),
        ], hasSite: false));
        record.Floors[0].Piles[0].Raised = true;
        record.Floors[0].PilesLeft = record.Floors[0].CountPilesLeft();
        record.Floors[0].Alive = 3;
        record.Floors[1].PilesLeft = record.Floors[1].CountPilesLeft();
        record.AltarState = TowerAltarState.Ritual;
        var second = server.Track(TowerRecord.Build((-4, 7), -300, 500, 12,
            [(60, 68, new[] { (-300, 61, 500) }, new[] { (-300, 63, 496) })], hasSite: false));
        second.Floors[0].DoorOpen = true;
        second.AltarState = TowerAltarState.Defeated;

        using var writer = new PacketWriter(NetMessage.StationState);
        server.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        var client = new TowerManager(null);
        client.ReadNet(reader);

        Assert.Equal(server.Records.Count, client.Records.Count);
        foreach (var sent in server.Records)
        {
            var mirror = client.RecordAt(sent.CenterX, sent.CenterZ);
            Assert.NotNull(mirror);
            Assert.Equal(sent.Key, mirror!.Key);
            Assert.Equal(sent.OuterRadius, mirror.OuterRadius);
            Assert.Equal(sent.Floors.Length, mirror.Floors.Length);
            Assert.Equal(sent.AltarState, mirror.AltarState);
            for (var k = 0; k < sent.Floors.Length; k++)
            {
                Assert.Equal(sent.Floors[k].BottomY, mirror.Floors[k].BottomY);
                Assert.Equal(sent.Floors[k].TopY, mirror.Floors[k].TopY);
                Assert.Equal(sent.Floors[k].PilesLeft, mirror.Floors[k].PilesLeft);
                Assert.Equal(sent.Floors[k].Alive, mirror.Floors[k].Alive);
                Assert.Equal(sent.Floors[k].DoorOpen, mirror.Floors[k].DoorOpen);
            }
        }

        // The mirror reads the same look-at lines as the server
        Assert.Equal(server.Detail(TowerPalette.DoorBlock, 40, 13, -24), client.Detail(TowerPalette.DoorBlock, 40, 13, -24));
        var spots = new List<Vector3>();
        var mirrored = new List<Vector3>();
        server.CollectPileSpots(spots);
        client.CollectPileSpots(mirrored);
        Assert.NotEmpty(spots);
        Assert.Equal(spots, mirrored);
        Assert.NotNull(client.Detail(TowerPalette.DoorBlock, 40, 13, -24));
        var (ax, ay, az) = record.AltarCell;
        Assert.Equal(server.Detail(TowerPalette.AltarBlock, ax, ay, az), client.Detail(TowerPalette.AltarBlock, ax, ay, az));

        // A later snapshot replaces the mirror whole
        using var empty = new PacketWriter(NetMessage.StationState);
        new TowerManager(null).WriteNet(empty);
        using var emptyReader = new PacketReader(empty.ToArray());
        Assert.Equal(NetMessage.StationState, emptyReader.Message);
        client.ReadNet(emptyReader);
        Assert.False(client.HasAny);
    }
}

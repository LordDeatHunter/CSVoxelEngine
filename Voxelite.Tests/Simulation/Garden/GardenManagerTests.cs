using System.IO;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Shrines;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden;

/// <summary>A Lost Garden's rules the way the world keeps them.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenManagerTests
{
    private static TowerBlockWriter Writer(ChunkManager chunks) =>
        new(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(), null);

    private static GardenManager Authoritative(out ChunkManager chunks)
    {
        chunks = new ChunkManager(null!);
        var gardens = new GardenManager(Writer(chunks));
        var pyramids = new PyramidManager(Writer(chunks), null);
        chunks.SiteLock = SiteLocks.Of(pyramids, gardens, new JungleShrineManager(Writer(chunks)), mirrored: false);
        chunks.ChestLock = SiteLocks.ChestsOf(new TowerManager(null), pyramids, gardens);
        return gardens;
    }

    private static ushort Id(string name) => ContentRegistry.RequireBlock(name).Id;

    // The cell a body stands in at the middle of a space
    private static (int X, int Y, int Z) MiddleOf(GardenSite site, GardenSpace space)
    {
        var (x, z) = site.ToWorld(space.Box.CenterU, space.Box.CenterV);
        return (x, space.FloorY + 1, z);
    }

    [Fact]
    public void Its_blocks_are_unbreakable_until_it_is_conquered_and_plain_blocks_never_are() => TestGardens.WithFirst(site =>
    {
        var gardens = Authoritative(out var chunks);
        var (x, y, z) = MiddleOf(site, site.Layout.HubOf(1));
        Assert.True(chunks.IsUnbreakableAt(Id("garden_earth"), x, y, z));
        Assert.False(chunks.IsUnbreakableAt(Id("garden_loose_earth"), x, y, z));
        // A garden block carried off is an ordinary one anywhere else, the open sky over the hill included
        Assert.False(chunks.IsUnbreakableAt(Id("garden_earth"), site.MaxX + 40, y, z));
        Assert.False(chunks.IsUnbreakableAt(Id("garden_earth"), x, site.TopY + 5, z));

        gardens.Conquer(gardens.Track(site));
        Assert.False(chunks.IsUnbreakableAt(Id("garden_earth"), x, y, z));
    });

    [Fact]
    public void What_a_player_placed_in_it_is_not_locked_until_the_garden_puts_something_of_its_own_there() => TestGardens.WithFirst(site =>
    {
        Authoritative(out var chunks);
        var turf = Id("garden_turf");
        var (x, y, z) = MiddleOf(site, site.Layout.HubOf(1));
        var at = new Vector3(x, y, z);
        chunks.ApplyStreamedChunk(VoxelCoords.ChunkPosOf(at), new ChunkSnapshot(new ushort[Chunk.BlockCount], null, playerPlaced: null));
        var chunk = chunks.ChunkAt(x, y, z)!;

        Assert.True(chunk.PlaceBlockAt(at, turf, chunks));
        Assert.False(chunks.IsUnbreakableAt(turf, x, y, z));
        Assert.True(chunk.RemoveBlockAt(at, chunks));

        // A block the garden writes into the same cell later is the garden's, and working it does not free it
        Assert.Equal(TowerWriteResult.Written, Writer(chunks).TryReplace(x, y, z, BlockType.Air, turf, 0));
        Assert.True(chunk.SetStateAt(at, 1, chunks));
        Assert.True(chunks.IsUnbreakableAt(turf, x, y, z));
        Assert.False(chunk.RemoveBlockAt(at, chunks));
    });

    [Fact]
    public void A_save_keeps_the_conquest() => TestGardens.WithFirst(site =>
    {
        var gardens = Authoritative(out _);
        gardens.Track(site);
        // A garden only visited needs no memory
        Assert.Null(gardens.Capture());
        gardens.Conquer(gardens.Track(site));

        var reloaded = Authoritative(out _);
        Assert.Equal(0, reloaded.Restore(gardens.Capture()));
        Assert.True(reloaded.IsConquered(site.Key));
        // An entry naming a cell without a garden, or no cell at all, is skipped, not fatal
        Assert.Equal(2, reloaded.Restore([new StationSaveData.GardenData { Cell = [site.CellX, site.CellZ, 7] }, new StationSaveData.GardenData()]));
    });

    [Fact]
    public void A_client_told_of_a_garden_answers_as_its_server_does() => TestGardens.WithFirst(site =>
    {
        var server = Authoritative(out _);
        var client = new GardenManager(null);
        var record = server.Track(site);
        var stone = Id("stone");
        var middle = MiddleOf(site, site.Layout.BossHall);

        Send(server, client);
        var mirrored = Assert.Single(client.Records).Site;
        Assert.Equal(site.Layout.Links, mirrored.Layout.Links);
        AssertSame();
        Assert.True(client.RefusesPlacing(middle.X, middle.Y, middle.Z, stone));

        server.Conquer(record);
        Send(server, client);
        AssertSame();
        Assert.False(client.IsLocked(middle.X, middle.Y, middle.Z));
        // Told again of a garden it knows, a client lays nothing out anew
        Assert.Same(mirrored, Assert.Single(client.Records).Site);

        void AssertSame()
        {
            foreach (var space in site.Layout.Spaces)
            {
                var (x, y, z) = MiddleOf(site, space);
                Assert.Equal(server.IsLocked(x, y, z), client.IsLocked(x, y, z));
                Assert.Equal(server.RefusesPlacing(x, y, z, stone), client.RefusesPlacing(x, y, z, stone));
            }
        }
    });

    [Fact]
    public void A_chest_behind_a_shut_gate_is_barred_until_every_gate_on_the_way_has_opened() => TestGardens.WithFirst(site =>
    {
        var server = Authoritative(out var chunks);
        var client = new GardenManager(null);
        var chest = Id("garden_chest");
        var treasury = MiddleOf(site, site.Layout.Treasury);
        StandChest(chunks, treasury, Id("garden_treasury_chest"));
        Assert.True(chunks.IsUnbreakableAt(Id("garden_treasury_chest"), treasury.X, treasury.Y, treasury.Z));

        var record = server.Track(site);
        var gate = site.Layout.SymbolGateOf(1);
        var (before, behind) = (MiddleOf(site, site.Layout.Spaces[gate.A]), MiddleOf(site, site.Layout.Spaces[gate.B]));
        Send(server, client);
        AssertSame();
        Assert.False(server.IsChestBarred(before.X, before.Y, before.Z));
        Assert.True(server.IsChestBarred(behind.X, behind.Y, behind.Z));
        StandChest(chunks, behind, chest);
        Assert.False(chunks.ChunkAt(behind.X, behind.Y, behind.Z)!
            .RemoveBlockAt(new Vector3(behind.X, behind.Y, behind.Z), chunks));

        foreach (var room in site.Layout.RoomsOf(1)) record.Progress.FinishRoom(room.Index);
        Assert.True(server.IsChestBarred(behind.X, behind.Y, behind.Z));
        Assert.True(record.Progress.TryOpenSymbolGate(1));
        Assert.False(server.IsChestBarred(behind.X, behind.Y, behind.Z));
        // The gates further down are still shut
        Assert.True(server.IsChestBarred(treasury.X, treasury.Y, treasury.Z));
        Send(server, client);
        AssertSame();

        server.Conquer(record);
        Assert.False(chunks.IsChestBarred(behind.X, behind.Y, behind.Z) || chunks.IsChestBarred(treasury.X, treasury.Y, treasury.Z));
        Assert.True(chunks.ChunkAt(behind.X, behind.Y, behind.Z)!
            .RemoveBlockAt(new Vector3(behind.X, behind.Y, behind.Z), chunks));

        void AssertSame()
        {
            foreach (var space in site.Layout.Spaces)
            {
                var (x, y, z) = MiddleOf(site, space);
                Assert.Equal(server.IsChestBarred(x, y, z), client.IsChestBarred(x, y, z));
            }
        }
    });

    // A chest as generation leaves it, alone in its chunk
    private static void StandChest(ChunkManager chunks, (int X, int Y, int Z) at, ushort chest)
    {
        chunks.ApplyStreamedChunk(VoxelCoords.ChunkPosOf(new Vector3(at.X, at.Y, at.Z)),
            new ChunkSnapshot(new ushort[Chunk.BlockCount], null, playerPlaced: null));
        var (x, y, z) = VoxelCoords.LocalOf(at.X, at.Y, at.Z);
        chunks.ChunkAt(at.X, at.Y, at.Z)!.SetBlockRaw(x, y, z, chest, ChestStates.Generated(0));
    }

    private static void Send(GardenManager server, GardenManager client)
    {
        using var writer = new PacketWriter(NetMessage.StationState);
        server.WriteNet(writer);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        client.ReadNet(reader);
    }

    [Theory]
    [InlineData(9, 1, true)]
    [InlineData(0, 9, true)]
    [InlineData(0, 1, false)]
    public void A_client_refuses_a_garden_no_world_can_hold(int set, byte facing, bool inTheSky)
    {
        TestContent.EnsureLoaded();
        using var writer = new PacketWriter(NetMessage.StationState);
        writer.Write(1);
        StationNetCodec.WriteCell(writer, 0, set, 0);
        StationNetCodec.WriteCell(writer, 0, inTheSky ? WorldGenerationConfig.SkyIslandBottomY + 80 : 0, 0);
        writer.Write(facing);
        writer.Write(1);
        writer.Write(1);
        writer.Write(false);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.StationState, reader.Message);
        Assert.Throws<InvalidDataException>(() => new GardenManager(null).ReadNet(reader));
    }

    [Fact]
    public void Coming_near_tracks_a_garden_and_a_command_conquers_it_once() => TestGardens.WithFirst(site =>
    {
        var gardens = Authoritative(out _);
        gardens.Update(1f, [new StubTarget(new Vector3(site.CenterX + 4000f, site.BaseY, site.CenterZ))]);
        Assert.DoesNotContain(gardens.Records, r => r.Key == site.Key);

        var (x, z) = site.Mouth;
        gardens.Update(GardenConfig.ScanSeconds, [new StubTarget(new Vector3(x + 0.5f, site.BaseY + 2f, z + 0.5f))]);
        Assert.Contains(gardens.Records, r => r.Key == site.Key);

        GardenRecord? raised = null;
        gardens.Conquered += r => raised = r;
        Assert.True(gardens.TryConquerNear(new Vector3(x, site.BaseY, z)));
        Assert.Equal(site.Key, raised!.Key);
        Assert.False(gardens.TryConquerNear(new Vector3(x, site.BaseY, z)));
    });
}

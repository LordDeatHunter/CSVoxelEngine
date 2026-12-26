using System;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Pyramids;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Pyramids;

/// <summary>
/// A pyramid's conquest, the way the world keeps it: its site-locked bricks are unbreakable until its pharaoh falls and
/// mineable after (both halves of a sarcophagus with them), its treasury's chest is out of bounds as long, the conquest and what it woke survive a save, and a client mirrors the conquest from the wire.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PyramidManagerTests
{
    private static void InDynamicWorld(Action<PyramidSite> test)
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            TestContent.EnsureLoaded();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            test(FirstSite());
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    // The nearest real pyramid of the default seed, found the way the world finds them
    private static PyramidSite FirstSite()
    {
        for (var r = 0; r <= 12; r++)
        for (var cx = -r; cx <= r; cx++)
        for (var cz = -r; cz <= r; cz++)
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == r && PyramidPlacement.TryGetSite(cx, cz, out var site))
                return site;
        throw new InvalidOperationException("no pyramid near the origin of the default seed");
    }

    private static PyramidManager Authoritative(out ChunkManager chunks)
    {
        chunks = new ChunkManager(null!);
        var writer = new TowerBlockWriter(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(),
            null);
        var pyramids = new PyramidManager(writer, null);
        chunks.SiteLock = pyramids.IsLocked;
        chunks.ChestLock = SiteLocks.ChestsOf(new TowerManager(null), pyramids, new GardenManager(null));
        return pyramids;
    }

    [Fact]
    public void Its_bricks_are_unbreakable_until_its_pharaoh_falls_and_plain_blocks_never_are() => InDynamicWorld(site =>
    {
        var pyramids = Authoritative(out var chunks);
        var bricks = ContentRegistry.RequireBlock("pyramid_bricks").Id;
        var sand = ContentRegistry.RequireBlock("sand").Id;
        var (x, y, z) = (site.CenterX, site.BaseY + 1, site.CenterZ);
        var record = pyramids.Track(site);

        Assert.True(chunks.IsUnbreakableAt(bricks, x, y, z));
        Assert.False(chunks.IsUnbreakableAt(sand, x, y, z));
        // Outside every pyramid a stray brick (one a player carried off a conquered pyramid) is ordinary
        Assert.False(chunks.IsUnbreakableAt(bricks, site.CenterX + site.Reach + 40, y, z));

        pyramids.Conquer(record);
        Assert.False(chunks.IsUnbreakableAt(bricks, x, y, z));
    });

    [Fact]
    public void Both_halves_of_every_sarcophagus_are_locked_until_its_pharaoh_falls() => InDynamicWorld(site =>
    {
        var pyramids = Authoritative(out var chunks);
        var head = ContentRegistry.RequireBlock("sarcophagus");
        var record = pyramids.Track(site);
        Assert.NotEmpty(site.Features.Coffins);

        bool Locked(PyramidCoffin coffin) =>
            chunks.IsUnbreakableAt(head.Id, coffin.Head.X, coffin.Head.Y, coffin.Head.Z)
            && chunks.IsUnbreakableAt(head.SideHalfId, coffin.Foot.X, coffin.Foot.Y, coffin.Foot.Z);
        Assert.All(site.Features.Coffins, coffin => Assert.True(Locked(coffin)));

        pyramids.Conquer(record);
        Assert.All(site.Features.Coffins, coffin =>
        {
            Assert.False(chunks.IsUnbreakableAt(head.Id, coffin.Head.X, coffin.Head.Y, coffin.Head.Z));
            Assert.False(chunks.IsUnbreakableAt(head.SideHalfId, coffin.Foot.X, coffin.Foot.Y, coffin.Foot.Z));
        });
    });

    [Fact]
    public void Only_the_treasurys_chest_is_barred_until_its_pharaoh_falls() => InDynamicWorld(site =>
    {
        var pyramids = Authoritative(out var chunks);
        var record = pyramids.Track(site);
        var (x, y, z) = (site.CenterX, site.BaseY + 1, site.CenterZ);
        chunks.ApplyStreamedChunk(VoxelCoords.ChunkPosOf(new Vector3(x, y, z)),
            new ChunkSnapshot(new ushort[Chunk.BlockCount], null, playerPlaced: null));

        Assert.True(IsBarred(PyramidPalette.TreasuryTier));
        Assert.False(IsBarred(PyramidPalette.TombTier) || IsBarred(PyramidPalette.RewardTier));
        pyramids.Conquer(record);
        Assert.False(IsBarred(PyramidPalette.TreasuryTier));

        bool IsBarred(int tier)
        {
            var (lx, ly, lz) = VoxelCoords.LocalOf(x, y, z);
            chunks.ChunkAt(x, y, z)!.SetBlockRaw(lx, ly, lz, PyramidPalette.Chest, ChestStates.Generated(tier));
            Assert.Equal(chunks.IsChestBarred(x, y, z), chunks.IsUnbreakableAt(PyramidPalette.Chest, x, y, z));
            return chunks.IsChestBarred(x, y, z);
        }
    });

    [Fact]
    public void A_save_keeps_the_conquest_and_the_risen_and_the_sprung() => InDynamicWorld(site =>
    {
        var pyramids = Authoritative(out _);
        var record = pyramids.Track(site);
        record.Risen.Add(0);
        record.Sprung.Add(site.Layout.Rooms.Count - 1);
        pyramids.Conquer(record);

        var reloaded = Authoritative(out _);
        Assert.Equal(0, reloaded.Restore(pyramids.Capture()));
        Assert.True(reloaded.IsConquered(site.Key));
        Assert.False(reloaded.IsLocked(site.CenterX, site.BaseY + 1, site.CenterZ));
        var again = Assert.Single(reloaded.Records);
        Assert.Equal(record.Risen, again.Risen);
        Assert.Equal(record.Sprung, again.Sprung);

        // A save naming a cell with no pyramid is skipped, not fatal
        Assert.Equal(1, reloaded.Restore([new StationSaveData.PyramidData { Cell = [9999, 9999] }]));
    });

    [Fact]
    public void A_client_mirrors_the_conquest_and_refuses_a_malformed_box() => InDynamicWorld(site =>
    {
        var server = Authoritative(out _);
        var client = new PyramidManager(null, null);
        var (x, y, z) = (site.CenterX, site.BaseY + 1, site.CenterZ);
        Assert.True(client.IsLocked(x, y, z));

        server.Conquer(server.Track(site));
        using (var writer = new PacketWriter(NetMessage.StationState))
        {
            server.WriteNet(writer);
            using var reader = new PacketReader(writer.ToArray());
            Assert.Equal(NetMessage.StationState, reader.Message);
            client.ReadNet(reader);
        }
        Assert.False(client.IsLocked(x, y, z));
        Assert.True(client.IsLocked(site.CenterX + site.Reach + 40, y, z));

        using var bad = new PacketWriter(NetMessage.StationState);
        bad.Write(1);
        StationNetCodec.WriteCell(bad, 10, 10, 10);
        StationNetCodec.WriteCell(bad, 0, 0, 0);
        using var badReader = new PacketReader(bad.ToArray());
        Assert.Equal(NetMessage.StationState, badReader.Message);
        Assert.Throws<System.IO.InvalidDataException>(() => client.ReadNet(badReader));
    });
}

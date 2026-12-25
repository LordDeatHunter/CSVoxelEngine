using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.WorldGen.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The sarcophagus: one block two cells long whose foot half lies behind its head, away from the player who sets it
/// down (or the head moves toward them when only that is free); breaking either half takes both and drops one, also
/// across a chunk border; the two are locked as one; and a world from before, holding two loose head halves end to
/// end, is joined into one coffin.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SarcophagusTests : IDisposable
{
    private SupportTestWorld? _world;

    public SarcophagusTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose()
    {
        _world?.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static BlockType Coffin => ContentRegistry.RequireBlock("sarcophagus");

    // Places a sarcophagus on the floor at (x, z) looking along the given face's normal; returns the aimed cell
    private (int X, int Y, int Z) PlaceLooking(int x, int z, int face, out bool placed)
    {
        _world!.Player.Context.ViewDirection = Chunk.CubeFaces[face].normal;
        placed = _world.Place(Coffin.Id, new Vector3(x, _world.Top, z), Vector3.UnitY);
        return (x, _world.Top + 1, z);
    }

    private int CoffinDrops => _world!.World.Drops.CountOf(Coffin.Id);

    [Fact]
    public void ItLiesLengthwiseAwayFromThePlacerWhateverWayTheyLook()
    {
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top, 8);
        for (var face = 0; face < 4; face++)
        {
            var (x, y, z) = PlaceLooking(2 + 3 * face, 12, face, out var placed);
            Assert.True(placed);
            var away = new Vector3(x, y, z) + Chunk.CubeFaces[face].normal;
            var (ax, az) = ((int)away.X, (int)away.Z);
            Assert.Equal(Coffin.Id, _world.IdAt(x, y, z));
            Assert.Equal(Coffin.SideHalfId, _world.IdAt(ax, y, az));
            Assert.Equal(_world.StateAt(x, y, z), _world.StateAt(ax, y, az));
            // Either half names the whole coffin and finds the other
            Assert.Equal(Coffin.Id, WholeBlock.IdAt(_world.Manager, ax, y, az, out _));
            Assert.True(TallBlock.TryGetPartner(Coffin.SideHalfId, _world.StateAt(ax, y, az), away, out var head, out var headId));
            Assert.Equal((new Vector3(x, y, z), Coffin.Id), (head, headId));
        }
    }

    [Fact]
    public void WithNoRoomBehindTheHeadMovesTowardThePlacerAndWithNoRoomAtAllNothingIsPlacedOrSpent()
    {
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top, 8);
        // Looking south (+Z): the cell behind the aimed one is blocked, the one before it free
        _world.Set(2, _world.Top + 1, 13, _world.Stone);
        var (x, y, z) = PlaceLooking(2, 12, 1, out var placed);
        Assert.True(placed);
        Assert.Equal(Coffin.SideHalfId, _world.IdAt(x, y, z));
        Assert.Equal(Coffin.Id, _world.IdAt(x, y, z - 1));

        _world.Set(5, _world.Top + 1, 11, _world.Stone);
        _world.Set(5, _world.Top + 1, 13, _world.Stone);
        var held = _world.Player.Inventory.CountFor(Coffin.Id);
        PlaceLooking(5, 12, 1, out placed);
        Assert.False(placed);
        Assert.Equal(BlockType.Air, _world.IdAt(5, _world.Top + 1, 12));
        Assert.Equal(held + 1, _world.Player.Inventory.CountFor(Coffin.Id));
    }

    [Fact]
    public void BreakingEitherHalfTakesTheWholeAndDropsOneAlsoAcrossAChunkBorder()
    {
        _world = new SupportTestWorld();
        // Looking east (+X) from the last cell of one chunk: the foot half lies in the next chunk
        var border = Chunk.Size - 1;
        _world.Load(border, _world.Top, 8);
        _world.Load(border + 1, _world.Top, 8);
        foreach (var footFirst in new[] { true, false })
        {
            var (x, y, z) = PlaceLooking(border, footFirst ? 4 : 10, 3, out var placed);
            Assert.True(placed);
            Assert.NotEqual(VoxelCoords.ChunkPosOf(x, y, z), VoxelCoords.ChunkPosOf(x + 1, y, z));
            Assert.Equal((Coffin.Id, Coffin.SideHalfId), (_world.IdAt(x, y, z), _world.IdAt(x + 1, y, z)));

            var (coffins, all) = (CoffinDrops, _world.World.Drops.Count);
            Assert.True(_world.Break(footFirst ? x + 1 : x, y, z));
            Assert.Equal((BlockType.Air, BlockType.Air), (_world.IdAt(x, y, z), _world.IdAt(x + 1, y, z)));
            Assert.Equal(coffins + 1, CoffinDrops);
            Assert.Equal(all + 1, _world.World.Drops.Count);
        }
    }

    [Fact]
    public void ALockOnEitherHalfHoldsTheWholeAndItBreaksOnceTheLockIsGone()
    {
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top, 8);
        var (x, y, z) = PlaceLooking(4, 4, 1, out var placed);
        Assert.True(placed);
        var locked = (X: x, Z: z);
        _world.Manager.SiteLock = (cx, _, cz) => (cx, cz) == locked;
        // What a player set down is theirs to take, on whichever side of the lock it lies
        foreach (var half in new[] { z, z + 1 })
            Assert.False(_world.Manager.IsUnbreakableAt(_world.IdAt(x, y, half), x, y, half));
        // From here on it stands for one the pyramid was built with
        _world.Manager.UnmarkPlayerPlaced(x, y, z);
        _world.Manager.UnmarkPlayerPlaced(x, y, z + 1);

        // The lock holds one cell at a time: whichever it is, neither half comes loose
        foreach (var lockedZ in new[] { z, z + 1 })
        {
            locked = (x, lockedZ);
            foreach (var hitZ in new[] { z, z + 1 })
            {
                Assert.True(_world.Manager.IsUnbreakableAt(_world.IdAt(x, y, hitZ), x, y, hitZ));
                Assert.False(_world.Break(x, y, hitZ));
            }
            Assert.Equal((Coffin.Id, Coffin.SideHalfId), (_world.IdAt(x, y, z), _world.IdAt(x, y, z + 1)));
        }

        locked = (int.MinValue, int.MinValue);
        Assert.True(_world.Break(x, y, z + 1));
        Assert.Equal((BlockType.Air, BlockType.Air), (_world.IdAt(x, y, z), _world.IdAt(x, y, z + 1)));
    }

    [Fact]
    public void AWorldFromBeforeHoldingTwoLooseHalvesIsJoinedIntoOneCoffinThatDropsOnce()
    {
        _world = new SupportTestWorld();
        // A pyramid moved so that one of its sarcophagi lies on the loaded plateau
        var probe = new PyramidSite(0, 0, 0, 0, _world.Top, PyramidConfig.MinHalfWidth, 0, 0, 0x5A5Aul);
        var first = probe.Features.Coffins[0];
        var site = new PyramidSite(0, 0, 8 - first.Head.X, 8 - first.Head.Z, _world.Top + 1 - first.Head.Y + _world.Top,
            PyramidConfig.MinHalfWidth, 0, 0, 0x5A5Aul);
        var coffin = site.Features.Coffins[0];
        var (head, foot) = (coffin.Head, coffin.Foot);
        _world.Load(head.X, head.Y, head.Z);
        _world.Load(foot.X, foot.Y, foot.Z);

        // The way such a world generated it: two sarcophagus blocks end to end, facing away from each other
        _world.Set(head.X, head.Y, head.Z, Coffin.Id, coffin.State);
        _world.Set(foot.X, foot.Y, foot.Z, Coffin.Id, (byte)(coffin.State ^ 1));
        var pyramids = _world.World.Pyramids;
        var record = pyramids.Track(site);
        pyramids.JoinLooseHalves(record, _world.Manager);
        Assert.Equal((Coffin.Id, coffin.State), (_world.IdAt(head.X, head.Y, head.Z), _world.StateAt(head.X, head.Y, head.Z)));
        Assert.Equal((Coffin.SideHalfId, coffin.State), (_world.IdAt(foot.X, foot.Y, foot.Z), _world.StateAt(foot.X, foot.Y, foot.Z)));

        // One coffin from then on
        var coffins = CoffinDrops;
        Assert.True(_world.Break(foot.X, foot.Y, foot.Z));
        Assert.Equal(BlockType.Air, _world.IdAt(head.X, head.Y, head.Z));
        Assert.Equal(coffins + 1, CoffinDrops);

        // A coffin a player set down since, its head where the old foot was, is not taken for a loose half
        _world.Set(foot.X, foot.Y, foot.Z, Coffin.Id, (byte)(coffin.State ^ 1));
        record.CoffinsToJoin = null;
        pyramids.JoinLooseHalves(record, _world.Manager);
        Assert.Equal(Coffin.Id, _world.IdAt(foot.X, foot.Y, foot.Z));
    }
}

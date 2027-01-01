using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.Networking;
using VoxelEngine.Player;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A Lost Garden's waterfall over a loopback server: a client's right-click takes the petrified key off its pedestal, the
/// key lands in that client's own inventory, and thrown into the water it is used up, finishes the room for everybody and
/// gives the floor its small key, opening no gate.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenWaterfallServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    [Fact]
    public void AClientsKeyThrownIntoTheWaterGivesTheFloorItsKeyForEverybody()
    {
        var alice = _server.Connect("Alice");
        var bob = _server.Connect("Bob");
        Assert.True(_server.Server.TryGetPlayer(alice.Server!.Value.PlayerId, out var player));
        Assert.True(_server.Server.TryGetPlayer(bob.Server!.Value.PlayerId, out var friend));
        var (px, _, pz) = player.Position.BlockCell();
        // Out of reach of what Alice is about to pick up
        friend.Position += new Vector3(0f, 0f, 30f);

        // The pedestal stands two blocks from the player
        var (site, room) = GardenWithPedestalAt(px + 2, pz);
        var progress = _server.World.Landmarks.Gardens.Track(site).Progress;
        var pedestal = room.Pieces[Waterfall.PedestalPiece][0];
        WaitFor(site, pedestal);
        Lay(site, pedestal);
        var (x, z) = site.ToWorld(pedestal.U, pedestal.V);
        var target = new Vector3(x, pedestal.Y, z);
        _server.Send(alice, WorldIntent.Use(player.Position,
            Vector3.Normalize(target + new Vector3(0.5f, 0.4f, 0.5f) - player.Position), target));
        _server.TickUntil(() => _server.World.GetChunkManager().TryGetCell(x, pedestal.Y, z, out _, out var stage)
                                && stage == WaterfallBlocks.KeyGone, "the pedestal kept its key");
        _server.TickUntil(() => _server.World.Drops.Any(d => d.BlockId == WaterfallBlocks.KeyItem)
                                || player.Inventory.CountFor(WaterfallBlocks.KeyItem) > 0, "no key came off the pedestal");
        // Up to wherever it rolled
        _server.TickUntil(() =>
        {
            if (_server.World.Drops.FirstOrDefault(d => d.BlockId == WaterfallBlocks.KeyItem) is { } drop)
                player.Position = drop.Position + Vector3.UnitY * DropManager.CollectHeightOffset;
            return player.Inventory.CountFor(WaterfallBlocks.KeyItem) > 0;
        }, "nobody could pick the key up");

        // Before the pool, looking down into it
        var pool = room.KeyOver!.Value;
        var (poolX, poolZ) = site.ToWorld(pool.U, pool.V);
        player.Position = new Vector3(poolX + 0.5f, pool.Y + 1f + Camera.EyeHeight, poolZ + 0.5f);
        player.Pitch = -89f;
        WaitFor(site, pool);
        foreach (var cell in room.Pieces[Waterfall.WaterPiece]) Lay(site, cell);
        // Picked up, it may be in hand already, and equipping it again would put it away
        if (player.Inventory.SelectedBlockId != WaterfallBlocks.KeyItem)
            player.Inventory.EquipStackable(player.Inventory.SelectedIndex, WaterfallBlocks.KeyItem);
        _server.Send(alice, InventoryIntent.Drop(wholeStack: false));
        _server.TickUntil(() => player.Inventory.CountFor(WaterfallBlocks.KeyItem) == 0, "the key was never thrown");
        _server.TickUntil(() => new[] { alice, bob }.All(client => _server.InboxOf(client).Puzzles.Exists(p =>
            p.Room == room.Room.Index && p.State[0] == 1)), "the solved room was not told to everybody");
        Assert.DoesNotContain(_server.World.Drops, d => d.BlockId == WaterfallBlocks.KeyItem);
        Assert.Equal(0, player.Inventory.CountFor(WaterfallBlocks.KeyItem));
        // The small key floats over the pool; at its edge the thrower takes it, and no key gate opened by itself
        player.Position = GardenKeys.SpotOf(site, room.Room);
        _server.TickUntil(() => progress.KeysOn(room.Room.Floor) == 1, "the restored key never reached the floor's ring");
        Assert.DoesNotContain(site.Layout.Links, l => l.Kind == GardenGateKind.Key && progress.HasOpened(l.Index));

        var carol = _server.Connect("Carol");
        _server.TickUntil(() => _server.InboxOf(carol).Puzzles.Exists(p => p.Room == room.Room.Index && p.State[0] == 1),
            "a player who joined later was not told of the solved room");
    }

    private void WaitFor(GardenSite site, GardenCell cell)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        var chunks = _server.World.GetChunkManager();
        _server.TickUntil(() => chunks.TryGetCell(x - 4, cell.Y, z - 4, out _, out _) && chunks.TryGetCell(x + 4, cell.Y, z + 4, out _, out _)
                                && chunks.TryGetCell(x - 4, cell.Y, z + 4, out _, out _) && chunks.TryGetCell(x + 4, cell.Y, z - 4, out _, out _),
            "the floor round the player never loaded");
    }

    private void Lay(GardenSite site, GardenCell cell)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        Assert.True(site.Furniture.TryGetCell(cell.U, cell.Y, cell.V, out var laid));
        _server.SetCell(x, cell.Y, z, StructureCell.BlockOf(laid));
    }

    // A garden with a waterfall on its ground floor whose pedestal stands in the column
    private (GardenSite Site, GardenPuzzleRoom Room) GardenWithPedestalAt(int x, int z)
    {
        for (var i = 0; i < 400; i++)
        {
            var hash = SplitMix64.Hash(i, 7, 0x9A3);
            var draft = At(0, 0);
            if (draft.Furniture.Puzzles.FirstOrDefault(p => p.Kind is Waterfall && p.Room.Floor == 1) is not { } room) continue;
            var (u, _, v) = room.Pieces[Waterfall.PedestalPiece][0];
            var (offX, offZ) = draft.ToWorld(u, v);
            var site = At(x - offX, z - offZ);
            return (site, site.Furniture.PuzzleOf(room.Room.Index)!);

            GardenSite At(int centerX, int centerZ) =>
                new(90, 90, SkyStoreys.FirstLandmasses, centerX, centerZ, _server.FloorY, i & 3, hash);
        }
        throw new InvalidOperationException("no made-up garden has a waterfall on its ground floor");
    }
}

using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A Lost Garden's flowers over a loopback server: a garden is laid round the joined player so that a flower room of it
/// stands on the flat world's floor, and right-clicks alone open the flowers, close them after a wrong one and solve the
/// room, with everybody told, whoever joins later included.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenPuzzleServerTests : IDisposable
{
    private readonly CastingServer _server = new();

    public void Dispose() => _server.Dispose();

    [Fact]
    public void AClientsClicksSolveTheFlowersForEverybody()
    {
        var alice = _server.Connect("Alice");
        var bob = _server.Connect("Bob");
        Assert.True(_server.Server.TryGetPlayer(alice.Server!.Value.PlayerId, out var player));
        var (px, _, pz) = player.Position.BlockCell();
        var chunks = _server.World.GetChunkManager();
        _server.TickUntil(() => chunks.TryGetCell(px - 8, _server.FloorY + 1, pz - 8, out _, out _)
                                && chunks.TryGetCell(px + 8, _server.FloorY + 1, pz + 8, out _, out _),
            "the floor round the player never loaded");

        var (site, room) = GardenRound(px, pz);
        _server.World.Gardens.Track(site);
        foreach (var piece in room.Pieces)
        foreach (var cell in piece)
        {
            var (x, z) = site.ToWorld(cell.U, cell.V);
            Assert.True(site.Furniture.TryGetCell(cell.U, cell.Y, cell.V, out var laid));
            _server.SetCell(x, cell.Y, z, StructureCell.BlockOf(laid));
        }

        // The first two in order, then one that is not up yet
        Touch(alice, player, site, room, 0);
        _server.TickUntil(() => IsOpen(site, room, 0) && Told(alice, bob, room, solved: false),
            "the first flower never opened for everybody");
        Touch(alice, player, site, room, 1);
        _server.TickUntil(() => IsOpen(site, room, 1), "the second flower never opened");
        Touch(alice, player, site, room, 3);
        _server.TickUntil(() => room.Answer.Select((_, turn) => turn).All(turn => !IsOpen(site, room, turn))
                                && !_server.InboxOf(bob).Puzzles.Exists(p => p.Room == room.Room.Index), "a wrong flower left others open");

        for (var turn = 0; turn < room.Answer.Length; turn++)
        {
            Touch(alice, player, site, room, turn);
            var now = turn;
            _server.TickUntil(() => IsOpen(site, room, now), $"flower {turn} never opened");
        }
        _server.TickUntil(() => Told(alice, bob, room, solved: true), "the solved room was not told to everybody");

        var carol = _server.Connect("Carol");
        _server.TickUntil(() => Told(carol, carol, room, solved: true), "a player who joined later was not told of the solved room");
    }

    private void Touch(NetworkClient client, ServerPlayer player, GardenSite site, GardenPuzzleRoom room, int turn)
    {
        var (u, y, v) = room.Pieces[room.Answer[turn]][^1];
        var (x, z) = site.ToWorld(u, v);
        var target = new Vector3(x, y, z);
        var aim = Vector3.Normalize(target + new Vector3(0.5f) - player.Position);
        _server.Send(client, WorldIntent.Use(player.Position, aim, target));
    }

    private bool IsOpen(GardenSite site, GardenPuzzleRoom room, int turn)
    {
        var (u, y, v) = room.Pieces[room.Answer[turn]][^1];
        var (x, z) = site.ToWorld(u, v);
        return _server.World.GetChunkManager().TryGetCell(x, y, z, out _, out var stage) && stage == PuzzleFlower.Open;
    }

    private bool Told(NetworkClient one, NetworkClient other, GardenPuzzleRoom room, bool solved) =>
        new[] { one, other }.All(client => _server.InboxOf(client).Puzzles.Exists(p =>
            p.Room == room.Room.Index && p.State[0] == (solved ? 1 : 0)));

    // A garden with a ground-floor flower room round the column, none of its flowers behind another or out of reach
    private (GardenSite Site, GardenPuzzleRoom Room) GardenRound(int x, int z)
    {
        for (var i = 0; i < 400; i++)
        {
            var hash = SplitMix64.Hash(i, 7, 0x9A3);
            var draft = At(0, 0);
            foreach (var room in draft.Furniture.Puzzles.Where(p => p.Kind is FlowerSequence && p.Room.Floor == 1))
            {
                var box = room.Room.Box;
                var ways = room.Pieces.Select(p => new Vector2(p[0].U - box.CenterU, p[0].V - box.CenterV)).ToList();
                if (ways.Exists(w => w.Length() is > 4.5f or < 1.5f)) continue;
                if (ways.Exists(a => ways.Exists(b => a != b && Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)) > 0.9f))) continue;
                var (offX, offZ) = draft.ToWorld(box.CenterU, box.CenterV);
                var site = At(x - offX, z - offZ);
                return (site, site.Furniture.PuzzleOf(room.Room.Index)!);
            }

            GardenSite At(int centerX, int centerZ) =>
                new(90, 90, SkyStoreys.FirstLandmasses, centerX, centerZ, _server.FloorY, i & 3, hash);
        }
        throw new InvalidOperationException("no made-up garden has such a flower room");
    }
}

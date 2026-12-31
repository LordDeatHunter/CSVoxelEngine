using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.Entities.GardenMobs;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>
/// A Lost Garden's puzzles over a loopback server: a garden is laid round the joined player so that one room of it stands on
/// the flat world's floor. Right-clicks alone open the flowers, close them after a wrong one, which calls the thornlings out, and turn the channels until the
/// root greens, a decoy among the watched buttons calls thornlings and the right one solves, a body alone lights the safe path or falls through it, a hidden wall dug open in another room counts, and everybody is told of a solved room, whoever joins
/// later included.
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
        var (alice, bob, player, site, room) = Round<FlowerSequence>(CanTouchAllFlowers);

        // The first two in order, then one that is not up yet
        Touch(alice, player, site, room, 0);
        _server.TickUntil(() => IsOpen(site, room, 0) && Told(alice, bob, room, solved: false),
            "the first flower never opened for everybody");
        Touch(alice, player, site, room, 1);
        _server.TickUntil(() => IsOpen(site, room, 1), "the second flower never opened");
        Touch(alice, player, site, room, 3);
        _server.TickUntil(() => room.Answer.Select((_, turn) => turn).All(turn => !IsOpen(site, room, turn))
                                && !_server.InboxOf(bob).Puzzles.Exists(p => p.Room == room.Room.Index), "a wrong flower left others open");
        foreach (var mob in _server.World.Populations.GardenMobs.Mobs) mob.BeginDying();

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

    [Fact]
    public void AWrongFlowerCallsAThornlingOutFromUnderEachForEverybody()
    {
        var (alice, bob, player, site, room) = Round<FlowerSequence>(CanTouchAllFlowers);
        Touch(alice, player, site, room, 1);

        // Everybody has seen each of them in the ground before it comes out of it
        var hidden = new Dictionary<(NetworkClient Client, int Flower), int>();
        NetworkClient[] clients = [alice, bob];
        _server.TickUntil(() =>
        {
            foreach (var client in clients)
                for (var i = 0; i < room.Pieces.Count; i++)
                    foreach (var entry in _server.InboxOf(client).Entities)
                        if (entry.Kind == NetEntityKind.Thornling && GardenMob.IsHiddenIn(entry.ItemId) && IsUnder(site, room, i, entry))
                            hidden[(client, i)] = entry.Id;
            return hidden.Count == clients.Length * room.Pieces.Count;
        }, "a flower hid no thornling a client could see");
        _server.TickUntil(() => hidden.All(h => _server.InboxOf(h.Key.Client).Entities.Exists(e =>
            e.Id == h.Value && !GardenMob.IsHiddenIn(e.ItemId))), "a thornling never came out for everybody");
    }

    [Fact]
    public void AClientsClickOnADecoyCallsThornlingsForEverybodyAndTheWatchedButtonSolvesTheRoom()
    {
        var (alice, bob, player, site, room) = Round<WatchedButton>(p => p.Pieces.All(b => WayTo(p, b[0]) is > 1f and < 4f));
        player.Creative = true;
        var decoy = room.Pieces[1][0];
        Press(decoy);
        _server.TickUntil(() => CellOf(site, decoy) == (GardenPuzzleBlocks.Button, LiveWatchedButton.Pressed), "the decoy never went in");
        var hidden = new HashSet<(NetworkClient Client, int Id)>();
        _server.TickUntil(() =>
        {
            foreach (var client in new[] { alice, bob })
            foreach (var entry in _server.InboxOf(client).Entities)
                if (entry.Kind == NetEntityKind.Thornling && GardenMob.IsHiddenIn(entry.ItemId) && IsBeside(entry)) hidden.Add((client, entry.Id));
            return hidden.Count >= 2 * GardenConfig.LeastDecoyThornlings;
        }, "the decoy hid no thornlings both could see");
        _server.TickUntil(() => hidden.All(h => _server.InboxOf(h.Client).Entities.Exists(e =>
            e.Id == h.Id && !GardenMob.IsHiddenIn(e.ItemId))), "a thornling never came out for everybody");
        _server.TickUntil(() => CellOf(site, decoy) == (GardenPuzzleBlocks.Button, 0), "the decoy never came up again");

        Press(room.Pieces[room.Answer[0]][0]);
        _server.TickUntil(() => Told(alice, bob, room, solved: true), "the solved room was not told to everybody");
        _server.TickUntil(() => CellOf(site, room.Pieces[room.Answer[0]][0]).State == LiveWatchedButton.Pressed, "the right button came up");
        var carol = _server.Connect("Carol");
        _server.TickUntil(() => Told(carol, carol, room, solved: true), "a player who joined later was not told of the solved room");

        void Press(GardenCell button)
        {
            var (x, z) = site.ToWorld(button.U, button.V);
            var aim = Vector3.Normalize(new Vector3(x + 0.5f, button.Y + 0.05f, z + 0.5f) - player.Position);
            _server.Send(alice, WorldIntent.Use(player.Position, aim, new Vector3(x, button.Y, z)));
        }

        bool IsBeside(NetEntity entry)
        {
            var (x, z) = site.ToWorld(decoy.U, decoy.V);
            return new Vector2(entry.Position.X - x - 0.5f, entry.Position.Z - z - 0.5f).Length() < 3f;
        }

        static float WayTo(GardenPuzzleRoom room, GardenCell at) =>
            new Vector2(at.U - room.Room.Box.CenterU, at.V - room.Room.Box.CenterV).Length();
    }

    [Fact]
    public void AClientsClicksRunTheWaterToTheRootForEverybody()
    {
        var (alice, bob, player, site, room) = Round<RootChannels>(static _ => true);
        var (first, solving) = (ChannelGrid.FirstTurnsOf(room), ChannelGrid.SolvingTurnsOf(room));
        var live = _server.World.Landmarks.Puzzles.Of(_server.World.Landmarks.Gardens.Track(site), room);
        // One tile round once: told while it lies otherwise, forgotten when it is back
        var spare = TestGardens.SpareChannelOf(room);
        Turn(spare, (first[spare] + 1) % ChannelGrid.Sides);
        _server.TickUntil(() => Told(alice, bob, room, solved: false), "a turned tile was not told to everybody");
        for (var quarter = 2; quarter <= ChannelGrid.Sides; quarter++) Turn(spare, (first[spare] + quarter) % ChannelGrid.Sides);
        _server.TickUntil(() => !_server.InboxOf(bob).Puzzles.Exists(p => p.Room == room.Room.Index), "an untouched puzzle was still told of");

        for (var tile = 0; tile < first.Length; tile++)
            for (int turn = first[tile]; turn != solving[tile] && !live.IsSolved;)
            {
                turn = (turn + 1) % ChannelGrid.Sides;
                Turn(tile, turn);
            }
        _server.TickUntil(() => Told(alice, bob, room, solved: true), "the solved channels were not told to everybody");
        _server.TickUntil(() => CellOf(site, room.Pieces[^1][^1]) == (GardenPuzzleBlocks.WitheredRoot, 1), "the root never greened");
        // The water that got there stands in the cells everybody is sent
        Assert.True(CellOf(site, room.Pieces[ChannelGrid.Of(room).LastTile][0]).State >= ChannelGrid.Sides);

        void Turn(int tile, int to)
        {
            var (u, y, v) = room.Pieces[tile][0];
            var (x, z) = site.ToWorld(u, v);
            // The middle of its top, just under the surface, so no tile before it is in the way
            var top = new Vector3(x + 0.5f, y + 0.98f, z + 0.5f);
            _server.Send(alice, WorldIntent.Use(player.Position, Vector3.Normalize(top - player.Position), new Vector3(x, y, z)));
            _server.TickUntil(() => CellOf(site, room.Pieces[tile][0]).State % ChannelGrid.Sides == to, $"tile {tile} never turned to {to}");
        }
    }

    [Fact]
    public void ABodyOnTheServerFallsThroughAWrongTileAndLightsTheSafePathForEverybody()
    {
        var (alice, bob, player, site, room) = Round<SafePath>(static _ => true);
        // The garden's own garrison comes for a body that only stands there
        player.Creative = true;
        // Out of the room: where he joined he would fall through a tile and hold it open
        Assert.True(_server.Server.TryGetPlayer(bob.Server!.Value.PlayerId, out var friend));
        friend.Position += new Vector3(0f, 0f, 30f);
        var wrong = Enumerable.Range(0, room.Pieces.Count).First(i => !room.Answer.Contains(i));
        StandOn(wrong);
        _server.TickUntil(() => CellOf(site, room.Pieces[wrong][0]).Block == BlockType.Air, "a wrong tile held");
        // No pit lies under this world's floor: the body stands in the hole, which closes only once it is out
        StandOn(room.Answer[0]);
        _server.TickUntil(() => CellOf(site, room.Pieces[wrong][0]).Block == GardenPuzzleBlocks.PathTile, "the tile never grew back");

        foreach (var piece in room.Answer)
        {
            StandOn(piece);
            _server.TickUntil(() => CellOf(site, room.Pieces[piece][0]) == (GardenPuzzleBlocks.PathTile, LiveSafePath.Lit),
                $"tile {piece} of the way never lit");
        }
        _server.TickUntil(() => Told(alice, bob, room, solved: true), "the walked path was not told to everybody");

        void StandOn(int piece)
        {
            var (u, y, v) = room.Pieces[piece][0];
            var (x, z) = site.ToWorld(u, v);
            player.Teleport(new Vector3(x + 0.5f, y + 1 + Camera.EyeHeight, z + 0.5f));
            // As the state a real client sends from there does: the body stands
            player.ObserveAcceptedState(_server.World.GetChunkManager(), stateGapSeconds: 1);
        }
    }

    [Fact]
    public void AHiddenWallOpenedInAnotherRoomSolvesThePuzzleForEverybody()
    {
        var alice = _server.Connect("Alice");
        var bob = _server.Connect("Bob");
        Assert.True(_server.Server.TryGetPlayer(alice.Server!.Value.PlayerId, out var player));
        var (px, _, pz) = player.Position.BlockCell();
        var (site, room) = GardenWithNooksNear(px, pz);
        var chunks = _server.World.GetChunkManager();
        foreach (var nook in room.Nooks)
        foreach (var (u, y, v) in nook.PatchCells)
        {
            var (x, z) = site.ToWorld(u, v);
            _server.TickUntil(() => chunks.TryGetCell(x, y, z, out _, out _), "the walls round the player never loaded");
            _server.SetCell(x, y, z, GardenPalette.LooseEarth);
        }
        var record = _server.World.Landmarks.Gardens.Track(site);
        _server.TickFor(4f * GardenConfig.PatchLookSeconds);
        Assert.False(record.Progress.IsFinished(room.Room.Index));

        var other = room.Nooks.First(n => n.Room != room.Room.Index);
        foreach (var (u, y, v) in other.PatchCells.Take(GardenConfig.ShellBlocks))
        {
            var (x, z) = site.ToWorld(u, v);
            _server.SetCell(x, y, z, BlockType.Air);
        }
        _server.TickUntil(() => Told(alice, bob, room, solved: true), "the found wall was not told to everybody");
        _server.TickUntil(() => record.Progress.IsFinished(room.Room.Index), "the found wall never finished the room");
    }

    // A garden whose ground floor asks for a hidden wall, one of them behind another room's wall right by the column and
    // all of them near it
    private (GardenSite Site, GardenPuzzleRoom Room) GardenWithNooksNear(int x, int z)
    {
        const int near = 24;
        for (var i = 0; i < 2000; i++)
        {
            var hash = SplitMix64.Hash(i, 7, 0x9A3);
            var draft = At(0, 0);
            if (draft.Furniture.Puzzles.FirstOrDefault(p => p.Kind is HiddenWall && p.Room.Floor == 1) is not { } room
                || room.Nooks.FirstOrDefault(n => n.Room != room.Room.Index) is not { } other
                || room.Nooks.Any(n => Math.Abs(n.Box.CenterU - other.Box.CenterU) > near || Math.Abs(n.Box.CenterV - other.Box.CenterV) > near))
                continue;
            var (u, v) = other.Wall.ColumnAt(-4, other.PatchAt);
            var (offX, offZ) = draft.ToWorld(u, v);
            var site = At(x - offX, z - offZ);
            return (site, site.Furniture.PuzzleOf(room.Room.Index)!);

            GardenSite At(int centerX, int centerZ) =>
                new(90, 90, SkyStoreys.FirstLandmasses, centerX, centerZ, _server.FloorY, i & 3, hash);
        }
        throw new InvalidOperationException("no made-up garden has two hidden walls near each other");
    }

    // Two joined players and a garden laid so that a room of the kind is round the first of them, its pieces in the world
    private (NetworkClient Alice, NetworkClient Bob, ServerPlayer Player, GardenSite Site, GardenPuzzleRoom Room) Round<TKind>(
        Func<GardenPuzzleRoom, bool> isGood) where TKind : IGardenPuzzle
    {
        var alice = _server.Connect("Alice");
        var bob = _server.Connect("Bob");
        Assert.True(_server.Server.TryGetPlayer(alice.Server!.Value.PlayerId, out var player));
        var (px, _, pz) = player.Position.BlockCell();
        var chunks = _server.World.GetChunkManager();
        _server.TickUntil(() => chunks.TryGetCell(px - 8, _server.FloorY + 1, pz - 8, out _, out _)
                                && chunks.TryGetCell(px + 8, _server.FloorY + 1, pz + 8, out _, out _),
            "the floor round the player never loaded");

        var (site, room) = GardenRound(px, pz, p => p.Kind is TKind && isGood(p));
        _server.World.Landmarks.Gardens.Track(site);
        foreach (var piece in room.Pieces)
        foreach (var cell in piece)
        {
            var (x, z) = site.ToWorld(cell.U, cell.V);
            Assert.True(site.Furniture.TryGetCell(cell.U, cell.Y, cell.V, out var laid));
            _server.SetCell(x, cell.Y, z, StructureCell.BlockOf(laid));
        }
        return (alice, bob, player, site, room);
    }

    private (ushort Block, byte State) CellOf(GardenSite site, GardenCell cell)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        Assert.True(_server.World.GetChunkManager().TryGetCell(x, cell.Y, z, out var block, out var state));
        return (block, state);
    }

    private void Touch(NetworkClient client, ServerPlayer player, GardenSite site, GardenPuzzleRoom room, int turn)
    {
        var (u, y, v) = room.Pieces[room.Answer[turn]][^1];
        var (x, z) = site.ToWorld(u, v);
        var target = new Vector3(x, y, z);
        var aim = Vector3.Normalize(target + new Vector3(0.5f) - player.Position);
        _server.Send(client, WorldIntent.Use(player.Position, aim, target));
    }

    private static bool IsUnder(GardenSite site, GardenPuzzleRoom room, int flower, NetEntity entry)
    {
        var (u, _, v) = room.Pieces[flower][0];
        var (x, z) = site.ToWorld(u, v);
        return new Vector2(entry.Position.X - x - 0.5f, entry.Position.Z - z - 0.5f).Length() < 0.4f;
    }

    private bool IsOpen(GardenSite site, GardenPuzzleRoom room, int turn) =>
        CellOf(site, room.Pieces[room.Answer[turn]][^1]).State == PuzzleFlower.Open;

    private bool Told(NetworkClient one, NetworkClient other, GardenPuzzleRoom room, bool solved) =>
        new[] { one, other }.All(client => _server.InboxOf(client).Puzzles.Exists(p =>
            p.Room == room.Room.Index && p.State[0] == (solved ? 1 : 0)));

    // Whether from the middle of the room no flower is behind another or out of reach
    private static bool CanTouchAllFlowers(GardenPuzzleRoom room)
    {
        var box = room.Room.Box;
        var ways = room.Pieces.Select(p => new Vector2(p[0].U - box.CenterU, p[0].V - box.CenterV)).ToList();
        return !ways.Exists(w => w.Length() is > 4.5f or < 1.5f)
               && !ways.Exists(a => ways.Exists(b => a != b && Vector2.Dot(Vector2.Normalize(a), Vector2.Normalize(b)) > 0.9f));
    }

    // A garden with a good ground-floor room round the column
    private (GardenSite Site, GardenPuzzleRoom Room) GardenRound(int x, int z, Func<GardenPuzzleRoom, bool> isGood)
    {
        for (var i = 0; i < 400; i++)
        {
            var hash = SplitMix64.Hash(i, 7, 0x9A3);
            var draft = At(0, 0);
            foreach (var room in draft.Furniture.Puzzles.Where(p => p.Room.Floor == 1 && isGood(p)))
            {
                var box = room.Room.Box;
                var (offX, offZ) = draft.ToWorld(box.CenterU, box.CenterV);
                var site = At(x - offX, z - offZ);
                return (site, site.Furniture.PuzzleOf(room.Room.Index)!);
            }

            GardenSite At(int centerX, int centerZ) =>
                new(90, 90, SkyStoreys.FirstLandmasses, centerX, centerZ, _server.FloorY, i & 3, hash);
        }
        throw new InvalidOperationException("no made-up garden has such a room");
    }
}

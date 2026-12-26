using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Audio;
using VoxelEngine.Networking;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.Simulation.LeafDecay;
using VoxelEngine.Simulation.Tower;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden.Puzzles;

/// <summary>
/// The puzzles of the gardens together: a solved one finishes its room, once and again after a load; a save and the wire
/// carry the same state, also to a side that has not heard of the garden yet; and a conquered garden's puzzles rest.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenPuzzlesTests
{
    private const float Frame = 0.05f;

    // Hears nothing, and has the right gifts in the hands of the room's statues
    private sealed class Quiet(GardenPuzzleRoom room) : IPuzzleStage
    {
        public ushort HeldAt(GardenCell statue)
        {
            for (var i = 0; i < room.Pieces.Count; i++)
                if (room.Pieces[i][0] == statue) return (ushort)room.Answer[i];
            return 0;
        }

        public void Sound(string group, GardenCell at) { }

        public void Drop(ushort item, GardenCell from) { }

        public bool TryGetBlock(GardenCell cell, out ushort block)
        {
            block = 0;
            return false;
        }
    }

    private sealed class Rooms : IGardenRooms
    {
        public readonly List<int> Finished = [];
        public void FinishRoom(int space) => Finished.Add(space);
        public bool IsFinished(int space) => Finished.Contains(space);
    }

    private static (GardenManager Gardens, GardenPuzzles Puzzles, Rooms Rooms) Side(bool authoritative)
    {
        var chunks = new ChunkManager(null!);
        TowerBlockWriter? Writer() => authoritative
            ? new TowerBlockWriter(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(), null)
            : null;
        var gardens = new GardenManager(Writer());
        var rooms = new Rooms();
        var puzzles = new GardenPuzzles(gardens, chunks, new WorldSounds(null, serverMode: true), Writer()) { RoomsOf = _ => rooms };
        return (gardens, puzzles, rooms);
    }

    private static StubTarget At(GardenSite site) => new(new Vector3(site.CenterX, site.BaseY + 3f, site.CenterZ));

    // Hands the puzzle what solves it
    private static void Solve(LivePuzzle puzzle)
    {
        var (room, stage) = (puzzle.Room, new Quiet(puzzle.Room));
        switch (room.Kind)
        {
            case FlowerSequence:
                foreach (var piece in room.Answer) puzzle.Use(piece, false, stage);
                break;
            case CountingDials:
                for (var i = 0; i < room.Answer.Length; i++)
                    for (var k = 0; k < room.Answer[i]; k++) puzzle.Use(i, false, stage);
                puzzle.Use(room.Pieces.Count - 1, false, stage);
                break;
            case HiddenWall or TallClimb:
                puzzle.Step(0, stage);
                break;
            case Waterfall:
                puzzle.TakeKey();
                break;
            case StatueGifts:
                puzzle.Use(0, false, stage);
                break;
            case WatchedButton:
                puzzle.Use(room.Answer[0], false, stage);
                break;
            case SafePath:
                foreach (var piece in room.Answer) puzzle.Step(piece, stage);
                break;
            case RootChannels:
                var (first, solving) = (ChannelGrid.FirstTurnsOf(room), ChannelGrid.SolvingTurnsOf(room));
                for (var i = 0; i < first.Length; i++)
                    for (int turn = first[i]; turn != solving[i] && !puzzle.IsSolved; turn = (turn + 1) % ChannelGrid.Sides)
                        puzzle.Use(i, false, stage);
                // The water takes its time
                puzzle.Tick(60f, stage);
                break;
        }
        Assert.True(puzzle.IsSolved, $"the answer of {room.Kind.Name} does not solve it");
    }

    [Fact]
    public void A_solved_puzzle_finishes_its_room_once_and_again_after_a_load() => TestGardens.WithFirst(site =>
    {
        var (gardens, puzzles, rooms) = Side(authoritative: true);
        var record = gardens.Track(site);
        puzzles.Update(Frame, [At(site)]);
        Assert.Empty(rooms.Finished);

        var room = site.Furniture.Puzzles[0];
        Solve(puzzles.Of(record, room));
        puzzles.Update(Frame, [At(site)]);
        puzzles.Update(Frame, [At(site)]);
        Assert.Equal(room.Room.Index, Assert.Single(rooms.Finished));

        // Loaded before the garden itself is known, as a save's stations may be
        var (laterGardens, later, laterRooms) = Side(authoritative: true);
        Assert.Equal(0, later.Restore(puzzles.Save()));
        laterGardens.Track(site);
        later.Update(Frame, [At(site)]);
        Assert.Equal(room.Room.Index, Assert.Single(laterRooms.Finished));
        // An entry with a part missing is skipped, not fatal
        Assert.Equal(1, later.Restore([new() { Room = 3 }]));
    });

    [Fact]
    public void Untouched_puzzles_need_no_memory() => TestGardens.WithFirst(site =>
    {
        var (gardens, puzzles, _) = Side(authoritative: true);
        gardens.Track(site);
        puzzles.Update(Frame, [At(site)]);
        Assert.Null(puzzles.Save());
    });

    [Fact]
    public void A_body_in_any_nook_solves_a_hidden_wall_unless_the_garden_is_conquered() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var site = TestGardens.MadeUp(200).First(s => s.Furniture.Puzzles.Any(p => p.Kind is HiddenWall));
        var room = site.Furniture.Puzzles.First(p => p.Kind is HiddenWall);
        var (u, y, v) = room.Pieces[^1][0];
        var (x, z) = site.ToWorld(u, v);
        var finder = new StubTarget(StubTarget.EyeAt(new Vector3(x + 0.5f, y, z + 0.5f)));

        var (gardens, puzzles, _) = Side(authoritative: true);
        gardens.Conquer(gardens.Track(site));
        puzzles.Update(Frame, [finder]);
        Assert.Null(puzzles.Save());

        (gardens, puzzles, _) = Side(authoritative: true);
        var record = gardens.Track(site);
        puzzles.Update(Frame, [finder]);
        Assert.True(puzzles.Of(record, room).IsSolved);
    });

    [Fact]
    public void Only_the_water_of_an_unsolved_waterfall_wants_a_key() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var site = TestGardens.MadeUp(200).First(s => s.Furniture.Puzzles.Any(p => p.Kind is Waterfall));
        var room = site.Furniture.Puzzles.First(p => p.Kind is Waterfall);
        var water = WorldCell(room.Pieces[Waterfall.WaterPiece][0]);
        var pedestal = WorldCell(room.Pieces[Waterfall.PedestalPiece][0]);

        var (gardens, puzzles, _) = Side(authoritative: true);
        Assert.False(puzzles.WantsKey(water));
        var record = gardens.Track(site);
        Assert.False(puzzles.WantsKey(pedestal));
        Assert.True(puzzles.WantsKey(water));
        puzzles.TakeKey(water);
        Assert.True(puzzles.Of(record, room).IsSolved);
        Assert.False(puzzles.WantsKey(water));

        (gardens, puzzles, _) = Side(authoritative: true);
        gardens.Conquer(gardens.Track(site));
        Assert.False(puzzles.WantsKey(water));

        (int X, int Y, int Z) WorldCell(GardenCell cell)
        {
            var (x, z) = site.ToWorld(cell.U, cell.V);
            return (x, cell.Y, z);
        }
    });

    [Fact]
    public void Every_kind_is_solved_by_its_answer_and_told_to_a_client_and_a_save_as_it_is() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var kind in GardenPuzzleKinds.All.Append(GardenPuzzleKinds.Falls))
        {
            var site = TestGardens.MadeUp(200).First(s => s.Furniture.Puzzles.Any(p => p.Kind == kind));
            var room = site.Furniture.Puzzles.First(p => p.Kind == kind);
            var (gardens, server, _) = Side(authoritative: true);
            var live = server.Of(gardens.Track(site), room);
            Solve(live);

            var (clientGardens, client, _) = Side(authoritative: false);
            client.Replace(Sent(server));
            Assert.Equal(live.Capture(), client.Of(clientGardens.Track(site), room).Capture());
            var (loadedGardens, loaded, _) = Side(authoritative: true);
            Assert.Equal(0, loaded.Restore(server.Save()));
            Assert.Equal(live.Capture(), loaded.Of(loadedGardens.Track(site), room).Capture());
        }
    });

    [Fact]
    public void A_clients_water_runs_with_its_servers() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var site = TestGardens.MadeUp(200).First(s => s.Furniture.Puzzles.Any(p => p.Kind is RootChannels));
        var room = site.Furniture.Puzzles.First(p => p.Kind is RootChannels);
        var (gardens, server, _) = Side(authoritative: true);
        var (clientGardens, client, _) = Side(authoritative: false);
        var record = gardens.Track(site);
        var live = (LiveRootChannels)server.Of(record, room);
        var shown = (LiveRootChannels)client.Of(clientGardens.Track(site), room);
        Step();

        var (first, solving) = (ChannelGrid.FirstTurnsOf(room), ChannelGrid.SolvingTurnsOf(room));
        for (var i = 0; i < first.Length; i++)
            for (int turn = first[i]; turn != solving[i]; turn = (turn + 1) % ChannelGrid.Sides) server.Click(record, room, i);
        // Nothing but the turns is sent
        client.Replace(Sent(server));
        for (var waited = 0f; !live.IsSolved && waited < 60f; waited += Frame)
        {
            Step();
            for (var i = 0; i < live.Grid.Count; i++) Assert.Equal(live.StateOf(i), shown.StateOf(i));
        }
        Assert.True(live.IsSolved && shown.Flow.HasArrived);
        // Solving is the server's to say
        Assert.False(shown.IsSolved);
        client.Replace(Sent(server));
        Assert.True(shown.IsSolved);

        void Step()
        {
            server.Update(Frame, [At(site)]);
            client.UpdateMirror(Frame, At(site).Eye);
        }
    });

    [Fact]
    public void A_gift_in_a_statues_hands_reaches_its_puzzle_which_closes_them_once_all_are_right() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var site = TestGardens.MadeUp(200).First(s => s.Furniture.Puzzles.Any(p => p.Kind is StatueGifts));
        var room = site.Furniture.Puzzles.First(p => p.Kind is StatueGifts);
        var chunks = new ChunkManager(null!);
        var writer = new TowerBlockWriter(chunks, new FluidManager(), new LeafDecayManager(), new FallingBlockManager(), null);
        var gardens = new GardenManager(writer);
        var statues = new GardenStatues(gardens, chunks, writer);
        var puzzles = new GardenPuzzles(gardens, chunks, new WorldSounds(null, serverMode: true), writer, statues);
        var live = puzzles.Of(gardens.Track(site), room);
        for (var i = 0; i < room.Pieces.Count; i++)
        {
            Assert.False(live.IsSolved);
            var (u, y, v) = room.Pieces[i][0];
            var (x, z) = site.ToWorld(u, v);
            Assert.True(statues.TryFind((x, y, z), out var statue) && !statue.Sealed);
            statues.SetHeld(statue, (ushort)room.Answer[i]);
            statues.NoteUsed(new StatueUse(statue, null!, statue.HeldId));
        }
        Assert.True(live.IsSolved);
        Assert.Equal(room.Pieces.Count, statues.All.Count(s => s.Sealed));
    });

    [Fact]
    public void A_client_shows_what_its_server_has_whichever_it_heard_of_first() => TestGardens.WithFirst(site =>
    {
        var (gardens, server, _) = Side(authoritative: true);
        var record = gardens.Track(site);
        var room = site.Furniture.Puzzles[0];
        Solve(server.Of(record, room));

        var (clientGardens, client, clientRooms) = Side(authoritative: false);
        client.Replace(Sent(server));
        var mirrored = clientGardens.Track(site);
        Assert.True(client.Of(mirrored, room).IsSolved);
        // Only the server says what follows
        client.Update(Frame, [At(site)]);
        Assert.Empty(clientRooms.Finished);

        // A puzzle the server no longer tells of is back at its start
        client.Replace([]);
        Assert.True(client.Of(mirrored, room).IsUntouched);
        client.Replace(Sent(server));
        Assert.Equal(server.Of(record, room).Capture(), client.Of(mirrored, room).Capture());
    });

    [Fact]
    public void A_frame_with_an_impossible_count_is_refused()
    {
        using var writer = new PacketWriter(NetMessage.GardenPuzzles);
        writer.Write(-1);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Throws<InvalidDataException>(() => GardenPuzzleNetCodec.Read(reader));
    }

    private static List<GardenPuzzleState> Sent(GardenPuzzles server)
    {
        using var writer = new PacketWriter(NetMessage.GardenPuzzles);
        GardenPuzzleNetCodec.Write(writer, server.Capture());
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.GardenPuzzles, reader.Message);
        return GardenPuzzleNetCodec.Read(reader);
    }
}

using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Garden.Puzzles;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Garden.Puzzles;

/// <summary>
/// The puzzles at play, each on a room of a made-up garden: the right answer solves it, a wrong one only sets it back to
/// its start, and what it remembers comes back whole while bytes it could never have written change nothing.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LivePuzzleTests
{
    // Keeps the sounds and the drops, and answers for the cells a test dug, stands in or gave something to
    private sealed class Stage(GardenSite site) : IPuzzleStage
    {
        public readonly List<string> Heard = [];
        public readonly HashSet<GardenCell> Dug = [];
        public readonly List<ushort> Dropped = [];
        // The cells a body is in, what the statues hold, and whose hands were closed
        public readonly HashSet<GardenCell> Bodies = [];
        public readonly Dictionary<GardenCell, ushort> Held = [];
        public readonly HashSet<GardenCell> Sealed = [];
        // Where thornlings were hidden and where they were called out, in turn
        public readonly List<GardenCell> Hidden = [];
        public readonly List<GardenCell> Woken = [];

        // Those that still live
        public readonly List<GardenCell> Living = [];

        public void HideThornling(GardenCell at, bool dropsLoot)
        {
            Hidden.Add(at);
            Living.Add(at);
        }

        public void ReleaseThornling(GardenCell at) => Living.Remove(at);
        public bool HasThornling(GardenCell at) => Living.Contains(at);
        public void WakeThornling(GardenCell at) => Woken.Add(at);
        public bool IsBodyIn(GardenCell cell) => Bodies.Contains(cell);
        public ushort HeldAt(GardenCell statue) => Held.GetValueOrDefault(statue);
        public void Seal(GardenCell statue) => Sealed.Add(statue);

        public void Sound(string group, GardenCell at) => Heard.Add(group);

        public void Drop(ushort item, GardenCell from) => Dropped.Add(item);

        public bool TryGetBlock(GardenCell cell, out ushort block)
        {
            var (x, z) = site.ToWorld(cell.U, cell.V);
            block = Dug.Contains(cell) ? BlockType.Air : StructureCell.BlockOf(GardenCells.CellAt(site, x, cell.Y, z));
            return true;
        }
    }

    private static void With<TKind>(Action<GardenPuzzleRoom, Stage> test) where TKind : IGardenPuzzle =>
        TestGardens.InDynamicWorld(WorldSeed.Default, () =>
        {
            foreach (var site in TestGardens.MadeUp(200))
                if (site.Furniture.Puzzles.FirstOrDefault(p => p.Kind is TKind) is { } room)
                {
                    test(room, new Stage(site));
                    return;
                }
            Assert.Fail($"no garden holds a {typeof(TKind).Name}");
        });

    private static List<(GardenCell Cell, ushort Block, byte State)> CellsOf(LivePuzzle puzzle)
    {
        var looks = new List<(GardenCell Cell, ushort Block, byte State)>();
        puzzle.Looks(looks);
        return looks;
    }

    private static byte[] LooksOf(LivePuzzle puzzle) => [.. CellsOf(puzzle).Select(l => l.State)];

    [Fact]
    public void The_flowers_open_in_their_order_and_stay_open() => With<FlowerSequence>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        foreach (var piece in room.Answer)
        {
            Assert.False(puzzle.IsSolved);
            puzzle.Use(piece, false, stage);
            Assert.Equal(PuzzleFlower.Open, LooksOf(puzzle)[piece]);
            // A second player's click on the same flower takes nothing back
            puzzle.Use(piece, false, stage);
        }
        Assert.True(puzzle.IsSolved);
        Assert.All(LooksOf(puzzle), state => Assert.Equal(PuzzleFlower.Open, state));
        // Each sang its own note, once
        Assert.Equal(room.Answer.Length, stage.Heard.Distinct().Count());
        Assert.Equal(room.Answer.Length, stage.Heard.Count);
    });

    [Fact]
    public void A_wrong_flower_closes_them_all_and_the_right_order_still_solves_it() => With<FlowerSequence>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        puzzle.Use(room.Answer[0], false, stage);
        puzzle.Use(room.Answer[2], false, stage);
        // While they sulk nothing counts, not even the right one
        puzzle.Use(room.Answer[1], false, stage);
        puzzle.Tick(GardenConfig.FlowerSulkSeconds + 0.1f, stage);
        Assert.All(LooksOf(puzzle), state => Assert.Equal(PuzzleFlower.Closed, state));
        Assert.True(puzzle.IsUntouched);

        foreach (var piece in room.Answer) puzzle.Use(piece, false, stage);
        Assert.True(puzzle.IsSolved);
    });

    [Fact]
    public void A_wrong_note_calls_a_thornling_out_from_under_every_flower_and_a_right_one_none() =>
        With<FlowerSequence>((room, stage) =>
        {
            var puzzle = room.Kind.Wake(room);
            puzzle.Use(room.Answer[0], false, stage);
            puzzle.Tick(GardenConfig.FlowerSulkSeconds + 0.1f, stage);
            Assert.Empty(stage.Hidden);

            puzzle.Use(room.Answer[2], false, stage);
            var flowers = room.Pieces.Select(p => p[0]).ToList();
            Assert.Equal(flowers, stage.Hidden);
            // They lie there while the flowers sulk, and nothing more is hidden by a click in the meantime
            puzzle.Use(room.Answer[1], false, stage);
            Assert.Empty(stage.Woken);
            puzzle.Tick(GardenConfig.FlowerSulkSeconds + 0.1f, stage);
            puzzle.Tick(GardenConfig.FlowerSulkSeconds + 0.1f, stage);
            Assert.Equal(flowers, stage.Hidden);
            Assert.Equal(flowers, stage.Woken);
        });

    [Fact]
    public void The_stone_takes_only_the_right_numbers_and_sets_wrong_ones_back() => With<CountingDials>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        var pull = room.Pieces.Count - 1;
        TurnTo(room.Answer);
        // One step too far on the first dial
        puzzle.Use(0, false, stage);
        puzzle.Use(pull, false, stage);
        Assert.False(puzzle.IsSolved);
        Assert.All(room.Answer, (_, i) => Assert.Equal(GardenIcon.Digit0, puzzle.FaceOf(i)));

        puzzle.Tick(GardenConfig.PullStoneSeconds + 0.1f, stage);
        TurnTo(room.Answer);
        Assert.All(room.Answer, (number, i) => Assert.Equal((int)GardenIcon.Digit0 + number, (int)puzzle.FaceOf(i)));
        puzzle.Use(pull, false, stage);
        Assert.True(puzzle.IsSolved);

        void TurnTo(int[] numbers)
        {
            for (var i = 0; i < numbers.Length; i++)
                for (var k = 0; k < numbers[i]; k++) puzzle.Use(i, false, stage);
        }
    });

    [Fact]
    public void A_sneaking_click_turns_a_dial_back_over_zero() => With<CountingDials>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        puzzle.Use(0, true, stage);
        Assert.Equal(GardenIcon.Digit9, puzzle.FaceOf(0));
        puzzle.Use(0, false, stage);
        Assert.Equal(GardenIcon.Digit0, puzzle.FaceOf(0));
    });

    [Fact]
    public void Any_hidden_wall_of_the_floor_is_found_once_a_hole_goes_all_the_way_through() => WithHiddenWalls((room, stage) =>
    {
        foreach (var nook in room.Nooks)
        {
            stage.Dug.Clear();
            var puzzle = room.Kind.Wake(room);
            // The room's side of every hole is dug first, and that is not enough
            var cells = nook.PatchCells.Select(c => new GardenCell(c.U, c.Y, c.V)).ToList();
            for (var i = 0; i < cells.Count; i += GardenConfig.ShellBlocks) stage.Dug.Add(cells[i]);
            puzzle.Tick(GardenConfig.PatchLookSeconds + 0.1f, stage);
            Assert.False(puzzle.IsSolved);

            for (var i = 1; i < GardenConfig.ShellBlocks; i++) stage.Dug.Add(cells[i]);
            puzzle.Tick(GardenConfig.PatchLookSeconds + 0.1f, stage);
            Assert.True(puzzle.IsSolved);

            // Dug before anybody looked at the puzzle, it counts all the same
            var later = room.Kind.Wake(room);
            later.Tick(GardenConfig.PatchLookSeconds + 0.1f, stage);
            Assert.True(later.IsSolved);
        }
    });

    [Fact]
    public void Standing_in_any_nook_of_the_floor_finds_it_too() => WithHiddenWalls((room, stage) =>
    {
        Assert.Equal(room.Nooks.Count, room.Pieces.Count);
        for (var piece = 0; piece < room.Pieces.Count; piece++)
        {
            Assert.All(room.Pieces[piece], cell => Assert.True(room.Nooks[piece].Holds(cell.U, cell.Y, cell.V)));
            var puzzle = room.Kind.Wake(room);
            puzzle.Step(piece, stage);
            Assert.True(puzzle.IsSolved);
        }
    });

    // A hidden wall puzzle whose floor has a nook behind another room's wall too
    private static void WithHiddenWalls(Action<GardenPuzzleRoom, Stage> test) => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var site = TestGardens.MadeUp(200).First(s => s.Furniture.Puzzles.Any(HasMore));
        test(site.Furniture.Puzzles.First(HasMore), new Stage(site));

        static bool HasMore(GardenPuzzleRoom room) => room.Kind is HiddenWall && room.Nooks.Count > 1;
    });

    [Fact]
    public void The_pedestal_gives_one_petrified_key_and_grows_the_next_after_a_while() => With<Waterfall>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        for (var given = 1; given <= 3; given++)
        {
            Assert.True(puzzle.TakesUse(Waterfall.PedestalPiece));
            puzzle.Use(Waterfall.PedestalPiece, false, stage);
            // A second player's click gets nothing
            puzzle.Use(Waterfall.PedestalPiece, false, stage);
            Assert.Equal(given, stage.Dropped.Count);
            Assert.Equal([WaterfallBlocks.KeyGone], LooksOf(puzzle));
            puzzle.Tick(GardenPlayConfig.PetrifiedKeySeconds * 0.5f, stage);
            Assert.False(puzzle.TakesUse(Waterfall.PedestalPiece));
            puzzle.Tick(GardenPlayConfig.PetrifiedKeySeconds, stage);
            Assert.Equal([WaterfallBlocks.KeyThere], LooksOf(puzzle));
        }
        Assert.All(stage.Dropped, item => Assert.Equal(WaterfallBlocks.KeyItem, item));
        Assert.False(puzzle.IsSolved);
    });

    [Fact]
    public void A_bare_pedestal_loaded_from_a_save_grows_its_key_back_too() => With<Waterfall>((room, stage) =>
    {
        var before = room.Kind.Wake(room);
        before.Use(Waterfall.PedestalPiece, false, stage);
        var puzzle = room.Kind.Wake(room);
        Assert.True(puzzle.Restore(before.Capture()));
        Assert.False(puzzle.TakesUse(Waterfall.PedestalPiece));
        puzzle.Tick(GardenPlayConfig.PetrifiedKeySeconds + 0.1f, stage);
        Assert.True(puzzle.TakesUse(Waterfall.PedestalPiece));
    });

    [Fact]
    public void A_key_in_the_water_solves_the_waterfall_and_leaves_the_pedestal_bare() => With<Waterfall>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        puzzle.TakeKey();
        Assert.True(puzzle.IsSolved);
        puzzle.Tick(2f * GardenPlayConfig.PetrifiedKeySeconds, stage);
        Assert.Equal([WaterfallBlocks.KeyGone], LooksOf(puzzle));
    });

    [Fact]
    public void Only_the_right_gifts_in_the_right_hands_solve_the_holding_statues_and_close_them() => With<StatueGifts>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        var hands = room.Pieces.Select(p => p[0]).ToList();
        // Every gift there, but two of them swapped
        Give(1, 0, 2);
        Assert.False(puzzle.IsSolved);
        Give(0, 1);
        Assert.False(puzzle.IsSolved);
        Assert.Empty(stage.Sealed);
        Give(0, 1, 2);
        Assert.True(puzzle.IsSolved);
        Assert.Equal(hands.Count, stage.Sealed.Count);

        void Give(params int[] gifts)
        {
            stage.Held.Clear();
            for (var i = 0; i < gifts.Length; i++) stage.Held[hands[i]] = (ushort)room.Answer[gifts[i]];
            puzzle.Use(0, false, stage);
        }
    });

    [Fact]
    public void Only_the_button_the_statues_watch_solves_the_room_and_a_decoy_calls_thornlings_out_once() => With<WatchedButton>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        var decoy = Enumerable.Range(0, room.Pieces.Count).First(i => i != room.Answer[0]);
        // Whoever pressed it stands beside it
        var body = room.Pieces[decoy][0] with { U = room.Pieces[decoy][0].U + 1 };
        stage.Bodies.Add(body);
        PressAndWait(decoy);
        Assert.NotEmpty(stage.Hidden);
        Assert.DoesNotContain(body, stage.Hidden);
        Assert.Equal(stage.Hidden, stage.Woken);
        Assert.All(LooksOf(puzzle), state => Assert.Equal(0, state));

        // Pressed again and again it piles up none while one of them lives, and more come once all are gone
        var first = stage.Hidden.Count;
        PressAndWait(decoy);
        stage.Living.RemoveRange(1, first - 1);
        PressAndWait(decoy);
        Assert.Equal(first, stage.Hidden.Count);
        stage.Living.Clear();
        PressAndWait(decoy);
        Assert.True(stage.Hidden.Count > first);

        // Solved while a decoy still stirs the ground: none of what it called ever comes out
        stage.Living.Clear();
        var woken = stage.Woken.Count;
        puzzle.Use(decoy, false, stage);
        Assert.True(puzzle.IsUntouched);
        puzzle.Use(room.Answer[0], false, stage);
        Assert.True(puzzle.IsSolved);
        puzzle.Tick(GardenConfig.DecoyDownSeconds + 0.1f, stage);
        Assert.Equal(woken, stage.Woken.Count);
        Assert.Empty(stage.Living);

        void PressAndWait(int piece)
        {
            puzzle.Use(piece, false, stage);
            puzzle.Tick(GardenConfig.DecoyTellSeconds + 0.1f, stage);
            puzzle.Tick(GardenConfig.DecoyDownSeconds, stage);
        }
    });

    [Fact]
    public void A_garden_saved_with_its_button_under_a_tuft_is_solved_by_it_and_gets_the_decoys() => With<WatchedButton>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        var right = room.Pieces[room.Answer[0]][0];
        foreach (var (cell, block, _) in CellsOf(puzzle))
            Assert.True(puzzle.MayReplace(cell == right ? GardenPuzzleBlocks.ButtonHidden : BlockType.Air, block)
                        && puzzle.MayReplace(GardenPuzzleBlocks.Tuft, block));
        // A torch a player left there stays, and answers for no button
        Assert.False(puzzle.MayReplace(GardenPalette.WallTorch, GardenPuzzleBlocks.Button));
        stage.Dug.UnionWith(room.Pieces.Select(p => p[0]));
        puzzle.Use((room.Answer[0] + 1) % room.Pieces.Count, false, stage);
        Assert.Empty(stage.Hidden);
        puzzle.Use(room.Answer[0], false, stage);
        Assert.True(puzzle.IsSolved);
    });

    [Fact]
    public void A_channel_turns_a_quarter_a_click_and_a_sneaking_click_takes_it_back() => With<RootChannels>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        var before = LooksOf(puzzle);
        var tile = TestGardens.SpareChannelOf(room);
        puzzle.Use(tile, false, stage);
        Assert.NotEqual(before[tile], LooksOf(puzzle)[tile]);
        puzzle.Use(tile, true, stage);
        // What it was laid with needs no memory
        Assert.True(puzzle.IsUntouched);
        Assert.Equal(before, LooksOf(puzzle));
    });

    [Fact]
    public void The_root_greens_when_the_water_reaches_it_and_no_sooner() => With<RootChannels>((room, stage) =>
    {
        var puzzle = Assert.IsType<LiveRootChannels>(room.Kind.Wake(room));
        var (first, solving) = (ChannelGrid.FirstTurnsOf(room), ChannelGrid.SolvingTurnsOf(room));
        for (var i = 0; i < first.Length; i++)
            for (int turn = first[i]; turn != solving[i]; turn = (turn + 1) % ChannelGrid.Sides) puzzle.Use(i, false, stage);
        Assert.False(puzzle.IsSolved);
        for (var waited = 0f; !puzzle.IsSolved && waited < 60f; waited += 0.05f)
        {
            Assert.False(puzzle.Flow.HasArrived);
            Assert.Equal(0, LooksOf(puzzle)[^1]);
            puzzle.Tick(0.05f, stage);
        }
        Assert.True(puzzle.IsSolved && puzzle.Flow.HasArrived);
        Assert.NotEqual(0, LooksOf(puzzle)[^1]);
    });

    [Fact]
    public void A_root_from_before_it_had_a_planter_is_raised_where_it_stands() => With<RootChannels>((room, _) =>
    {
        var puzzle = Assert.IsType<LiveRootChannels>(room.Kind.Wake(room));
        // What such a world holds: the root in the planter's cell, turf under it and nothing over it
        var world = new Dictionary<GardenCell, ushort>
        {
            [puzzle.Basin] = GardenPalette.Turf, [puzzle.Planter] = GardenPuzzleBlocks.WitheredRoot, [puzzle.Root] = BlockType.Air,
        };
        foreach (var (cell, block, _) in CellsOf(puzzle))
            if (world.TryGetValue(cell, out var standing) && puzzle.MayReplace(standing, block)) world[cell] = block;
        Assert.Equal(GardenPuzzleBlocks.RootBasin, world[puzzle.Basin]);
        Assert.Equal(GardenPuzzleBlocks.RootPlanter, world[puzzle.Planter]);
        Assert.Equal(GardenPuzzleBlocks.WitheredRoot, world[puzzle.Root]);
        // And a tile somebody took is never put back
        Assert.False(puzzle.MayReplace(BlockType.Air, room.PieceBlocks[0]));
    });

    [Fact]
    public void The_safe_path_holds_under_whoever_walks_it_in_order() => With<SafePath>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        foreach (var piece in room.Answer)
        {
            Assert.False(puzzle.IsSolved);
            Walk(puzzle, stage, piece);
            Assert.Equal(LiveSafePath.Lit, LooksOf(puzzle)[piece]);
        }
        Assert.True(puzzle.IsSolved);
        puzzle.Tick(GardenConfig.PathLapseSeconds + GardenConfig.TileHoldSeconds, stage);
        Assert.All(CellsOf(puzzle), look => Assert.Equal(GardenPuzzleBlocks.PathTile, look.Block));
    });

    [Fact]
    public void Every_tile_but_the_next_gives_way_and_grows_back() => With<SafePath>((room, stage) =>
    {
        for (var piece = 0; piece < room.Pieces.Count; piece++)
        {
            if (piece == room.Answer[0]) continue;
            var puzzle = room.Kind.Wake(room);
            puzzle.Step(piece, stage);
            // For a moment it still holds
            Assert.Equal(GardenPuzzleBlocks.PathTile, CellsOf(puzzle)[piece].Block);
            puzzle.Tick(GardenConfig.TileHoldSeconds + 0.01f, stage);
            Assert.Equal(BlockType.Air, CellsOf(puzzle)[piece].Block);
            puzzle.Tick(GardenConfig.TileRegrowSeconds, stage);
            Assert.Equal((GardenPuzzleBlocks.PathTile, LiveSafePath.Whole), (CellsOf(puzzle)[piece].Block, CellsOf(puzzle)[piece].State));
            Assert.True(puzzle.IsUntouched);
        }
    });

    [Fact]
    public void Leaving_out_any_tile_of_the_safe_path_never_solves_it() => With<SafePath>((room, stage) =>
    {
        for (var left = 0; left < room.Answer.Length; left++)
        {
            var puzzle = room.Kind.Wake(room);
            for (var i = 0; i < room.Answer.Length; i++)
                if (i != left) puzzle.Step(room.Answer[i], stage);
            Assert.False(puzzle.IsSolved);
        }
    });

    [Fact]
    public void The_trodden_way_goes_out_once_nobody_is_on_it() => With<SafePath>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        Walk(puzzle, stage, room.Answer[0]);
        puzzle.Tick(GardenConfig.PathLapseSeconds + 0.1f, stage);
        Assert.Equal(LiveSafePath.Lit, LooksOf(puzzle)[room.Answer[0]]);

        stage.Bodies.Clear();
        puzzle.Tick(GardenConfig.PathLapseSeconds + 0.1f, stage);
        Assert.Equal(LiveSafePath.Whole, LooksOf(puzzle)[room.Answer[0]]);
        // And it starts from the first tile again
        puzzle.Step(room.Answer[1], stage);
        Assert.Equal(LiveSafePath.GivingWay, LooksOf(puzzle)[room.Answer[1]]);
    });

    [Fact]
    public void The_last_ledge_solves_the_climb_and_opens_its_flower() => With<TallClimb>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        var closed = LooksOf(puzzle);
        puzzle.Step(0, stage);
        Assert.True(puzzle.IsSolved);
        Assert.NotEqual(closed, LooksOf(puzzle));
    });

    // Comes onto the tile and stays over it
    private static void Walk(LivePuzzle puzzle, Stage stage, int piece)
    {
        var tile = puzzle.Room.Pieces[piece][0];
        stage.Bodies.Clear();
        stage.Bodies.Add(tile with { Y = tile.Y + 1 });
        puzzle.Step(piece, stage);
        puzzle.Tick(GardenConfig.TileHoldSeconds + 0.1f, stage);
    }

    [Fact]
    public void What_a_puzzle_remembers_comes_back_and_nonsense_changes_nothing()
    {
        With<Waterfall>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Use(Waterfall.PedestalPiece, false, stage)));
        With<FlowerSequence>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Use(room.Answer[0], false, stage)));
        With<CountingDials>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Use(1, false, stage)));
        With<HiddenWall>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Step(0, stage)));
        With<RootChannels>((room, stage) => ComesBack(room, stage, puzzle =>
        {
            puzzle.Use(0, false, stage);
            // Woken, the water is where it ends up
            puzzle.Tick(60f, stage);
        }));
        With<WatchedButton>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Use(room.Answer[0], false, stage)));
        With<TallClimb>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Step(0, stage)));
        With<SafePath>((room, stage) => ComesBack(room, stage, puzzle =>
        {
            foreach (var piece in room.Answer) puzzle.Step(piece, stage);
        }));
    }

    private static void ComesBack(GardenPuzzleRoom room, Stage stage, Action<LivePuzzle> touch)
    {
        var puzzle = room.Kind.Wake(room);
        Assert.True(puzzle.IsUntouched);
        touch(puzzle);
        Assert.False(puzzle.IsUntouched);

        var again = room.Kind.Wake(room);
        Assert.True(again.Restore(puzzle.Capture()));
        AssertSame(puzzle, again);
        foreach (var nonsense in new byte[][] { [], [2], [0, 200], [0, 1, 2, 3, 4, 5, 6, 7, 8, 9] })
        {
            Assert.False(again.Restore(nonsense));
            AssertSame(puzzle, again);
        }

        void AssertSame(LivePuzzle a, LivePuzzle b)
        {
            Assert.Equal(a.IsSolved, b.IsSolved);
            Assert.Equal(a.Capture(), b.Capture());
            Assert.Equal(LooksOf(a), LooksOf(b));
        }
    }
}

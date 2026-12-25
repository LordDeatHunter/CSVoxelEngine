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
    // Keeps the sounds and the drops, and answers for the cells a test dug
    private sealed class Stage(GardenSite site) : IPuzzleStage
    {
        public readonly List<string> Heard = [];
        public readonly HashSet<GardenCell> Dug = [];
        public readonly List<ushort> Dropped = [];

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

    private static byte[] LooksOf(LivePuzzle puzzle)
    {
        var looks = new List<(GardenCell Cell, ushort Block, byte State)>();
        puzzle.Looks(looks);
        return [.. looks.Select(l => l.State)];
    }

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
    public void A_hidden_wall_is_found_once_a_hole_goes_all_the_way_through() => With<HiddenWall>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        // The room's side of every hole is dug first, and that is not enough
        var cells = room.Nook!.PatchCells.Select(c => new GardenCell(c.U, c.Y, c.V)).ToList();
        for (var i = 0; i < cells.Count; i += GardenConfig.ShellBlocks) stage.Dug.Add(cells[i]);
        puzzle.Tick(GardenConfig.PatchLookSeconds + 0.1f, stage);
        Assert.False(puzzle.IsSolved);

        for (var i = 1; i < GardenConfig.ShellBlocks; i++) stage.Dug.Add(cells[i]);
        puzzle.Tick(GardenConfig.PatchLookSeconds + 0.1f, stage);
        Assert.True(puzzle.IsSolved);
    });

    [Fact]
    public void Standing_in_the_nook_finds_it_too() => With<HiddenWall>((room, stage) =>
    {
        var puzzle = room.Kind.Wake(room);
        puzzle.Step(0, stage);
        Assert.True(puzzle.IsSolved);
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
    public void What_a_puzzle_remembers_comes_back_and_nonsense_changes_nothing()
    {
        With<Waterfall>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Use(Waterfall.PedestalPiece, false, stage)));
        With<FlowerSequence>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Use(room.Answer[0], false, stage)));
        With<CountingDials>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Use(1, false, stage)));
        With<HiddenWall>((room, stage) => ComesBack(room, stage, puzzle => puzzle.Step(0, stage)));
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

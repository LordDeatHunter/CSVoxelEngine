using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Puzzles;

/// <summary>
/// The puzzles of many made-up gardens: every puzzle room holds one, no kind twice while another would do, and the climb room
/// the climb; what each needs to be solved can be reached before it is; its mural or its census tells the very answer that
/// solves it; and the cells the world gets are the ones the furniture wrote.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenFurnitureTests
{
    private const int Sites = 60;

    private static void ForSites(Action<GardenSite> test) => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(Sites)) test(site);
    });

    private static ushort BlockAt(GardenSite site, int u, int y, int v)
    {
        var (x, z) = site.ToWorld(u, v);
        return StructureCell.BlockOf(GardenCells.CellAt(site, x, y, z));
    }

    [Fact]
    public void Every_puzzle_room_holds_a_puzzle_and_none_repeats_while_another_kind_fits() => ForSites(site =>
    {
        var puzzles = site.Furniture.Puzzles;
        Assert.Equal(site.Layout.Spaces.Where(r => r.Purpose == GardenRoomPurpose.Puzzle).Select(r => r.Index).Order(),
            puzzles.Select(p => p.Room.Index).Order());
        Assert.All(puzzles.GroupBy(p => (p.Kind, p.Room.Floor)).Where(g => g.Count() > 1),
            twice => Assert.False(twice.Key.Kind.IsOncePerFloor, $"{twice.Key} of {site.Key} is there twice"));

        // Whatever is left out had no place in any of the rooms whose kind is there twice
        var sketch = GardenFurnisher.Prepare(site);
        var unused = GardenPuzzleKinds.All.Except(puzzles.Select(p => p.Kind)).ToList();
        foreach (var room in puzzles.GroupBy(p => p.Kind).Where(g => g.Count() > 1).SelectMany(g => g))
        {
            var empty = GardenFurnisher.SketchOf(sketch, room.Room, new HashSet<int>());
            Assert.All(unused, kind => Assert.False(kind.Fits(empty),
                $"{kind.Name} would have fitted a second {room.Kind.Name} room of {site.Key}"));
        }
    });

    // The room as the kinds are asked about it: nothing in it but the crumbs before its nook
    private static GardenRoomSketch Bare(GardenSite site, GardenSpace room)
    {
        var garden = new GardenSketch(site);
        foreach (var (cell, written) in site.Furniture.Cells)
            if (StructureCell.BlockOf(written) == GardenPuzzleBlocks.Crumbs) garden.Put(cell, GardenPuzzleBlocks.Crumbs);
        return new GardenRoomSketch(garden, room, site.Hash, new HashSet<int>());
    }

    [Fact]
    public void The_tall_room_always_holds_the_climb() => ForSites(site =>
        Assert.All(site.Furniture.Puzzles, p => Assert.Equal(p.Room.IsTall, p.Kind is TallClimb)));

    [Fact]
    public void Solved_in_their_order_every_puzzle_has_its_murals_and_its_things_in_reach_first() => ForSites(site =>
    {
        var solved = new HashSet<int>();
        foreach (var puzzle in site.Furniture.Puzzles)
        {
            // The places no key is needed for, with the gates of fights and of the puzzles solved so far open
            var reached = new HashSet<int> { site.Layout.HubOf(puzzle.Room.Floor).Index };
            for (var grown = true; grown;)
            {
                grown = false;
                foreach (var link in site.Layout.Links)
                    if (reached.Contains(link.A) && (link.Kind is GardenGateKind.Open or GardenGateKind.Fight
                                                     || (link.Kind == GardenGateKind.Puzzle && solved.Contains(link.A))))
                        grown |= reached.Add(link.B);
            }
            reached.Remove(puzzle.Room.Index);

            foreach (var hint in site.Furniture.Hints.Where(h => h.For == puzzle.Room.Index))
                Assert.True(reached.Contains(hint.Space), $"a mural of {puzzle.Kind.Name} in {site.Key} hangs out of reach");
            if (puzzle.Kind is CountingDials)
                foreach (var (thing, _) in Asked(puzzle))
                foreach (var cell in Standing(site, puzzle.Room, thing))
                    Assert.Contains(reached, i => site.Layout.Spaces[i].Holds(cell.U, cell.Y, cell.V));
            if (puzzle.Kind is Waterfall)
            {
                var pedestal = puzzle.Pieces[Waterfall.PedestalPiece][0];
                Assert.Contains(reached, i => site.Layout.Spaces[i].Holds(pedestal.U, pedestal.Y, pedestal.V));
            }
            solved.Add(puzzle.Room.Index);
        }
    });

    [Fact]
    public void The_flowers_on_the_mural_stand_in_the_order_that_opens_them() => ForSites(site =>
    {
        foreach (var puzzle in site.Furniture.Puzzles.Where(p => p.Kind is FlowerSequence))
        {
            var mural = Assert.Single(site.Furniture.Hints, h => h.For == puzzle.Room.Index);
            Assert.Equal(puzzle.Pieces.Count, puzzle.Answer.Distinct().Count());
            Assert.Equal(puzzle.Answer.Length, mural.Panel.Glyphs.Length);
            for (var turn = 0; turn < puzzle.Answer.Length; turn++)
            {
                var (u, y, v) = puzzle.Pieces[puzzle.Answer[turn]][^1];
                var flower = GardenPuzzleBlocks.FlowerOf(BlockAt(site, u, y, v));
                Assert.Equal(new GardenGlyph(flower!.Icon, turn + 1), mural.Panel.Glyphs[turn]);
            }
        }
    });

    [Fact]
    public void Two_flower_rooms_of_a_floor_ask_for_the_same_order() => ForSites(site =>
    {
        foreach (var floor in site.Furniture.Puzzles.Where(p => p.Kind is FlowerSequence).GroupBy(p => p.Room.Floor))
            Assert.Single(floor.Select(p => string.Join(' ', p.Answer.Select(i => p.PieceBlocks[i]))).Distinct());
    });

    [Fact]
    public void The_dials_answer_is_the_number_of_things_that_stand_on_the_floor() => ForSites(site =>
    {
        foreach (var puzzle in site.Furniture.Puzzles.Where(p => p.Kind is CountingDials))
        {
            var asked = Asked(puzzle);
            Assert.Equal(asked.Count, asked.Select(a => a.Thing.Icon).Distinct().Count());
            foreach (var (thing, answer) in asked)
            {
                Assert.All(thing.Blocks, block => Assert.True(BlockType.IsSiteLocked(block) || BlockType.IsUnbreakable(block),
                    $"{thing.Icon} can be cut"));
                Assert.Equal(Standing(site, puzzle.Room, thing).Count, answer);
                Assert.InRange(answer, GardenConfig.LeastCount, GardenConfig.MostCount);
            }
        }
    });

    [Fact]
    public void The_world_gets_every_furnished_cell_as_it_was_written() => ForSites(site =>
    {
        foreach (var ((u, y, v), written) in site.Furniture.Cells)
        {
            var (x, z) = site.ToWorld(u, v);
            Assert.Equal(written, GardenCells.CellAt(site, x, y, z));
        }
    });

    [Fact]
    public void A_mural_is_whole_and_only_vines_that_can_be_cut_ever_hang_before_it() => ForSites(site =>
    {
        foreach (var hint in site.Furniture.Hints)
        {
            var (du, dv) = hint.Panel.Wall!.Value.Inward;
            foreach (var cell in hint.Panel.Cells)
            {
                Assert.True(BlockType.IsSiteLocked(BlockAt(site, cell.U, cell.Y, cell.V)));
                var before = BlockAt(site, cell.U + du, cell.Y, cell.V + dv);
                Assert.Equal(hint.Covered, before == GardenPuzzleBlocks.Curtain);
                Assert.False(BlockType.IsSolid(before) || BlockType.IsSiteLocked(before));
            }
        }
    });

    [Fact]
    public void A_nook_is_closed_by_its_patch_alone_which_digs_open_without_breaking_the_lock() => ForSites(site =>
    {
        foreach (var nook in site.Layout.Nooks)
        {
            var box = nook.Box.Grown(GardenConfig.ShellBlocks);
            for (var u = box.U0; u <= box.U1; u++)
            for (var v = box.V0; v <= box.V1; v++)
            for (var y = nook.FloorY - GardenConfig.ShellBlocks + 1; y <= nook.CeilingY + GardenConfig.ShellBlocks; y++)
            {
                if (nook.Holds(u, y, v) || site.Layout.Spaces.Any(s => s.Holds(u, y, v))) continue;
                var block = BlockAt(site, u, y, v);
                Assert.True(BlockType.IsSolid(block));
                Assert.Equal(nook.IsPatch(u, y, v), !BlockType.IsSiteLocked(block));
            }
            // Behind the patch and before it a body has room to stand
            for (var k = 0; k < nook.PatchWidth; k++)
            foreach (var depth in new[] { -1, GardenConfig.ShellBlocks })
            {
                var (u, v) = nook.Wall.ColumnAt(depth, nook.PatchAt + k);
                for (var h = 1; h <= GardenNook.PatchRows; h++)
                    Assert.False(BlockType.IsSolid(BlockAt(site, u, nook.FloorY + h, v)));
            }
        }
    });

    [Fact]
    public void The_same_numbers_always_furnish_the_same_garden() => ForSites(site =>
    {
        // What a client does with the hash it was sent
        var again = new GardenSite(site.CellX, site.CellZ, site.Set, site.CenterX, site.CenterZ, site.BaseY, site.Facing, site.Hash);
        Assert.Equal(site.Layout.Nooks, again.Layout.Nooks);
        Assert.Equal(site.Furniture.Cells.OrderBy(c => c.Key.GetHashCode()), again.Furniture.Cells.OrderBy(c => c.Key.GetHashCode()));
        Assert.Equal(site.Furniture.Puzzles.Select(p => (p.Kind, p.Room.Index, string.Join(',', p.Answer))),
            again.Furniture.Puzzles.Select(p => (p.Kind, p.Room.Index, string.Join(',', p.Answer))));
        Assert.Equal(site.Furniture.Hints.Select(h => (h.For, h.Space, h.Panel.Cell, string.Join(',', h.Panel.Glyphs))),
            again.Furniture.Hints.Select(h => (h.For, h.Space, h.Panel.Cell, string.Join(',', h.Panel.Glyphs))));
    });

    // What each dial asks for, by the picture over it, and the number it wants
    private static List<(GardenThing Thing, int Answer)> Asked(GardenPuzzleRoom puzzle)
    {
        var signs = puzzle.Panels.Where(p => p.Piece < 0).ToList();
        Assert.Equal(puzzle.Answer.Length, signs.Count);
        return signs.Select((sign, i) => (ThingOf(sign.Glyphs[0].Icon), puzzle.Answer[i])).ToList();
    }

    private static GardenThing ThingOf(GardenIcon icon) =>
        icon == GardenIcon.AnyFlower
            ? new GardenThing(icon, GardenPuzzleBlocks.FlowerThings, IsSetOut: false)
            : GardenPuzzleBlocks.Things.Single(t => t.Icon == icon);

    // The census a player takes: every such thing on the turf of the puzzle's floor
    private static List<GardenCell> Standing(GardenSite site, GardenSpace room, GardenThing thing)
    {
        var found = new List<GardenCell>();
        foreach (var space in site.Layout.Spaces.Where(s => s.Floor == room.Floor && s.FloorY == room.FloorY))
            for (var u = space.Box.U0; u <= space.Box.U1; u++)
            for (var v = space.Box.V0; v <= space.Box.V1; v++)
                if (thing.Blocks.Contains(BlockAt(site, u, space.FloorY + 1, v))) found.Add(new GardenCell(u, space.FloorY + 1, v));
        return found;
    }
}

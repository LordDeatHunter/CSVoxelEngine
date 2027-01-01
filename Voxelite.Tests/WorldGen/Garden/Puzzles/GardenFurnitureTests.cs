using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Puzzles;

/// <summary>The puzzles of many made-up gardens.</summary>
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

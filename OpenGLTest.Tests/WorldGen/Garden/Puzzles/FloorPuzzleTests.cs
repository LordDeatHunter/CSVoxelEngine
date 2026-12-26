using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Puzzles;

/// <summary>
/// The holding statues, the root channels, the safe path and the climb as many made-up gardens lay them out: each can be
/// solved with what the garden has, none is solved from the start, the murals tell the truth, and nobody is ever stuck in a
/// pit.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FloorPuzzleTests
{
    private const int Sites = 80;

    private static void ForAll<TKind>(Action<GardenSite, GardenPuzzleRoom> test) where TKind : IGardenPuzzle =>
        TestGardens.InDynamicWorld(WorldSeed.Default, () =>
        {
            var seen = 0;
            foreach (var site in TestGardens.MadeUp(Sites))
            foreach (var room in site.Furniture.Puzzles.Where(p => p.Kind is TKind))
            {
                seen++;
                test(site, room);
            }
            Assert.True(seen > 0, $"no garden holds a {typeof(TKind).Name}");
        });

    private static ushort BlockAt(GardenSite site, GardenCell cell)
    {
        var (x, z) = site.ToWorld(cell.U, cell.V);
        return StructureCell.BlockOf(GardenCells.CellAt(site, x, cell.Y, z));
    }

    [Fact]
    public void What_the_statues_want_grows_in_reach_and_the_mural_says_who_wants_it() => ForAll<StatueGifts>((site, room) =>
    {
        var mural = Assert.Single(site.Furniture.Hints, h => h.For == room.Room.Index).Panel;
        var solved = site.Furniture.Puzzles.TakeWhile(p => p != room).Select(p => p.Room.Index).ToHashSet();
        var told = new List<(GardenIcon Sign, GardenIcon Plant)>();
        for (var i = 0; i < room.Answer.Length; i++)
        {
            var wanted = (ushort)room.Answer[i];
            Assert.Contains(site.Furniture.Cells, c => StructureCell.BlockOf(c.Value) == wanted && site.Layout.Spaces.Any(s =>
                s.Holds(c.Key.U, c.Key.Y, c.Key.V) && GardenReach.IsBefore(site.Layout, s.Index, room.Room.Index, solved)));
            told.Add((mural.Glyphs[2 * i].Icon, mural.Glyphs[2 * i + 1].Icon));
        }
        Assert.Equal(room.Answer.Length, told.Select(t => t.Sign).Distinct().Count());
        Assert.Equal(room.Answer.Length, told.Select(t => t.Plant).Distinct().Count());
    });

    [Fact]
    public void The_water_never_reaches_the_root_at_first_and_can_be_made_to() => ForAll<RootChannels>((site, room) =>
    {
        var grid = ChannelGrid.Of(room);
        var wet = new bool[grid.Count];
        Assert.True(grid.Flood(ChannelGrid.SolvingTurnsOf(room), wet));
        var first = ChannelGrid.FirstTurnsOf(room);
        Assert.False(grid.Flood(first, wet));
        // The world shows that from the start
        for (var i = 0; i < grid.Count; i++)
        {
            var (u, y, v) = room.Pieces[i][0];
            Assert.True(site.Furniture.TryGetCell(u, y, v, out var laid));
            Assert.Equal(ChannelGrid.StateOf(first[i], wet[i]), StructureCell.StateOf(laid));
        }
    });

    [Fact]
    public void The_springs_one_outlet_leads_to_the_tiles_and_the_basins_inlet_from_them() => ForAll<RootChannels>((site, room) =>
    {
        var grid = ChannelGrid.Of(room);
        var spring = grid.SpringCellOf(room);
        Assert.Equal(room.Pieces[grid.SpringColumn][0], Beside(spring, Laid(spring, GardenPuzzleBlocks.Spring)));
        var basin = room.Pieces[^1][0] with { Y = room.Room.FloorY };
        Assert.Equal(room.Pieces[grid.LastTile][0], Beside(basin, Laid(basin, GardenPuzzleBlocks.RootBasin) + 2));

        byte Laid(GardenCell cell, ushort block)
        {
            Assert.True(site.Furniture.TryGetCell(cell.U, cell.Y, cell.V, out var laid));
            Assert.Equal(block, StructureCell.BlockOf(laid));
            return StructureCell.StateOf(laid);
        }

        GardenCell Beside(GardenCell cell, int side)
        {
            var (x, z) = site.ToWorld(cell.U, cell.V);
            var (dx, dz) = (side % ChannelGrid.Sides) switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
            var (u, v) = site.ToLocal(x + dx, z + dz);
            return new GardenCell(u, cell.Y, v);
        }
    });

    [Fact]
    public void Nothing_grows_beside_the_root_that_could_be_taken_for_it() => ForAll<RootChannels>((site, room) =>
    {
        var root = room.Pieces[^1][^1];
        Assert.Equal(GardenPuzzleBlocks.WitheredRoot, BlockAt(site, root));
        foreach (var foot in new[] { room.Pieces[^1][0], ChannelGrid.Of(room).SpringCellOf(room) with { Y = room.Room.FloorY + 1 } })
            for (var du = -1; du <= 1; du++)
            for (var dv = -1; dv <= 1; dv++)
            for (var dy = 0; dy <= 1; dy++)
            {
                var cell = new GardenCell(foot.U + du, foot.Y + dy, foot.V + dv);
                var block = BlockAt(site, cell);
                // Crumbs lie flat on the ground before a hidden hole and pass for no plant
                Assert.True(cell == root || block == BlockType.Air || block == GardenPuzzleBlocks.Crumbs || BlockType.IsSolid(block),
                    $"{BlockType.ById[block]?.Name} grows beside the root of {site.Key}");
            }
    });

    [Fact]
    public void Water_crosses_only_where_two_tiles_open_to_each_other() => ForAll<RootChannels>((site, room) =>
    {
        // The rule again from the world's side: which way a tile lies, and which sides its picture opens to
        var grid = ChannelGrid.Of(room);
        var turns = ChannelGrid.SolvingTurnsOf(room);
        var wet = new bool[grid.Count];
        grid.Flood(turns, wet);
        var at = new Dictionary<(int X, int Z), int>();
        for (var i = 0; i < grid.Count; i++) at[site.ToWorld(room.Pieces[i][0].U, room.Pieces[i][0].V)] = i;
        foreach (var ((x, z), tile) in at)
        {
            if (!wet[tile]) continue;
            for (var side = 0; side < ChannelGrid.Sides; side++)
            {
                var (dx, dz) = side switch { 0 => (1, 0), 1 => (0, 1), 2 => (-1, 0), _ => (0, -1) };
                if (Opens(tile, side) && at.TryGetValue((x + dx, z + dz), out var next) && Opens(next, (side + 2) % ChannelGrid.Sides))
                    Assert.True(wet[next], $"the water stops between two open tiles of {site.Key}");
            }
        }

        bool Opens(int tile, int side)
        {
            int[] open = grid.Shapes[tile] switch { ChannelShape.Straight => [0, 2], ChannelShape.Bend => [0, 1], _ => [0, 1, 2] };
            return open.Any(o => (o + turns[tile]) % ChannelGrid.Sides == side);
        }
    });

    [Fact]
    public void The_safe_path_crosses_the_floor_step_by_step_and_never_runs_beside_itself() => ForAll<SafePath>((_, room) =>
    {
        var way = room.Answer.Select(i => room.Pieces[i][0]).ToList();
        for (var i = 0; i < way.Count; i++)
            for (var k = i + 1; k < way.Count; k++)
                Assert.Equal(k == i + 1, Math.Abs(way[i].U - way[k].U) + Math.Abs(way[i].V - way[k].V) == 1);
        // From one end to the other, and not simply straight on
        var columns = ColumnsOf(room);
        Assert.True(room.Answer[0] < columns && room.Answer[^1] >= room.Pieces.Count - columns);
        Assert.True(room.Answer.Select(i => i % columns).Distinct().Count() > 1);
    });

    [Fact]
    public void The_mural_of_the_safe_path_marks_the_tiles_that_hold_and_where_to_start() => ForAll<SafePath>((site, room) =>
    {
        var mural = Assert.Single(site.Furniture.Hints, h => h.For == room.Room.Index).Panel;
        var columns = mural.Columns;
        Assert.Equal(ColumnsOf(room), columns);
        var rows = mural.Glyphs.Length / columns;
        // Its lowest row is the ground before the floor, the one over it the floor's first
        for (var i = 0; i < room.Pieces.Count; i++)
        {
            var icon = mural.Glyphs[(rows - 2 - i / columns) * columns + i % columns].Icon;
            Assert.Equal(room.Answer.Contains(i), icon == GardenIcon.SafeTile);
        }
        var start = Assert.Single(Enumerable.Range(0, columns), c => mural.Glyphs[(rows - 1) * columns + c].Icon == GardenIcon.Footprints);
        Assert.Equal(room.Answer[0], start);
        // The marked stone lies right before that tile
        var first = room.Pieces[room.Answer[0]][0];
        Assert.Contains(new[] { (1, 0), (-1, 0), (0, 1), (0, -1) },
            d => BlockAt(site, new GardenCell(first.U + d.Item1, first.Y, first.V + d.Item2)) == GardenPuzzleBlocks.StartStone);
    });

    [Fact]
    public void From_anywhere_in_a_pit_a_body_can_walk_and_jump_back_out() => ForAll<SafePath>((site, room) =>
    {
        foreach (var pit in site.Furniture.Pits.Where(p => p.LidY == room.Room.FloorY && room.Room.Box.Holds(p.Box.U0, p.Box.V0)))
        {
            var fallen = new List<GardenCell>();
            for (var u = pit.Box.U0; u <= pit.Box.U1; u++)
            for (var v = pit.Box.V0; v <= pit.Box.V1; v++)
                for (var y = pit.FloorY + 1; y <= pit.LidY; y++)
                    if (Stands(new GardenCell(u, y, v))) fallen.Add(new GardenCell(u, y, v));
            Assert.NotEmpty(fallen);
            foreach (var from in fallen) Assert.True(GetsOut(from), $"no way out of the pit of {site.Key} from {from}");
        }

        bool GetsOut(GardenCell from)
        {
            var seen = new HashSet<GardenCell> { from };
            var queue = new Queue<GardenCell>(seen);
            while (queue.TryDequeue(out var at))
            {
                if (at.Y > room.Room.FloorY) return true;
                foreach (var (du, dv) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    for (var rise = -1; rise <= 1; rise++)
                    {
                        var next = new GardenCell(at.U + du, at.Y + rise, at.V + dv);
                        // A jump needs the room over the head it starts from
                        if (Stands(next) && (rise < 1 || IsOpen(at with { Y = at.Y + 2 })) && seen.Add(next)) queue.Enqueue(next);
                    }
            }
            return false;
        }

        bool IsOpen(GardenCell cell) => !BlockType.IsSolid(BlockAt(site, cell));
        bool Stands(GardenCell feet) => IsOpen(feet) && IsOpen(feet with { Y = feet.Y + 1 }) && !IsOpen(feet with { Y = feet.Y - 1 });
    });

    [Fact]
    public void The_climb_goes_up_by_its_vines_and_jumps_alone_do_not_get_there() => ForAll<TallClimb>((site, room) =>
    {
        // The farthest a jump goes over open air, and the highest it and a bounce take a body
        const int gap = 3;
        const int jump = 1;
        const int bounce = 2;
        var goal = room.Pieces[0].Select(c => c with { Y = c.Y + 1 }).ToHashSet();
        Assert.True(goal.Overlaps(Reached(withVines: true)), $"the climb of {site.Key} does not go up to its goal");
        Assert.False(goal.Overlaps(Reached(withVines: false)), $"the climb of {site.Key} can be jumped past its vines");

        HashSet<GardenCell> Reached(bool withVines)
        {
            var box = room.Room.Box;
            var places = new List<GardenCell>();
            for (var u = box.U0; u <= box.U1; u++)
            for (var v = box.V0; v <= box.V1; v++)
            for (var y = room.Room.FloorY + 1; y < room.Room.CeilingY; y++)
            {
                var feet = new GardenCell(u, y, v);
                var isVine = withVines && BlockType.IsClimbable(BlockAt(site, feet));
                var stands = IsOpen(feet) && IsOpen(feet with { Y = y + 1 }) && !IsOpen(feet with { Y = y - 1 });
                if (isVine || stands) places.Add(feet);
            }
            var seen = new HashSet<GardenCell>(places.Where(p => p.Y == room.Room.FloorY + 1));
            var queue = new Queue<GardenCell>(seen);
            while (queue.TryDequeue(out var at))
            {
                var rise = BlockType.BouncesAt(BlockAt(site, at with { Y = at.Y - 1 })) ? bounce : jump;
                foreach (var next in places)
                    if (next.Y - at.Y <= rise && Math.Max(Math.Abs(next.U - at.U), Math.Abs(next.V - at.V)) <= gap + 1 && seen.Add(next))
                        queue.Enqueue(next);
            }
            return seen;
        }

        bool IsOpen(GardenCell cell) => !BlockType.IsSolid(BlockAt(site, cell));
    });

    [Fact]
    public void A_fall_anywhere_in_the_climb_room_is_soft() => ForAll<TallClimb>((site, room) =>
    {
        var box = room.Room.Box;
        for (var u = box.U0; u <= box.U1; u++)
        for (var v = box.V0; v <= box.V1; v++)
            Assert.True(BlockType.SoftLandingAt(BlockAt(site, new GardenCell(u, room.Room.FloorY, v))));
    });

    // The tiles of a row: the first ones that lie side by side in a line
    private static int ColumnsOf(GardenPuzzleRoom room)
    {
        var (first, second) = (room.Pieces[0][0], room.Pieces[1][0]);
        var columns = 2;
        while (room.Pieces[columns][0] == new GardenCell(first.U + columns * (second.U - first.U), first.Y, first.V + columns * (second.V - first.V)))
            columns++;
        return columns;
    }
}

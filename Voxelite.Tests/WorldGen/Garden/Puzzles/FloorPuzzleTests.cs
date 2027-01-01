using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Puzzles;

/// <summary>The holding statues, the root channels, the safe path and the climb as many made-up gardens lay them
/// out.</summary>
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
}

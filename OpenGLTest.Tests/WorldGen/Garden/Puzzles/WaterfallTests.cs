using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Puzzles;

/// <summary>
/// The waterfall rooms of many made-up gardens, read off the cells the world gets: the pool is held in by rock nobody can
/// break while the garden stands, the room is stone but round the water, which keeps to its room, the pedestal shows the key, and the restored key floats where
/// somebody on the rim can take it.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WaterfallTests
{
    private const int Sites = 60;
    private static ushort Petrified => ContentRegistry.RequireBlock("petrified_turf").Id;

    private static void ForRooms(Action<GardenSite, GardenPuzzleRoom> test) => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var rooms = 0;
        foreach (var site in TestGardens.MadeUp(Sites))
        foreach (var room in site.Furniture.Puzzles.Where(p => p.Kind is Waterfall))
        {
            test(site, room);
            rooms++;
        }
        Assert.True(rooms > 0, "no made-up garden holds a waterfall");
    });

    private static int CellAt(GardenSite site, int u, int y, int v)
    {
        var (x, z) = site.ToWorld(u, v);
        return GardenCells.CellAt(site, x, y, z);
    }

    private static ushort BlockAt(GardenSite site, int u, int y, int v) => StructureCell.BlockOf(CellAt(site, u, y, v));

    [Fact]
    public void The_room_is_alive_round_the_water_and_stone_beyond_it() => ForRooms((site, room) =>
    {
        var water = room.Pieces[Waterfall.WaterPiece];
        var (space, box) = (room.Room, room.Room.Box);
        var stone = 0;
        for (var u = box.U0; u <= box.U1; u++)
        for (var v = box.V0; v <= box.V1; v++)
        {
            if (site.Furniture.TryGetCell(u, space.FloorY, v, out _)) continue;
            var floor = BlockAt(site, u, space.FloorY, v);
            var off = water.Min(c => Math.Max(Math.Abs(c.U - u), Math.Abs(c.V - v)));
            // Right before the rim it is always alive, whatever the edge of the ring does
            if (off <= 2) Assert.Equal(GardenPalette.Turf, floor);
            if (floor != GardenPalette.Turf) stone++;
            Assert.True(BlockType.IsSiteLocked(floor));
        }
        Assert.True(stone > 0, "nothing in the room is petrified");
        Assert.DoesNotContain(site.Furniture.Hints, h => h.For == space.Index);
    });

    [Fact]
    public void The_petrified_key_lies_before_every_gate_a_key_or_a_puzzle_opens() => ForRooms((site, room) =>
    {
        Assert.True(room.Room.GivesKey);
        var (u, y, v) = Assert.Single(room.Pieces[Waterfall.PedestalPiece]);
        var at = Assert.Single(site.Layout.Spaces, s => s.Holds(u, y, v)).Index;
        while (at != site.Layout.HubOf(room.Room.Floor).Index)
        {
            var way = Assert.Single(site.Layout.Links, l => l.B == at);
            Assert.True(way.Kind is GardenGateKind.Open or GardenGateKind.Fight, $"the petrified key of {site.Key} lies behind a {way.Kind} gate");
            at = way.A;
        }
    });

    [Fact]
    public void Nothing_is_petrified_outside_the_waterfalls_room() => ForRooms((site, room) =>
    {
        foreach (var space in site.Layout.Spaces.Where(s => site.Furniture.PuzzleOf(s.Index)?.Kind is not Waterfall))
        for (var u = space.Box.U0; u <= space.Box.U1; u++)
        for (var v = space.Box.V0; v <= space.Box.V1; v++)
            Assert.False(BlockAt(site, u, space.FloorY, v) == Petrified, $"{space.Kind} {space.Index} has a stone floor");
    });

    [Fact]
    public void The_pool_is_held_in_by_locked_rock() => ForRooms((site, room) =>
    {
        var water = room.Pieces[Waterfall.WaterPiece];
        var level = water.Min(c => c.Y);
        foreach (var (u, y, v) in water)
        {
            Assert.True(room.Room.Holds(u, y, v));
            Assert.True(BlockType.Restores(BlockAt(site, u, y, v)));
            AssertHeld(u, y - 1, v);
            if (y > level) continue;
            AssertHeld(u + 1, y, v);
            AssertHeld(u - 1, y, v);
            AssertHeld(u, y, v + 1);
            AssertHeld(u, y, v - 1);
        }

        void AssertHeld(int u, int y, int v)
        {
            var block = BlockAt(site, u, y, v);
            Assert.True(BlockType.Restores(block) || (BlockType.IsSolid(block) && BlockType.IsSiteLocked(block)),
                $"the pool of {site.Key} is open at {(u, y, v)}");
        }
    });

    [Fact]
    public void Every_cell_of_the_water_is_known_as_the_puzzles_own() => ForRooms((site, room) =>
    {
        var known = room.Pieces[Waterfall.WaterPiece].ToHashSet();
        var box = room.Room.Box;
        var falls = 0;
        for (var u = box.U0; u <= box.U1; u++)
        for (var v = box.V0; v <= box.V1; v++)
        for (var y = room.Room.FloorY; y <= room.Room.CeilingY; y++)
        {
            var cell = CellAt(site, u, y, v);
            Assert.Equal(known.Contains(new GardenCell(u, y, v)), BlockType.Restores(StructureCell.BlockOf(cell)));
            if (known.Contains(new GardenCell(u, y, v)) && FluidState.IsFalling(StructureCell.StateOf(cell))) falls++;
        }
        Assert.True(falls > 0);
    });

    [Fact]
    public void The_pedestal_stands_in_another_place_with_the_key_on_it() => ForRooms((site, room) =>
    {
        var (u, y, v) = Assert.Single(room.Pieces[Waterfall.PedestalPiece]);
        Assert.False(room.Room.Holds(u, y, v));
        Assert.Equal(StructureCell.Pack(WaterfallBlocks.Pedestal, WaterfallBlocks.KeyThere), CellAt(site, u, y, v));
        Assert.True(BlockType.IsSiteLocked(WaterfallBlocks.Pedestal));
        Assert.False(BlockType.IsSolid(BlockAt(site, u, y + 1, v)));
    });

    [Fact]
    public void The_restored_key_can_be_taken_from_the_rim() => ForRooms((site, room) =>
    {
        var spot = GardenKeys.SpotOf(site, room.Room);
        var pool = room.KeyOver!.Value;
        Assert.Contains(pool, room.Pieces[Waterfall.WaterPiece]);
        var stands = new List<Vector3>();
        foreach (var (du, dv) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            if (!BlockType.IsSolid(BlockAt(site, pool.U + du, pool.Y, pool.V + dv))
                || BlockType.IsSolid(BlockAt(site, pool.U + du, pool.Y + 1, pool.V + dv))
                || BlockType.IsSolid(BlockAt(site, pool.U + du, pool.Y + 2, pool.V + dv))) continue;
            var (x, z) = site.ToWorld(pool.U + du, pool.V + dv);
            stands.Add(StubTarget.EyeAt(new Vector3(x + 0.5f, pool.Y + 1, z + 0.5f)));
        }
        Assert.Contains(stands, eye => GardenKeys.InReach(spot, eye));
    });
}

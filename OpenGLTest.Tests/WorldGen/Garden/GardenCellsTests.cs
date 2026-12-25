using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden;

/// <summary>
/// A garden's cells over made-up sites of every facing: the walls round its spaces are whole and locked with the mouth the
/// one opening, a body can walk from the mouth over every step and into every room once the gates are open, no turf a body
/// stands on is dark, the treasury holds its one chest, and a closed gate fills its doorway.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenCellsTests
{
    private const int Sites = 12;

    private static void ForSites(Action<GardenSite> test) => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        foreach (var site in TestGardens.MadeUp(Sites)) test(site);
    });

    private static ushort Block(GardenSite site, int u, int y, int v)
    {
        var (x, z) = site.ToWorld(u, v);
        var cell = GardenCells.CellAt(site, x, y, z);
        Assert.True(cell >= 0, $"the garden writes nothing at local ({u}, {y}, {v})");
        return StructureCell.BlockOf(cell);
    }

    private static bool InAnySpace(GardenSite site, int u, int y, int v)
    {
        foreach (var space in site.Layout.Spaces)
            if (space.Holds(u, y, v)) return true;
        return false;
    }

    // The one part of the walls that gives way to digging, and what lies behind it
    private static bool InAnyNook(GardenSite site, int u, int y, int v)
    {
        foreach (var nook in site.Layout.Nooks)
            if (nook.Holds(u, y, v) || nook.IsPatch(u, y, v)) return true;
        return false;
    }

    // A puzzle's pit and the floor over it, open in places
    private static bool InAnyPit(GardenSite site, int u, int y, int v)
    {
        foreach (var pit in site.Furniture.Pits)
            if (pit.HoldsOrCovers(u, y, v)) return true;
        return false;
    }

    private static bool InAnyDoorway(GardenSite site, int u, int y, int v)
    {
        foreach (var link in site.Layout.Links)
            if (y >= link.FloorY && y <= link.FloorY + GardenConfig.GateRows + 1 && link.TryLocate(u, v, out _, out _)) return true;
        return false;
    }

    private static bool IsGate(GardenSite site, int u, int y, int v)
    {
        foreach (var link in site.Layout.Links)
            if (link.IsGateCell(u, y, v)) return true;
        return false;
    }

    [Fact]
    public void Every_wall_cell_round_a_space_is_solid_and_locked_with_the_mouth_the_one_way_in() => ForSites(site =>
    {
        foreach (var space in site.Layout.Spaces)
        {
            var box = space.Box.Grown(GardenConfig.ShellBlocks);
            for (var u = box.U0; u <= box.U1; u++)
            for (var v = box.V0; v <= box.V1; v++)
            for (var y = space.FloorY - GardenConfig.ShellBlocks + 1; y <= space.CeilingY + GardenConfig.ShellBlocks; y++)
            {
                if (u < GardenMouth.FaceU || InAnySpace(site, u, y, v) || InAnyDoorway(site, u, y, v) || InAnyNook(site, u, y, v)
                    || InAnyPit(site, u, y, v)) continue;
                var block = Block(site, u, y, v);
                Assert.True(BlockType.IsSolid(block) && BlockType.IsSiteLocked(block),
                    $"{BlockType.ById[block]?.Name ?? "air"} in the wall of {space.Kind} at ({u}, {y}, {v})");
            }
        }
        // And the mouth is open at a body's height
        Assert.False(BlockType.IsSolid(Block(site, GardenMouth.FaceU, site.BaseY + 1, 0)));
        Assert.False(BlockType.IsSolid(Block(site, GardenMouth.FaceU, site.BaseY + 2, 0)));
    });

    [Fact]
    public void Every_cell_round_a_pit_is_solid_and_locked() => TestGardens.InDynamicWorld(WorldSeed.Default, () =>
    {
        var pits = 0;
        foreach (var site in TestGardens.MadeUp(5 * Sites))
        foreach (var pit in site.Furniture.Pits)
        {
            pits++;
            var box = pit.Box.Grown(GardenConfig.ShellBlocks);
            for (var u = box.U0; u <= box.U1; u++)
            for (var v = box.V0; v <= box.V1; v++)
            for (var y = pit.FloorY - GardenConfig.ShellBlocks + 1; y <= pit.LidY; y++)
            {
                if (pit.HoldsOrCovers(u, y, v)) continue;
                // Not even another space may show through its walls
                Assert.False(InAnySpace(site, u, y, v), $"a pit of {site.Key} breaks into a space at ({u}, {y}, {v})");
                var block = Block(site, u, y, v);
                Assert.True(BlockType.IsSolid(block) && BlockType.IsSiteLocked(block),
                    $"{BlockType.ById[block]?.Name ?? "air"} in the wall of a pit at ({u}, {y}, {v})");
            }
        }
        Assert.True(pits > 0, "no garden had a pit");
    });

    [Fact]
    public void A_closed_gate_fills_its_doorway_with_unbreakable_blocks() => ForSites(site =>
    {
        foreach (var link in site.Layout.Links)
        foreach (var (u, y, v) in link.GateCells)
        {
            Assert.True(link.IsGateCell(u, y, v));
            var block = Block(site, u, y, v);
            Assert.True(BlockType.IsSolid(block) && BlockType.IsUnbreakable(block), $"{BlockType.ById[block]?.Name} in a gate");
        }
    });

    [Fact]
    public void With_the_gates_open_a_body_walks_from_the_mouth_to_every_room() => ForSites(site =>
    {
        var start = (GardenMouth.FaceU, site.BaseY + 1, 0);
        var seen = new HashSet<(int U, int Y, int V)> { start };
        var queue = new Queue<(int U, int Y, int V)>(seen);
        var open = new Dictionary<(int, int, int), bool>();
        while (queue.TryDequeue(out var at))
        {
            foreach (var (du, dv) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int u = at.U + du, v = at.V + dv;
                // A step up needs the room to rise in, a step down one row as well
                if (u < GardenMouth.FaceU) continue;
                for (var y = at.Y + 1; y >= at.Y - 1; y--)
                {
                    if (!Stands(u, y, v) || (y > at.Y && !Open(at.U, at.Y + 2, at.V)) || (y < at.Y && !Open(u, at.Y + 1, v))) continue;
                    if (seen.Add((u, y, v))) queue.Enqueue((u, y, v));
                    break;
                }
            }
        }

        foreach (var space in site.Layout.Spaces)
        {
            if (space.Kind == GardenSpaceKind.Stair) continue;
            // The middle, or beside the furniture on it, or a low mound of turf there
            Assert.True(seen.Contains((space.Box.CenterU, space.FloorY + 1, space.Box.CenterV))
                        || seen.Contains((space.Box.CenterU, space.FloorY + 1, space.Box.CenterV + 1))
                        || seen.Contains((space.Box.CenterU, space.FloorY + 2, space.Box.CenterV)),
                $"{space.Kind} {space.Index} on floor {space.Floor} cannot be walked to");
        }

        bool Stands(int u, int y, int v) => Open(u, y, v) && Open(u, y + 1, v) && !Open(u, y - 1, v);

        bool Open(int u, int y, int v)
        {
            if (open.TryGetValue((u, y, v), out var known)) return known;
            var inside = InAnySpace(site, u, y, v) || InAnyDoorway(site, u, y, v);
            return open[(u, y, v)] = inside && (IsGate(site, u, y, v) || !BlockType.IsSolid(Block(site, u, y, v)));
        }
    });

    [Fact]
    public void The_treasury_holds_one_great_chest_a_body_can_step_up_to() => ForSites(site =>
    {
        var space = site.Layout.Treasury;
        var chests = 0;
        for (var u = space.Box.U0; u <= space.Box.U1; u++)
        for (var v = space.Box.V0; v <= space.Box.V1; v++)
        for (var y = space.FloorY + 1; y <= space.CeilingY; y++)
        {
            if (Block(site, u, y, v) != GardenPalette.TreasuryChest) continue;
            chests++;
            Assert.Equal(space.FloorY + 1, y);
            Assert.False(BlockType.IsSolid(Block(site, u, y + 1, v)), "the chest cannot open");
            Assert.Contains(new[] { (1, 0), (-1, 0), (0, 1), (0, -1) }, side =>
                !BlockType.IsSolid(Block(site, u + side.Item1, y, v + side.Item2)) && !BlockType.IsSolid(Block(site, u + side.Item1, y + 1, v + side.Item2)));
        }
        Assert.Equal(1, chests);
    });

    [Fact]
    public void No_turf_a_body_can_stand_on_is_dark() => ForSites(site =>
    {
        // Light falls one step a block through every open cell of the space, from its own lights alone
        foreach (var space in site.Layout.Spaces)
        {
            var light = new Dictionary<(int U, int Y, int V), int>();
            var byLevel = new Queue<(int U, int Y, int V)>[16];
            for (var i = 0; i < byLevel.Length; i++) byLevel[i] = new Queue<(int, int, int)>();
            var stands = new List<(int U, int Y, int V)>();
            var box = space.Box;
            for (var u = box.U0; u <= box.U1; u++)
            for (var v = box.V0; v <= box.V1; v++)
            for (var y = space.FloorY + 1; y <= space.CeilingY; y++)
            {
                var block = Block(site, u, y, v);
                if (!BlockType.PassesLightById[block]) continue;
                int emission = BlockType.Emission[block];
                light[(u, y, v)] = emission;
                byLevel[emission].Enqueue((u, y, v));
                if (!BlockType.IsSolid(block) && IsFloor(Block(site, u, y - 1, v))) stands.Add((u, y, v));
            }
            for (var level = 15; level > 1; level--)
                while (byLevel[level].TryDequeue(out var at))
                {
                    if (light[at] != level) continue;
                    foreach (var (du, dy, dv) in new[] { (1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1) })
                    {
                        var next = (at.U + du, at.Y + dy, at.V + dv);
                        if (!light.TryGetValue(next, out var had) || had >= level - 1) continue;
                        light[next] = level - 1;
                        byLevel[level - 1].Enqueue(next);
                    }
                }

            Assert.NotEmpty(stands);
            Assert.All(stands, at => Assert.True(light[at] > 0, $"dark turf at {at} in {space.Kind} {space.Index} ({space.Purpose})"));
        }

        static bool IsFloor(ushort block) => block == GardenPalette.Turf || block == GardenPuzzleBlocks.Moss;
    });
}

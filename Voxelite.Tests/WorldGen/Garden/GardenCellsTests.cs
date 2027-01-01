using System;
using System.Collections.Generic;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden;

/// <summary>A garden's cells over made-up sites of every facing.</summary>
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
}

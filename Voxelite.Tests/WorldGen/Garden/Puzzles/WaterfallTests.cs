using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Garden;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden.Puzzles;

/// <summary>The waterfall rooms of many made-up gardens, read off the cells the world gets.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WaterfallTests
{
    private const int Sites = 60;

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

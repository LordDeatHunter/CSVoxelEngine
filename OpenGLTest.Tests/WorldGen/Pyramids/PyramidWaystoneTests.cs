using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Shapes;
using VoxelEngine.Content.Structures;
using VoxelEngine.Simulation.Waystones;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Pyramids;

/// <summary>
/// The pyramid's one waystone over many sites (every entrance face, buried side, size and base row): exactly one in the
/// whole pyramid, in the entry hall straight down the tunnel from the doorway, both halves written by one chunk and
/// locked with the pyramid, a body two wide walking round it to every way on, and a traveler landing inside the hall
/// ahead of it, looking on toward the main path's next room rather than at a blank wall.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PyramidWaystoneTests
{
    // Sites over every entrance face, buried side and size, their base rows sweeping a whole chunk's height so the
    // stone falls on every row of a chunk (the raised dais included)
    private static IEnumerable<PyramidSite> Sites(int count)
    {
        for (var i = 0; i < count; i++)
        {
            var hash = SplitMix64.Hash(i, 7 * i, 0x5E88);
            var halfWidth = PyramidConfig.MinHalfWidth + i * 7 % (PyramidConfig.MaxHalfWidth - PyramidConfig.MinHalfWidth + 1);
            yield return new PyramidSite(i, -i, 6000 + i * 3000, 3000, 8 + i, halfWidth, i & 3, i % 3, hash);
        }
    }

    private static void InDynamicWorld(Action test)
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            TestContent.EnsureLoaded();
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            test();
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    private static ushort Block(PyramidSite site, int u, int y, int v)
    {
        var cell = PyramidCells.CellAtLocal(site, u, y, v);
        return cell >= 0 ? StructureCell.BlockOf(cell) : BlockType.Air;
    }

    private static int Floor(int world) => (int)Math.Floor(world / (double)Chunk.Size);

    [Fact]
    public void Every_pyramid_holds_exactly_one_waystone_written_whole_by_one_chunk() => InDynamicWorld(() =>
    {
        foreach (var site in Sites(12))
        {
            // Every chunk of the pyramid, stamped as the world stamps it: one lower half, one upper half over it
            var lowers = new List<(int X, int Y, int Z)>();
            var uppers = new List<(int X, int Y, int Z)>();
            for (var cx = Floor(site.CenterX - site.Reach); cx <= Floor(site.CenterX + site.Reach); cx++)
            for (var cz = Floor(site.CenterZ - site.Reach); cz <= Floor(site.CenterZ + site.Reach); cz++)
            for (var cy = Floor(site.BottomY); cy <= Floor(site.WriteTopY); cy++)
            {
                var blocks = new ushort[Chunk.BlockCount];
                byte[]? state = null;
                PyramidCells.StampSite(blocks, ref state, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size, site);
                var chunkLowers = 0;
                var chunkUppers = 0;
                for (var lx = 0; lx < Chunk.Size; lx++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                for (var lz = 0; lz < Chunk.Size; lz++)
                {
                    var id = blocks[Chunk.Idx(lx, ly, lz)];
                    var cell = (cx * Chunk.Size + lx, cy * Chunk.Size + ly, cz * Chunk.Size + lz);
                    if (BlockType.ById[id] is { Waystone: true }) { lowers.Add(cell); chunkLowers++; }
                    else if (BlockType.ById[id] is { LowerHalfId: not 0 } half && BlockType.ById[half.LowerHalfId] is { Waystone: true })
                    {
                        uppers.Add(cell);
                        chunkUppers++;
                    }
                }
                // A chunk writes a whole stone or none of it, so a world keeping an older chunk never gets half a stone
                Assert.Equal(chunkLowers, chunkUppers);
            }

            var lower = Assert.Single(lowers);
            var upper = Assert.Single(uppers);
            Assert.Equal((lower.X, lower.Y + 1, lower.Z), upper);
            Assert.Equal(site.Features.Waystone, lower);
            // The lock covers it as it covers the pyramid's bricks
            var lowerId = StructureCell.BlockOf(PyramidCells.CellAt(site, lower.X, lower.Y, lower.Z));
            Assert.True(BlockType.IsSiteLocked(lowerId));
            Assert.True(BlockType.IsSiteLocked(BlockType.ById[lowerId]!.UpperHalfId));
            Assert.True(site.Holds(lower.X, lower.Y, lower.Z));
        }
    });

    [Fact]
    public void The_waystone_stands_in_the_entry_hall_on_the_way_in_in_sight_of_the_doorway() => InDynamicWorld(() =>
    {
        foreach (var site in Sites(40))
        {
            var layout = site.Layout;
            var entry = layout.EntryRoom;
            // The entry hall is the first room of the main path, and the stone stands inside it: never a room of its own
            Assert.Equal(entry.Index, layout.MainPath[0]);
            var (x, y, z) = site.Features.Waystone;
            var (u, v) = site.ToLocal(x, z);
            Assert.True(entry.Covers(u, v));
            Assert.Same(entry, site.Features.RoomAt(x, y, z));

            // Nothing stands between the doorway on the face and the stone, so it is seen from the doorway
            for (var along = -site.HalfWidth; along < u; along++)
                Assert.False(BlockType.IsSolid(Block(site, along, y, v)), $"cell {along} blocks the view down the tunnel");
            for (var along = -site.HalfWidth; along < u; along++)
                Assert.False(BlockType.IsSolid(Block(site, along, y + 1, v)));
        }
    });

    // Whether a body stands in local column (u, v) of the floor row floorY: a solid floor under two cells it may stand in
    private static bool Walkable(PyramidSite site, int u, int floorY, int v) =>
        BlockType.IsSolid(Block(site, u, floorY, v)) && !BlockType.IsSolid(Block(site, u, floorY + 1, v))
        && !BlockType.IsSolid(Block(site, u, floorY + 2, v));

    [Fact]
    public void A_body_two_wide_walks_from_the_doorway_round_the_waystone_to_every_way_on() => InDynamicWorld(() =>
    {
        foreach (var site in Sites(40))
        {
            var entry = site.Layout.EntryRoom;
            var floorY = entry.FloorY;
            int u0 = entry.U0 - 1, u1 = entry.U1, v0 = entry.V0 - 1, v1 = entry.V1;
            // A square of 2 x 2 columns with its low corner at (u, v), every column of it walkable
            bool Square(int u, int v) => u >= u0 && u <= u1 && v >= v0 && v <= v1
                && Walkable(site, u, floorY, v) && Walkable(site, u + 1, floorY, v)
                && Walkable(site, u, floorY, v + 1) && Walkable(site, u + 1, floorY, v + 1);

            // From the tunnel's mouth in the near wall
            var start = (U: entry.U0 - 1, V: entry.CenterV - 1);
            Assert.True(Square(start.U, start.V));
            var reached = new HashSet<(int U, int V)> { start };
            var queue = new Queue<(int U, int V)>([start]);
            while (queue.Count > 0)
            {
                var (u, v) = queue.Dequeue();
                foreach (var (du, dv) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    var next = (u + du, v + dv);
                    if (Square(next.Item1, next.Item2) && reached.Add(next)) queue.Enqueue(next);
                }
            }

            // Past the stone on both sides, and on to the far side of it
            var (wx, _, wz) = site.Features.Waystone;
            var (wu, wv) = site.ToLocal(wx, wz);
            Assert.Contains(reached, s => s.U > wu + 1 && s.V > wv);
            Assert.Contains(reached, s => s.U > wu + 1 && s.V + 1 < wv);
            // And into every other doorway of the hall: the middle of its mouth in the wall
            foreach (var (du, dv) in new[] { (1, 0), (0, 1), (0, -1) })
            {
                if (!entry.HasDoor(du, dv)) continue;
                var mouth = (U: du > 0 ? entry.U1 + 1 : entry.CenterU, V: dv > 0 ? entry.V1 + 1 : dv < 0 ? entry.V0 - 1 : entry.CenterV);
                Assert.Contains(reached, s => s.U <= mouth.U && mouth.U <= s.U + 1 && s.V <= mouth.V && mouth.V <= s.V + 1);
            }
        }
    });

    // The pyramid's own cells as the arrival search reads them: off the pyramid, ground under its base and air over it
    private sealed class SiteCells(PyramidSite site) : IArrivalCells
    {
        public ArrivalCell At(int x, int y, int z)
        {
            var cell = PyramidCells.CellAt(site, x, y, z);
            if (cell < 0) return y < site.BaseY ? ArrivalCell.Solid : ArrivalCell.Open;
            var id = StructureCell.BlockOf(cell);
            if (BlockType.IsFluid(id)) return ArrivalCell.Blocked;
            return BlockType.IsSolid(id) ? ArrivalCell.Solid : ArrivalCell.Open;
        }

        public (int X, int Z)? LookOf(int x, int y, int z)
        {
            var cell = PyramidCells.CellAt(site, x, y, z);
            if (cell < 0 || BlockType.ById[StructureCell.BlockOf(cell)] is not { Waystone: true, HasHorizontalFacing: true })
                return null;
            var front = HorizontalFacing.FrontOf(StructureCell.StateOf(cell) & 3);
            return ((int)MathF.Round(front.X), (int)MathF.Round(front.Z));
        }
    }

    [Fact]
    public void A_traveler_lands_inside_the_entry_hall_ahead_of_the_stone_looking_on_into_the_dungeon() => InDynamicWorld(() =>
    {
        foreach (var site in Sites(40))
        {
            var waystone = site.Features.Waystone;
            var spot = WaystoneArrival.Find(new SiteCells(site), waystone);

            Assert.Equal(WaystoneArrivalStatus.Found, spot.Status);
            var (fx, fz) = ((int)MathF.Floor(spot.Feet.X), (int)MathF.Floor(spot.Feet.Z));
            var (u, v) = site.ToLocal(fx, fz);
            Assert.True(site.Layout.EntryRoom.Covers(u, v));
            // The way on: from the stone toward the main path's next room, which the entry hall opens into
            var next = site.Layout.Rooms[site.Layout.MainPath[1]];
            var (nx, nz) = site.ToWorld(next.CenterU, next.CenterV);
            var wayOn = Vector2.Normalize(new Vector2(nx - waystone.X, nz - waystone.Z));
            var offset = new Vector2(spot.Feet.X - (waystone.X + 0.5f), spot.Feet.Z - (waystone.Z + 0.5f));
            Assert.True(Vector2.Dot(offset, wayOn) > 0.5f, "the traveler lands ahead of the stone, on its way-on side");
            var look = Vector3Utils.FromYaw(spot.Yaw!.Value);
            Assert.True(Vector2.Dot(new Vector2(look.X, look.Z), wayOn) > 0.7f, "the traveler looks on into the dungeon");
        }
    });
}

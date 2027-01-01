using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Pyramids;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Pyramids;

/// <summary>The pyramid's dungeon rules over many seeded layouts.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PyramidLayoutTests
{
    // Layouts from many site hashes, sizes and entrance sides (a layout is a pure function of its site)
    private static IEnumerable<PyramidSite> Sites()
    {
        for (var i = 0; i < 40; i++)
        {
            var hash = SplitMix64.Hash(i, -i, 0x5E88);
            var halfWidth = PyramidConfig.MinHalfWidth + i % (PyramidConfig.MaxHalfWidth - PyramidConfig.MinHalfWidth + 1);
            yield return new PyramidSite(i, -i, 4000 + i * 3000, -2000, 20, halfWidth, i & 3, i % 3, hash);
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

    // The rooms reachable from the entry through links of the allowed kinds
    private static HashSet<int> Reachable(PyramidLayout layout, Func<PyramidLinkKind, bool> passable)
    {
        var seen = new HashSet<int> { layout.EntryRoom.Index };
        var queue = new Queue<int>(seen);
        while (queue.Count > 0)
        {
            var room = queue.Dequeue();
            foreach (var link in layout.Links)
            {
                if (!passable(link.Kind)) continue;
                var other = link.A == room ? link.B : link.B == room ? link.A : -1;
                if (other >= 0 && seen.Add(other)) queue.Enqueue(other);
            }
        }
        return seen;
    }

    private static bool Open(PyramidLinkKind kind) => kind is PyramidLinkKind.Door or PyramidLinkKind.Stair;

    [Fact]
    public void The_main_path_walks_from_the_entry_to_the_burial_chamber_through_open_ways_only() => InDynamicWorld(() =>
    {
        foreach (var site in Sites())
        {
            var layout = site.Layout;
            var path = layout.MainPath;
            Assert.Equal(layout.EntryRoom.Index, path[0]);
            Assert.Contains(layout.Chamber.Index, path);
            for (var i = 1; i < path.Count; i++)
            {
                var (a, b) = (path[i - 1], path[i]);
                Assert.Contains(layout.Links, l => Open(l.Kind) && (l.A == a && l.B == b || l.A == b && l.B == a));
            }
            Assert.Contains(layout.Chamber.Index, Reachable(layout, Open));
        }
    });

    [Fact]
    public void Every_room_is_reachable_and_the_treasury_only_through_the_seal() => InDynamicWorld(() =>
    {
        foreach (var site in Sites())
        {
            var layout = site.Layout;
            Assert.Equal(layout.Rooms.Count, Reachable(layout, _ => true).Count);
            Assert.DoesNotContain(layout.Treasury.Index, Reachable(layout, k => k != PyramidLinkKind.Sealed));
            var seal = Assert.Single(layout.Links, l => l.Kind == PyramidLinkKind.Sealed);
            Assert.Equal(new[] { layout.Chamber.Index, layout.Treasury.Index }.Order(), new[] { seal.A, seal.B }.Order());
        }
    });

    [Fact]
    public void The_chunk_stamp_writes_what_the_point_query_answers_across_every_seam() => InDynamicWorld(() =>
    {
        foreach (var site in Sites().Take(4))
        {
            var reach = site.HalfWidth + 16;
            for (var cx = Floor(site.CenterX - reach); cx <= Floor(site.CenterX + reach); cx++)
            for (var cz = Floor(site.CenterZ - reach); cz <= Floor(site.CenterZ + reach); cz++)
            for (var cy = Floor(site.BottomY); cy <= Floor(site.WriteTopY); cy++)
            {
                var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                byte[]? state = null;
                PyramidCells.StampSite(blocks, ref state, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size, site);
                for (var lx = 0; lx < Chunk.Size; lx++)
                for (var ly = 0; ly < Chunk.Size; ly++)
                for (var lz = 0; lz < Chunk.Size; lz++)
                {
                    var cell = PyramidCells.CellAt(site, cx * Chunk.Size + lx, cy * Chunk.Size + ly, cz * Chunk.Size + lz);
                    var expected = cell >= 0 ? StructureCell.BlockOf(cell) : BlockType.Air;
                    Assert.Equal(expected, blocks[Chunk.Idx(lx, ly, lz)]);
                }
            }
        }
    });

    private static int Floor(int world) => (int)Math.Floor(world / (double)Chunk.Size);
}

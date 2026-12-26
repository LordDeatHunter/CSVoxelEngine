using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden;

/// <summary>
/// The rules of a garden's layout over many sites and seeds: the hill and the plate cover every room, hall and stair with
/// their walls and more on every side but at the mouth; the spaces form one tree from the mouth to the treasury and never
/// cut into each other; every upper floor has its rooms to finish and one symbol gate; and whatever order the shared keys
/// are spent in, every room can be opened.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class GardenLayoutTests
{
    private static readonly int[] Seeds = [WorldSeed.Default, 42, 9001];
    private const int SitesPerSeed = 40;

    private static void ForManySites(Action<GardenSite> test)
    {
        foreach (var seed in Seeds)
            TestGardens.InDynamicWorld(seed, () =>
            {
                foreach (var site in TestGardens.MadeUp(SitesPerSeed)) test(site);
            });
    }

    [Fact]
    public void Every_space_and_its_walls_lie_under_the_hill_or_in_the_island_but_at_the_mouth() => ForManySites(site =>
    {
        const int cover = GardenConfig.ShellBlocks + GardenConfig.CoverBlocks;
        foreach (var space in site.Layout.Spaces)
        {
            var box = space.Box.Grown(cover);
            for (var u = box.U0; u <= box.U1; u++)
            for (var v = box.V0; v <= box.V1; v++)
            {
                // The tunnel comes out of the hill here: the one place that may, and must, be open
                if (space.Kind == GardenSpaceKind.Entrance && u < GardenMouth.FaceU) continue;
                var (x, z) = site.ToWorld(u, v);
                int bottom = 0, top = 0;
                Assert.True(GardenShape.ShapeColumn(site, x, z, false, 0, ref bottom, ref top), $"no land over {space.Kind}");
                Assert.True(top >= space.CeilingY + cover, $"{space.Kind} {space.Index} of {site.Key} peeks out on top");
                Assert.True(bottom <= space.FloorY - cover + 1, $"{space.Kind} {space.Index} of {site.Key} peeks out below");
            }
        }
    });

    [Fact]
    public void The_spaces_are_one_tree_from_the_mouth_with_a_whole_wall_between_any_two() => ForManySites(site =>
    {
        var layout = site.Layout;
        foreach (var space in layout.Spaces)
        {
            // One way in to every space, and following those back always comes out at the mouth: no ring, nothing cut off
            var at = space.Index;
            for (var steps = 0; at != layout.Entrance.Index; steps++)
            {
                Assert.True(steps < layout.Spaces.Count, $"{space.Kind} {space.Index} is cut off from the mouth");
                at = Assert.Single(layout.Links, l => l.B == at).A;
            }
        }
        Assert.DoesNotContain(layout.Links, l => l.B == layout.Entrance.Index);

        for (var i = 0; i < layout.Spaces.Count; i++)
        for (var j = i + 1; j < layout.Spaces.Count; j++)
        {
            GardenSpace a = layout.Spaces[i], b = layout.Spaces[j];
            var overlapInHeight = a.FloorY - GardenConfig.ShellBlocks < b.CeilingY && b.FloorY - GardenConfig.ShellBlocks < a.CeilingY;
            Assert.True(!overlapInHeight || a.Box.IsApart(b.Box, GardenConfig.ShellBlocks), $"{a.Kind} cuts into {b.Kind}");
        }
    });

    [Fact]
    public void Every_nook_lies_under_cover_behind_its_own_whole_walls() => ForManySites(site =>
    {
        const int cover = GardenConfig.ShellBlocks + GardenConfig.CoverBlocks;
        var layout = site.Layout;
        foreach (var nook in layout.Nooks)
        {
            Assert.Same(nook, layout.NookOf(nook.Room));
            var box = nook.Box.Grown(cover);
            for (var u = box.U0; u <= box.U1; u++)
            for (var v = box.V0; v <= box.V1; v++)
            {
                var (x, z) = site.ToWorld(u, v);
                int bottom = 0, top = 0;
                Assert.True(GardenShape.ShapeColumn(site, x, z, false, 0, ref bottom, ref top) && top >= nook.CeilingY + cover
                            && bottom <= nook.FloorY - cover + 1, $"nook {nook.Index} of {site.Key} peeks out");
            }
            Assert.DoesNotContain(layout.Spaces, s => Meet(s.FloorY, s.CeilingY) && !nook.Box.IsApart(s.Box, GardenConfig.ShellBlocks));
            Assert.DoesNotContain(layout.Nooks, n => n != nook && Meet(n.FloorY, n.CeilingY) && !nook.Box.IsApart(n.Box, GardenConfig.ShellBlocks));

            bool Meet(int floorY, int ceilingY) =>
                floorY - GardenConfig.ShellBlocks < nook.CeilingY && nook.FloorY - GardenConfig.ShellBlocks < ceilingY;
        }
    });

    [Fact]
    public void Every_upper_floor_has_a_puzzle_a_fight_and_a_key_and_one_symbol_gate() => ForManySites(site =>
    {
        for (var floor = 1; floor <= 2; floor++)
        {
            var purposes = site.Layout.RoomsOf(floor).Select(r => r.Purpose).ToList();
            Assert.DoesNotContain(GardenRoomPurpose.None, purposes);
            Assert.Contains(GardenRoomPurpose.Puzzle, purposes);
            Assert.Contains(GardenRoomPurpose.Fight, purposes);
            Assert.Contains(purposes, HidesOrShowsAKey);
            Assert.Single(site.Layout.Links, l => l.Kind == GardenGateKind.Symbol && site.Layout.Spaces[l.A].Floor == floor);
            Assert.All(site.Layout.RoomsOf(floor).Where(r => HidesOrShowsAKey(r.Purpose)), r => Assert.True(r.GivesKey));
        }
        Assert.Single(site.Layout.Links, l => l.Kind == GardenGateKind.Boss && l.B == site.Layout.Treasury.Index);
    });

    private static bool HidesOrShowsAKey(GardenRoomPurpose purpose) => purpose is GardenRoomPurpose.Key or GardenRoomPurpose.Falls;

    [Fact]
    public void A_floor_hands_out_a_key_for_each_of_its_key_gates_and_none_to_spare() => ForManySites(site =>
    {
        for (var floor = 1; floor <= 2; floor++)
        {
            var gates = site.Layout.Links.Count(l => l.Kind == GardenGateKind.Key && site.Layout.Spaces[l.A].Floor == floor);
            Assert.True(gates > 0, $"floor {floor} of {site.Key} has nothing to unlock");
            Assert.Equal(gates, site.Layout.Spaces.Count(s => s.Floor == floor && s.GivesKey));
        }
    });

    [Fact]
    public void A_gate_opens_for_what_the_room_before_it_asks() => ForManySites(site =>
    {
        foreach (var link in site.Layout.Links.Where(l => site.Layout.Spaces[l.B].Kind == GardenSpaceKind.Room))
        {
            var before = site.Layout.Spaces[link.A].Purpose;
            Assert.Equal(before == GardenRoomPurpose.Puzzle, link.Kind == GardenGateKind.Puzzle);
            Assert.Equal(before == GardenRoomPurpose.Fight, link.Kind == GardenGateKind.Fight);
        }
    });

    [Fact]
    public void No_order_of_spending_the_keys_can_strand_the_players() => ForManySites(site =>
    {
        for (var floor = 1; floor <= 2; floor++) SpendInEveryOrder(site.Layout, floor, []);
    });

    // Plays the floor on from the locks opened so far: every room reachable is finished and hands out its key, and then
    // every shut lock in reach is opened in turn, each a branch of its own
    private static void SpendInEveryOrder(GardenLayout layout, int floor, HashSet<int> opened)
    {
        var reached = new HashSet<int> { layout.HubOf(floor).Index };
        var keys = -opened.Count;
        var locks = new List<int>();
        foreach (var link in layout.Links)
        {
            // The symbol gate leaves the floor
            if (!reached.Contains(link.A) || link.Kind == GardenGateKind.Symbol) continue;
            if (link.Kind == GardenGateKind.Key && !opened.Contains(link.Index))
            {
                locks.Add(link.Index);
                continue;
            }
            reached.Add(link.B);
            if (layout.Spaces[link.B].GivesKey) keys++;
        }

        if (locks.Count == 0)
        {
            Assert.All(layout.RoomsOf(floor), r => Assert.Contains(r.Index, reached));
            return;
        }
        Assert.True(keys > 0, "a shut lock in reach and no key left");
        foreach (var next in locks) SpendInEveryOrder(layout, floor, [.. opened, next]);
    }

    [Fact]
    public void A_deal_that_one_order_of_spending_can_strand_is_refused()
    {
        // One key in the open, two locks: behind one another key, behind the other nothing
        int[] parents = [-1, -1, -1];
        bool[] locked = [false, true, true];
        Assert.False(GardenKeyDeal.IsSolvable(parents, locked, [true, true, false]));
        // With a second key in the open either may be spent first
        Assert.True(GardenKeyDeal.IsSolvable([-1, -1, -1, -1], [false, true, true, false], [true, true, false, true]));
        // A key behind its own lock opens nothing
        Assert.False(GardenKeyDeal.IsSolvable([-1], [true], [true]));
    }

    [Fact]
    public void The_same_numbers_always_lay_the_same_garden() => ForManySites(site =>
    {
        var again = new GardenSite(site.CellX, site.CellZ, site.Set, site.CenterX, site.CenterZ, site.BaseY, site.Facing, site.Hash);
        Assert.Equal(site.Layout.Links, again.Layout.Links);
        Assert.Equal(site.Layout.Boss, again.Layout.Boss);
        Assert.Equal(site.Layout.Spaces.Select(s => (s.Box, s.FloorY, s.Height, s.Kind, s.Purpose, s.GivesKey)),
            again.Layout.Spaces.Select(s => (s.Box, s.FloorY, s.Height, s.Kind, s.Purpose, s.GivesKey)));
    });
}

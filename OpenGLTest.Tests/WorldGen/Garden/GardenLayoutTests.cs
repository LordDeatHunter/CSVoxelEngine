using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen.Garden;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Garden;

/// <summary>The rules of a garden's layout over many sites and seeds.</summary>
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
    public void The_same_numbers_always_lay_the_same_garden() => ForManySites(site =>
    {
        var again = new GardenSite(site.CellX, site.CellZ, site.Set, site.CenterX, site.CenterZ, site.BaseY, site.Facing, site.Hash);
        Assert.Equal(site.Layout.Links, again.Layout.Links);
        Assert.Equal(site.Layout.Boss, again.Layout.Boss);
        Assert.Equal(site.Layout.Spaces.Select(s => (s.Box, s.FloorY, s.Height, s.Kind, s.Purpose, s.GivesKey)),
            again.Layout.Spaces.Select(s => (s.Box, s.FloorY, s.Height, s.Kind, s.Purpose, s.GivesKey)));
    });
}

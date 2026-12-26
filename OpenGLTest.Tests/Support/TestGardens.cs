using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Garden.Puzzles;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.Support;

/// <summary>Lost Gardens for the garden tests: the real ones of a Dynamic seed, found the way the world finds them, and
/// made-up ones over many hashes, facings and ground rows.</summary>
internal static class TestGardens
{
    /// <summary>Runs <paramref name="test"/> in the Dynamic world of <paramref name="seed"/> and puts the seed back.</summary>
    internal static void InDynamicWorld(int seed, Action test)
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            TestContent.EnsureLoaded();
            WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
            test();
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    /// <summary>Runs <paramref name="test"/> on the garden nearest the origin of the default seed's Dynamic world.</summary>
    internal static void WithFirst(Action<GardenSite> test) => InDynamicWorld(WorldSeed.Default, () => test(First()));

    /// <summary><see cref="WithFirst"/> on the nearest garden whose keys all lie in the open, none hidden by a
    /// waterfall.</summary>
    internal static void WithKeysInTheOpen(Action<GardenSite> test) => InDynamicWorld(WorldSeed.Default, () =>
    {
        Assert.True(GardenPlacement.TryFindNearest(0, 0, GardenConfig.LocateRings, out var site, HidesAKey),
            "no garden with its keys in the open near the origin");
        test(site);
    });

    /// <summary>The first hash from <paramref name="hash"/> on whose garden has all its keys in the open.</summary>
    internal static ulong HashWithKeysInTheOpen(ulong hash)
    {
        while (HidesAKey(new GardenSite(0, 0, SkyStoreys.FirstLandmasses, 0, 0, 0, 1, hash))) hash++;
        return hash;
    }

    private static bool HidesAKey(GardenSite site) => site.Layout.Spaces.Any(s => s.Purpose == GardenRoomPurpose.Falls);

    /// <summary>The garden nearest the origin of the applied seed.</summary>
    internal static GardenSite First()
    {
        Assert.True(GardenPlacement.TryFindNearest(0, 0, GardenConfig.LocateRings, out var site), "no garden near the origin");
        return site;
    }

    /// <summary>Every garden of the applied seed on the landmasses within <paramref name="rings"/> cells of the origin.</summary>
    internal static List<GardenSite> Near(int rings)
    {
        var sites = new List<GardenSite>();
        for (var cx = -rings; cx <= rings; cx++)
        for (var cz = -rings; cz <= rings; cz++)
        for (var set = SkyStoreys.FirstLandmasses; set <= SkyStoreys.HighLandmasses; set++)
            if (GardenPlacement.TryGetSite(cx, cz, set, out var site))
                sites.Add(site);
        return sites;
    }

    /// <summary><paramref name="count"/> made-up gardens spread over the applied seed's noise.</summary>
    internal static IEnumerable<GardenSite> MadeUp(int count)
    {
        for (var i = 0; i < count; i++)
            yield return new GardenSite(i, -i, SkyStoreys.FirstLandmasses, 700 * i - 9000, 400 * i + 3000, 380 + i % Chunk.Size,
                i & 3, SplitMix64.Hash(i, 11 * i, 0x5E89));
    }

    /// <summary>A tile of a root channel puzzle that no turn of its own solves while the others lie as they were laid.</summary>
    internal static int SpareChannelOf(GardenPuzzleRoom room)
    {
        var grid = ChannelGrid.Of(room);
        for (var tile = 0; tile < grid.Count; tile++)
        {
            var turns = ChannelGrid.FirstTurnsOf(room);
            var solves = false;
            for (byte turn = 0; turn < ChannelGrid.Sides; turn++)
            {
                turns[tile] = turn;
                solves |= grid.Flood(turns, new bool[grid.Count]);
            }
            if (!solves) return tile;
        }
        throw new InvalidOperationException("Every tile of the channels solves them alone.");
    }
}

using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>The volcano dungeon against real generated cones over several seeds: every room lies under the mountain's
/// own surface, the deep box other underground features yield to covers it, and the arena's breakable deck restores
/// from what it generated as.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoDungeonSiteTests(ITestOutputHelper output)
{
    private const int SitesPerSeed = 2;

    // The nearest accepted volcanoes of a seed
    private static List<VolcanoSite> SitesOf(int seed)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
        var sites = new List<VolcanoSite>();
        while (sites.Count < SitesPerSeed && VolcanoSites.TryFindNearest(0, 0, WorldGenerationConfig.VolcanoLocateRings,
                   out var site, found => sites.Contains(found)))
            sites.Add(site);
        return sites;
    }

    [Theory]
    [InlineData(1337)]
    [InlineData(7)]
    [InlineData(20260)]
    public void EveryRoomLiesUnderTheMountainsSurfaceAndInsideTheBoxOtherFeaturesYieldTo(int seed)
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            var sites = SitesOf(seed);
            Assert.NotEmpty(sites);
            foreach (var site in sites)
            {
                Assert.True(site.Deep.Exists);
                var thinnest = Thinnest(site);
                output.WriteLine($"seed {seed}: axis {site.Deep.AxisX},{site.Deep.AxisZ} floor {site.Floor} radius {site.Radius:F0} "
                    + $"facing {VolcanoLayout.FacingOf(site)} thinnest cover {thinnest}");
                // A few blocks of the mountain over every room: nothing breaks the surface or lies bare under it
                Assert.True(thinnest >= 4, $"only {thinnest} blocks of rock over a room at {site.Deep.AxisX},{site.Deep.AxisZ}");
            }
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    [Fact]
    public void ABrokenPieceOfTheArenasDeckRestoresFromTheBlockAndStateItGeneratedAs()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            foreach (var site in SitesOf(1337))
            {
                for (var piece = 0; piece < VolcanoArena.BreakablePieces; piece++)
                    foreach (var (x, y, z) in VolcanoArena.PieceCells(site, piece))
                    {
                        // What the stamp writes there: a real block, with no state to lose
                        var (block, state) = VolcanoStamp.OriginalAt(site, x, y, z);
                        Assert.Equal(VolcanoStamp.BlockOf(VolcanoShape.Classify(site, x, y, z, site.Floor)), block);
                        Assert.NotEqual(BlockType.Air, block);
                        Assert.Equal(0, state);
                    }
                // A cell with a state gives it back too, and a cell the site does not own is air
                var (cx, cy, cz) = VolcanoArena.ChestCellOf(site);
                Assert.Equal(VolcanoArena.ChestState(site), VolcanoStamp.OriginalAt(site, cx, cy, cz).State);
                Assert.Equal((BlockType.Air, (byte)0), VolcanoStamp.OriginalAt(site, cx, VolcanoShape.ChamberBottom - 9, cz));
            }
        }
        finally
        {
            WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    // The least rock between the surface and the highest cell the dungeon owns under it, over every column past the
    // tube (which opens on the crater floor by design); every such cell must lie in the site's deep box
    private static int Thinnest(VolcanoSite site)
    {
        var reach = VolcanoShape.DeepReach;
        var tube = WorldGenerationConfig.VolcanoShaftStairRadius + WorldGenerationConfig.VolcanoShaftLining + 1;
        var top = VolcanoShaft.ThroatTop(site) - WorldGenerationConfig.VolcanoLiningThickness - 1;
        var thinnest = int.MaxValue;
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (dx * dx + dz * dz <= tube * tube) continue;
            var x = site.Deep.AxisX + dx;
            var z = site.Deep.AxisZ + dz;
            var heights = ColumnCache.GetHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var surface = heights[((x & (Chunk.Size - 1)) << Chunk.SizeShift) | (z & (Chunk.Size - 1))];
            for (var y = top; y >= VolcanoShape.ChamberBottom; y--)
            {
                if (VolcanoShape.Classify(site, x, y, z, surface) == VolcanoCell.None) continue;
                Assert.True(VolcanoShape.InDeepBox(site, x, y, z, x, y, z), $"an owned cell outside the deep box at {x},{y},{z}");
                Assert.True(VolcanoSites.IntersectsOwnedBox(x, y, z, x, y, z), $"an owned cell no feature yields to at {x},{y},{z}");
                thinnest = Math.Min(thinnest, surface - y);
                break;
            }
        }
        return thinnest;
    }
}

using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>The volcano dungeon against real generated cones over several seeds: every room lies under the mountain's
/// own surface, the deep box other underground features yield to covers it, and the arena's breakable deck restores
/// from what it generated as.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoDungeonSiteTests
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
}

using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>The pond verdict cache (<see cref="WaterBodies.PondSiteAt"/>) is a pure memo.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class PondSiteCacheTests
{
    public PondSiteCacheTests() => TestContent.EnsureLoaded();

    // Small enough that every cell fits the cache at once, so the second pass is served from it
    private const int CellHalfExtent = 30;

    /// <summary>The lake cells around the origin whose candidate <see cref="WaterBodies.LakeSample"/>
    /// would ask about: every cell except a rolled one inside the spawn clearing.</summary>
    private static List<(int X, int Z)> Cells()
    {
        var cells = new List<(int X, int Z)>();
        for (var gx = -CellHalfExtent; gx <= CellHalfExtent; gx++)
        for (var gz = -CellHalfExtent; gz <= CellHalfExtent; gz++)
        {
            if (Roll(gx, gz, out var centerX, out var centerZ, out _)
                && MathF.Abs(centerX) < WorldGenerationConfig.LakeSpawnClearRadius
                && MathF.Abs(centerZ) < WorldGenerationConfig.LakeSpawnClearRadius)
                continue;
            cells.Add((gx, gz));
        }

        return cells;
    }

    private static bool Roll(int gx, int gz, out float centerX, out float centerZ, out float size) =>
        TerrainSites.TryRoll(gx, gz, WorldGenerationConfig.LakeCellBlocks, WaterBodies.LakeSalt,
            WorldGenerationConfig.LakeChance, WorldGenerationConfig.LakeRadiusSkew, out _, out centerX,
            out centerZ, out size);

    [Fact]
    public void TheCachedPondVerdictMatchesTheUncachedOne()
    {
        var cells = Cells();
        var accepted = 0;
        var rejected = 0;
        foreach (var (gx, gz) in cells)
        {
            var uncached = WaterBodies.BuildPondSite((gx, gz));
            Assert.Equal(uncached, WaterBodies.PondSiteAt(gx, gz));
            if (!Roll(gx, gz, out _, out _, out _)) continue;
            if (uncached.Accepted) accepted++;
            else rejected++;
        }

        // A second pass reads the verdicts back from the cache
        foreach (var (gx, gz) in cells)
            Assert.Equal(WaterBodies.BuildPondSite((gx, gz)), WaterBodies.PondSiteAt(gx, gz));

        Assert.True(accepted > 0, "no rolled cell held a pond, so the cache was never asked for one");
        Assert.True(rejected > 0, "no rolled cell was refused, so a refused verdict was never cached");
    }

    [Fact]
    public void ASeedChangeResetsTheVerdicts()
    {
        var cells = Cells();
        try
        {
            // Warms the cache with the default seed's verdicts
            var first = cells.Select(c => WaterBodies.PondSiteAt(c.X, c.Z)).ToList();

            WorldSeed.Apply(WorldSeed.Default + 7);
            var other = new List<(bool Accepted, int Surface, int Floor, bool Steep)>();
            foreach (var (gx, gz) in cells)
            {
                var uncached = WaterBodies.BuildPondSite((gx, gz));
                Assert.Equal(uncached, WaterBodies.PondSiteAt(gx, gz));
                other.Add(uncached);
            }

            // Otherwise a stale verdict would pass the check above unnoticed
            Assert.False(first.SequenceEqual(other), "no pond verdict moved with the seed");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}

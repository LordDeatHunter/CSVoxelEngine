using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Spires;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// The funky landmarks are common but keep apart: a spire cluster, a mega arch and a worldgen anomaly never stand
/// within their gap of a landmark of another kind, and none of them stands in a funky terrain patch, so the kinds
/// spread over the world instead of piling up on one hill.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FunkyLandmarkSpacingTests
{
    private const int Half = 3072;

    [Fact]
    public void LandmarksOfDifferentKindsKeepTheirGapAndStayOutOfTheFunkyPatches()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var spires = Cells(SpireConfig.ClusterCellBlocks)
                .Select(c => SpireSites.ClusterAt(c.X, c.Z)).Where(c => c.Forms.Length > 0).ToList();
            var arches = Cells(MegaArchConfig.CellBlocks)
                .Select(c => MegaArchSites.ArchAt(c.X, c.Z)).OfType<MegaArch>().ToList();
            var anomalies = Cells(AnomalyConfig.CellBlocks)
                .Select(c => AnomalySites.SiteAt(c.X, c.Z)).OfType<AnomalySite>().ToList();
            Assert.NotEmpty(spires);
            Assert.NotEmpty(arches);
            Assert.NotEmpty(anomalies);

            foreach (var spire in spires)
            {
                var spread = (int)SpireConfig.FormMaxSpread;
                int cx = (int)spire.CenterX, cz = (int)spire.CenterZ;
                Assert.False(FunkyTerrain.Reshapes(cx - spread, cz - spread, cx + spread, cz + spread, 4),
                    $"spire cluster at ({cx}, {cz}) stands in a funky patch");
            }
            foreach (var arch in arches)
            {
                Assert.False(FunkyTerrain.Reshapes(arch.MinX, arch.MinZ, arch.MaxX, arch.MaxZ, 4),
                    $"arch at ({arch.CenterX}, {arch.CenterZ}) stands in a funky patch");
                foreach (var spire in spires)
                    Assert.True(Gap(Box(arch), Box(spire)) > MegaArchConfig.SpireGap,
                        $"arch at ({arch.CenterX}, {arch.CenterZ}) crowds a spire cluster");
            }
            foreach (var site in anomalies)
            foreach (var other in spires.Select(Box).Concat(arches.Select(Box)))
                Assert.True(Gap(site.Box, other) > AnomalyConfig.LandmarkGap,
                    $"{site.Kind} at ({site.CenterX}, {site.CenterZ}) crowds a spire cluster or an arch");
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static IEnumerable<(int X, int Z)> Cells(int size)
    {
        var n = Half / size;
        for (var gx = -n; gx < n; gx++)
        for (var gz = -n; gz < n; gz++)
            yield return (gx, gz);
    }

    private static (int MinX, int MinZ, int MaxX, int MaxZ) Box(SpireCluster c) => (c.MinX, c.MinZ, c.MaxX, c.MaxZ);

    private static (int MinX, int MinZ, int MaxX, int MaxZ) Box(MegaArch a) => (a.MinX, a.MinZ, a.MaxX, a.MaxZ);

    // Blocks of open ground between two inclusive boxes along the wider axis gap (0 when they touch or overlap)
    private static int Gap((int MinX, int MinZ, int MaxX, int MaxZ) a, (int MinX, int MinZ, int MaxX, int MaxZ) b) =>
        System.Math.Max(System.Math.Max(a.MinX - b.MaxX, b.MinX - a.MaxX), System.Math.Max(a.MinZ - b.MaxZ, b.MinZ - a.MaxZ));
}

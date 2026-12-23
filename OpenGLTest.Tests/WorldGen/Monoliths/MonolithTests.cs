using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Spires;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Monoliths;

/// <summary>
/// The rock monoliths (<see cref="MonolithSites"/>, <see cref="Monolith"/>, <see cref="MonolithColumns"/>): groups stand
/// only on their own land, rarer than the skinny pillars and clear of the spawn, the other landmarks and the
/// structures; each monolith's real columns are far wider than a pillar, stand dry, carry a crown level enough for
/// trees and meet across chunk sides without a seam; and all of it is a function of the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MonolithTests : IDisposable
{
    private const int Seed = 1337;
    // The square of blocks the survey reads round the origin
    private const int Half = 6144;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public MonolithTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void GroupsStandOnTheirLandRarerThanThePillars()
    {
        var groups = Groups();
        var pillars = Cells(AnomalyConfig.CellBlocks).Select(c => AnomalySites.SiteAt(c.X, c.Z))
            .Count(s => s?.Kind == AnomalyKind.Pillars);
        _output.WriteLine($"{groups.Count} groups ({groups.Sum(g => g.Forms.Length)} monoliths), {pillars} pillar clusters "
                          + $"in {2 * Half} x {2 * Half} blocks");
        Assert.NotEmpty(groups);
        Assert.True(groups.Count < pillars, "the monoliths are not rarer than the skinny pillars");
        foreach (var group in groups)
        {
            var biome = TerrainGenerator.BiomeAt(group.CenterX, group.CenterZ);
            Assert.True(biome is Biome.Forest or Biome.Steppe or Biome.Savanna or Biome.Jungle or Biome.Taiga,
                $"a group stands on {biome} land at ({group.CenterX}, {group.CenterZ})");
            var (minX, minZ, maxX, maxZ) = group.Box;
            long nx = Math.Clamp(0, minX, maxX), nz = Math.Clamp(0, minZ, maxZ);
            Assert.True(nx * nx + nz * nz >= (long)MonolithConfig.SpawnClearRadius * MonolithConfig.SpawnClearRadius,
                "a group reaches into the spawn clearing");
            Assert.False(FeatureExclusion.Intersects(minX, minZ, maxX, maxZ), "a group meets a volcano or the erg");
        }

        // A Legacy world has none
        WorldSeed.Apply(Seed, WorldGenProfile.Legacy);
        Assert.False(MonolithSites.Active);
        Assert.False(MonolithSites.Meets(groups[0].MinX, groups[0].MinZ, groups[0].MaxX, groups[0].MaxZ));
    }

    [Fact]
    public void GroupsKeepTheirGapFromTheOtherLandmarksAndTheStructures()
    {
        var groups = Groups();
        var spires = Cells(SpireConfig.ClusterCellBlocks).Select(c => SpireSites.ClusterAt(c.X, c.Z))
            .Where(c => c.Accepted).Select(c => (c.MinX, c.MinZ, c.MaxX, c.MaxZ)).ToList();
        var arches = Cells(MegaArchConfig.CellBlocks).Select(c => MegaArchSites.ArchAt(c.X, c.Z)).OfType<MegaArch>()
            .Select(a => (a.MinX, a.MinZ, a.MaxX, a.MaxZ)).ToList();
        var anomalies = Cells(AnomalyConfig.CellBlocks).Select(c => AnomalySites.SiteAt(c.X, c.Z)).OfType<AnomalySite>()
            .ToList();
        foreach (var group in groups)
        {
            foreach (var other in spires.Concat(arches))
                Assert.True(Gap(group.Box, other) > MonolithConfig.LandmarkGap,
                    $"the group at ({group.CenterX}, {group.CenterZ}) crowds a spire cluster or a mega arch");
            foreach (var site in anomalies)
                Assert.True(Gap(group.Box, site.Box) > AnomalyConfig.LandmarkGap,
                    $"a {site.Kind} crowds the group at ({group.CenterX}, {group.CenterZ})");
        }
        // No battle tower stands on or in one
        var towers = 0;
        for (var cx = TowerPlacementCell(-Half); cx <= TowerPlacementCell(Half); cx++)
        for (var cz = TowerPlacementCell(-Half); cz <= TowerPlacementCell(Half); cz++)
        {
            if (!VoxelEngine.WorldGen.Structures.TowerPlacement.TryGetSite(cx, cz, out var tower)) continue;
            towers++;
            var r = VoxelEngine.WorldGen.Structures.TowerPlacement.Reach;
            Assert.False(MonolithSites.Meets(tower.CenterX - r, tower.CenterZ - r, tower.CenterX + r, tower.CenterZ + r),
                $"a tower stands in a monolith group at ({tower.CenterX}, {tower.CenterZ})");
        }
        _output.WriteLine($"{groups.Count} groups against {spires.Count} spire clusters, {arches.Count} arches, "
                          + $"{anomalies.Count} anomalies, {towers} towers");
    }

    [Fact]
    public void TheVerdictIsAFunctionOfTheSeed()
    {
        var groups = Groups();
        var first = groups[0];
        var cell = ((int)MathF.Floor(first.CenterX / MonolithConfig.CellBlocks),
            (int)MathF.Floor(first.CenterZ / MonolithConfig.CellBlocks));
        var again = MonolithSites.Build(cell);
        Assert.NotNull(again);
        Assert.Equal(first.Box, again.Box);
        Assert.Equal(first.Forms.Length, again.Forms.Length);
        for (var k = 0; k < first.Forms.Length; k++)
        {
            var (a, b) = (first.Forms[k], again.Forms[k]);
            Assert.Equal((a.CenterX, a.CenterZ, a.BaseY, a.Top, a.Hash), (b.CenterX, b.CenterZ, b.BaseY, b.Top, b.Hash));
            for (var x = a.Box.MinX; x <= a.Box.MaxX; x += 3)
            for (var z = a.Box.MinZ; z <= a.Box.MaxZ; z += 3)
                Assert.Equal(a.Bits(x, z, a.BaseY - 1), b.Bits(x, z, a.BaseY - 1));
        }

        // Another seed lays the groups anew
        WorldSeed.Apply(Seed + 1, WorldGenProfile.Dynamic);
        var other = Groups();
        Assert.False(other.Select(g => g.Box).SequenceEqual(groups.Select(g => g.Box)));
    }

    [Fact]
    public void EachMonolithIsAWideDryRockWithACrownForTrees()
    {
        var columns = new Columns();
        var checkedForms = 0;
        foreach (var group in Groups().Take(8))
        foreach (var form in group.Forms)
        {
            checkedForms++;
            var (minX, minZ, maxX, maxZ) = form.Box;
            // Wide: at half its height the rock covers far more columns than the widest skinny pillar's disc
            var mid = (form.BaseY + form.Top) / 2;
            var section = 0;
            int crownX = 0, crownZ = 0, crown = int.MinValue;
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var (column, i) = columns.At(x, z);
                if (column.IsFilledSolid(i, mid) && form.Contains(x, mid, z)) section++;
                // Dry: no column it covers holds water
                if (form.Contains(x, form.BaseY + 1, z))
                    Assert.False(column.Bed[i] < column.WaterLevel[i],
                        $"a monolith at ({form.CenterX}, {form.CenterZ}) stands in water at ({x}, {z})");
                if (column.Heights[i] <= crown) continue;
                (crown, crownX, crownZ) = (column.Heights[i], x, z);
            }
            var pillar = MathF.PI * AnomalyConfig.PillarMaxRadius * AnomalyConfig.PillarMaxRadius;
            Assert.True(section > 4f * pillar,
                $"the monolith at ({form.CenterX}, {form.CenterZ}) is {section} columns at mid height, a pillar's size");

            // A crown for trees: round its highest column a 5 x 5 patch within one block of level
            var level = 0;
            for (var dx = -2; dx <= 2; dx++)
            for (var dz = -2; dz <= 2; dz++)
            {
                var (column, i) = columns.At(crownX + dx, crownZ + dz);
                if (column.Heights[i] >= crown - 1) level++;
            }
            Assert.True(level >= 20, $"the crown of the monolith at ({form.CenterX}, {form.CenterZ}) is not level");
            // And green: no altitude snow settles on it
            Assert.True(SnowGenerator.ColdWeightAt(crownX, crownZ, crown) < WorldGenerationConfig.SnowColdThreshold,
                $"the crown of the monolith at ({form.CenterX}, {form.CenterZ}) is snowed");
        }
        Assert.True(checkedForms > 0);
        _output.WriteLine($"{checkedForms} monoliths checked");
    }

    [Fact]
    public void FormsMeetAcrossChunkSidesWithoutASeam()
    {
        // No cleanup runs, so on a chunk side every cell of every monolith over its column's band base is solid,
        // whichever chunk column holds it
        var columns = new Columns();
        var checkedCells = 0;
        foreach (var group in Groups().Take(6))
        foreach (var form in group.Forms)
        {
            var (minX, minZ, maxX, maxZ) = form.Box;
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                if ((x & Chunk.SizeMask) is not (0 or Chunk.SizeMask) && (z & Chunk.SizeMask) is not (0 or Chunk.SizeMask))
                    continue;
                var (column, i) = columns.At(x, z);
                var bandBase = column.Funky is { } f && f.Solid[i] != UInt128.Zero ? f.Base[i] : column.Heights[i];
                var bits = form.Bits(x, z, bandBase);
                for (var k = 1; k < 128; k++)
                {
                    if ((bits & (UInt128.One << k)) == UInt128.Zero) continue;
                    checkedCells++;
                    Assert.True(column.IsFilledSolid(i, bandBase + k), $"cell ({x},{bandBase + k},{z}) is missing at a chunk side");
                }
            }
        }
        Assert.True(checkedCells > 0, "no monolith crosses a chunk side in the survey");
    }

    private static List<MonolithGroup> Groups() =>
        Cells(MonolithConfig.CellBlocks).Select(c => MonolithSites.GroupAt(c.X, c.Z)).OfType<MonolithGroup>().ToList();

    private static IEnumerable<(int X, int Z)> Cells(int size)
    {
        var n = Half / size;
        for (var gx = -n; gx < n; gx++)
        for (var gz = -n; gz < n; gz++)
            yield return (gx, gz);
    }

    private static int TowerPlacementCell(int v) => VoxelEngine.WorldGen.Structures.TowerPlacement.CellOf(v);

    // Blocks of open ground between two inclusive boxes along the wider axis gap (0 when they touch or overlap)
    private static int Gap((int MinX, int MinZ, int MaxX, int MaxZ) a, (int MinX, int MinZ, int MaxX, int MaxZ) b) =>
        Math.Max(Math.Max(a.MinX - b.MaxX, b.MinX - a.MaxX), Math.Max(a.MinZ - b.MaxZ, b.MinZ - a.MaxZ));

    /// <summary>Computed chunk columns of the current seed on demand.</summary>
    private sealed class Columns
    {
        private readonly Dictionary<(int, int), ColumnData> _byChunk = new();

        internal (ColumnData Column, int Index) At(int x, int z)
        {
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_byChunk.TryGetValue(key, out var column)) _byChunk[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
        }
    }
}

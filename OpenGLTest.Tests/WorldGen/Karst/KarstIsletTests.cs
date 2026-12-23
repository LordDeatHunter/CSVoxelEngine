using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Funky;
using VoxelEngine.WorldGen.Karst;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Karst;

/// <summary>
/// Karst islets (<see cref="KarstIslets"/>, <see cref="KarstIsletColumns"/>): clusters of sheer rock islets stand in the
/// sea and in wide lakes with their tops dry above the water and their feet in it, wear their coast's land biome, are
/// undercut at the waterline, are the same whichever way the verdict is reached, and a Legacy world has none.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class KarstIsletTests(ITestOutputHelper output)
{
    private const int Span = 24; // cluster cells each way from the origin

    private static void WithDynamicSeed(Action body)
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            body();
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    private static List<KarstIslet> AllIslets()
    {
        var islets = new List<KarstIslet>();
        for (var gx = -Span; gx <= Span; gx++)
        for (var gz = -Span; gz <= Span; gz++)
            islets.AddRange(KarstIslets.ClusterAt(gx, gz).Islets);
        const int lakeSpan = Span * KarstConfig.ClusterCellBlocks / KarstConfig.LakeCellBlocks;
        for (var gx = -lakeSpan; gx <= lakeSpan; gx++)
        for (var gz = -lakeSpan; gz <= lakeSpan; gz++)
            islets.AddRange(KarstIslets.LakeClusterAt(gx, gz).Islets);
        return islets;
    }

    private static (int Height, int Bed, int Water, Biome Biome, FunkyColumns? Funky, int Index) Column(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return (column.Heights[i], column.Bed[i], column.WaterLevel[i], column.Biomes[i], column.Funky, i);
    }

    [Fact]
    public void EveryIsletCenterStandsInItsWaterWithADryLandTop()
    {
        WithDynamicSeed(() =>
        {
            var islets = AllIslets();
            int sea = 0, lake = 0, checkedCenters = 0, skipped = 0;
            foreach (var islet in islets)
            {
                if (islet.Level == WorldGenerationConfig.SeaLevel) sea++;
                else lake++;
                int x = (int)MathF.Floor(islet.CenterX), z = (int)MathF.Floor(islet.CenterZ);
                // A center the islet's own jittered outline holds (the jitter can bite a tiny one's center)
                if (!islet.TryColumn(x, z, out var top, out _)) continue;
                var c = Column(x, z);
                // Another body's level took the column (a river mouth), or another form already stands there (a sea stack,
                // a mega arch, a neighbor cluster's islet): the islet leaves it alone
                if (c.Water != islet.Level || c.Height != top)
                {
                    skipped++;
                    continue;
                }
                checkedCenters++;
                Assert.True(c.Height > c.Water, $"islet at ({x}, {z}) tops out above its water");
                Assert.True(c.Bed < c.Water, $"islet at ({x}, {z}) stands in its water");
                Assert.Equal(islet.Land, c.Biome);
                Assert.True(BiomeTraits.GrassFilled(c.Biome));
                Assert.Equal(islet.Land, TerrainGenerator.FloraBiomeAt(x, z));
            }
            output.WriteLine($"islets: {islets.Count} (sea {sea}, lake {lake}), centers checked {checkedCenters}, skipped {skipped}");
            foreach (var islet in islets.FindAll(i => i.Radius >= 8f).GetRange(0, Math.Min(12, islets.Count)))
                output.WriteLine($"  ({islet.CenterX}, {islet.CenterZ}) r {islet.Radius:F1} level {islet.Level} rise {islet.Rise} tier {islet.TierRise} land {islet.Land}");
            Assert.True(sea > 20, "the sea holds many islets");
            Assert.True(checkedCenters > 10 * skipped, "almost every islet stands where its water is");
        });
    }

    [Fact]
    public void ANotchedRimIsOpenJustAboveTheWaterUnderRock()
    {
        WithDynamicSeed(() =>
        {
            var notches = 0;
            foreach (var islet in AllIslets())
            {
                if (islet.NotchHeight == 0) continue;
                var reach = (int)MathF.Ceiling(islet.Reach);
                for (var x = (int)islet.CenterX - reach; x <= (int)islet.CenterX + reach; x++)
                for (var z = (int)islet.CenterZ - reach; z <= (int)islet.CenterZ + reach; z++)
                {
                    if (!islet.TryColumn(x, z, out var top, out var notched) || !notched) continue;
                    var c = Column(x, z);
                    if (c.Water != islet.Level || c.Height != top || c.Funky is null) continue;
                    var bandBase = c.Funky.Base[c.Index];
                    var solid = c.Funky.Solid[c.Index];
                    Assert.False(FunkyColumns.IsSolid(bandBase, solid, islet.Level + 1));
                    Assert.True(FunkyColumns.IsSolid(bandBase, solid, top));
                    Assert.True(FunkyColumns.IsSolid(bandBase, solid, islet.Level + islet.NotchHeight + 1));
                    notches++;
                }
                if (notches > 200) break;
            }
            Assert.True(notches > 0, "some islet rims are undercut");
        });
    }

    [Fact]
    public void AVerdictIsTheSameAfterTheCacheIsDropped()
    {
        WithDynamicSeed(() =>
        {
            var first = AllIslets();
            KarstIslets.ResetCache();
            var second = AllIslets();
            Assert.Equal(first.Count, second.Count);
            for (var i = 0; i < first.Count; i++)
            {
                Assert.Equal(first[i].CenterX, second[i].CenterX);
                Assert.Equal(first[i].CenterZ, second[i].CenterZ);
                Assert.Equal(first[i].Rise, second[i].Rise);
                int x = (int)first[i].CenterX + 1, z = (int)first[i].CenterZ;
                Assert.Equal(first[i].TryColumn(x, z, out var a, out var na), second[i].TryColumn(x, z, out var b, out var nb));
                Assert.Equal(a, b);
                Assert.Equal(na, nb);
            }
        });
    }

    [Fact]
    public void ALegacyWorldHasNone()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            Assert.Empty(AllIslets());
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }
}

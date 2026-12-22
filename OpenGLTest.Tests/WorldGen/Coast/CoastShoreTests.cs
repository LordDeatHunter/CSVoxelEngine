using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Coast;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Coast;

/// <summary>
/// The Dynamic shore rules (<see cref="CoastShores"/>): a coast alternates between kinds and each land
/// biome has its own, the fill lays the kind's materials and the land's own cover on high ground, a cliff
/// stretch walls the coast and is the identity elsewhere, and a Legacy world keeps the sand shelf.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CoastShoreTests
{
    public CoastShoreTests() => TestContent.EnsureLoaded();

    [Fact]
    public void OneBiomesCoastAlternatesBetweenSeveralKinds()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            foreach (var land in new[] { Biome.Forest, Biome.Taiga, Biome.Frozen, Biome.Jungle })
            {
                var kinds = new HashSet<ShoreKind>();
                for (var i = 0; i < 400; i++)
                    kinds.Add(CoastShores.KindAt(i * 61, i * -37, land, out _));
                Assert.True(kinds.Count >= 3, $"{land} coast only wears {string.Join(", ", kinds)}");
                Assert.DoesNotContain(ShoreKind.None, kinds);
            }
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void EachClimateHasItsOwnShores()
    {
        // Ice belongs to the frozen coast, mud to the jungle's, and neither to a temperate one
        Assert.True(Contains(Biome.Frozen, ShoreKind.Icy));
        Assert.True(Contains(Biome.Jungle, ShoreKind.Mud));
        Assert.False(Contains(Biome.Forest, ShoreKind.Icy));
        Assert.False(Contains(Biome.Forest, ShoreKind.Mud));
        Assert.False(Contains(Biome.Desert, ShoreKind.Grass));
        // Every table covers the whole shore value range, so any value picks a kind
        foreach (var land in new[] { Biome.Forest, Biome.Taiga, Biome.Frozen, Biome.Steppe, Biome.Savanna,
                     Biome.Jungle, Biome.Desert, Biome.Charred })
            Assert.Equal(1f, CoastShores.TableFor(land)[^1].End);
    }

    private static bool Contains(Biome land, ShoreKind kind)
    {
        foreach (var (k, _) in CoastShores.TableFor(land))
            if (k == kind) return true;
        return false;
    }

    [Fact]
    public void HighShoreGroundWearsItsLandsCoverNotBeach()
    {
        var high = WorldGenerationConfig.SeaLevel + CoastConfig.ShoreDryReach + 1;
        foreach (ShoreKind kind in System.Enum.GetValues(typeof(ShoreKind)))
        {
            if (kind == ShoreKind.None) continue;
            CoastShores.Materials(kind, Biome.Forest, 5, 9, high, out var top, out _, out _);
            CoastShores.LandCover(Biome.Forest, out var cover, out _);
            Assert.Equal(cover, top);
        }

        // At the waterline the beach kinds lay their own material
        var line = WorldGenerationConfig.SeaLevel;
        CoastShores.Materials(ShoreKind.Sand, Biome.Forest, 5, 9, line, out var sand, out _, out _);
        Assert.Equal(TerrainGenerator.SandBlock, sand);
        CoastShores.Materials(ShoreKind.Grass, Biome.Forest, 5, 9, line, out var grass, out _, out _);
        CoastShores.LandCover(Biome.Forest, out var forestCover, out _);
        Assert.Equal(forestCover, grass);
        CoastShores.Materials(ShoreKind.Grass, Biome.Forest, 5, 9, line - 2, out var underwater, out _, out _);
        Assert.NotEqual(forestCover, underwater);
    }

    [Fact]
    public void ACliffWallsTheCoastAndIsTheIdentityWithoutStrength()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var sea = WorldGenerationConfig.SeaLevel;
            for (var h = sea - 12; h <= sea + 14; h++)
            for (var w = 0.2f; w <= 0.6f; w += 0.02f)
                Assert.Equal(h, CoastShores.WithCliff(37, -91, h, w, 0f));

            var edge = CoastConfig.CliffEdgeWeight;
            var landSide = edge - CoastConfig.CliffEdgeJitter - CoastConfig.CliffFade - 0.01f;
            var seaSide = edge + CoastConfig.CliffEdgeJitter + 0.01f;
            for (var x = 0; x < 200; x += 7)
            {
                // Behind the edge the cliff only ever raises, to at least its lowest top; past it only lowers to the foot
                var top = CoastShores.WithCliff(x, 3, sea + 1, landSide, 1f);
                Assert.True(top >= sea + CoastConfig.CliffMinHeight, $"cliff top {top} at x {x}");
                Assert.Equal(sea + 40, CoastShores.WithCliff(x, 3, sea + 40, landSide, 1f));
                Assert.Equal(sea - CoastConfig.CliffFootDepth, CoastShores.WithCliff(x, 3, sea + 1, seaSide, 1f));
                Assert.Equal(sea - 30, CoastShores.WithCliff(x, 3, sea - 30, seaSide, 1f));
            }
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    [Fact]
    public void ShoreColumnsAreDynamicOnly()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            Assert.False(CoastShores.InBand(0.4f));
            for (var cx = -40; cx <= 40; cx += 8)
            for (var cz = -40; cz <= 40; cz += 8)
                Assert.Null(ColumnCache.Get(cx, cz).Shore);

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.True(CoastShores.InBand(0.4f));
            Assert.False(CoastShores.InBand(0.9f));
            Assert.False(CoastShores.InBand(0.05f));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }
}

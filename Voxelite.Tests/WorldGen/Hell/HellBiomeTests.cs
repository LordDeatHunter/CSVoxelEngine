using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Hell;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Hell;

/// <summary>Hell's biomes and palette (L-7, L-8).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HellBiomeTests
{
    private static readonly HellBiome[] AllBiomes = Enum.GetValues<HellBiome>();

    public HellBiomeTests() => TestContent.EnsureLoaded();

    private static int LayerTop(int layer) => HellLayers.Top(layer);

    [Fact]
    public void EveryBiomeAppearsAndTheyMixWithinAndAcrossLayersButHoldDownAColumn()
    {
        var seen = new HashSet<HellBiome>();
        var mixedLayers = 0;
        var columnsChangingWithLayer = 0;
        for (var x = -3000; x <= 3000; x += 150)
        for (var z = -3000; z <= 3000; z += 150)
        {
            var first = HellBiomes.At(x, LayerTop(0), z);
            for (var layer = 1; layer < 6; layer++)
                if (HellBiomes.At(x, LayerTop(layer), z) != first) { columnsChangingWithLayer++; break; }
        }

        for (var layer = 0; layer < 6; layer++)
        {
            var inLayer = new HashSet<HellBiome>();
            for (var x = -3000; x <= 3000; x += 150)
            for (var z = -3000; z <= 3000; z += 150)
            {
                var biome = HellBiomes.At(x, LayerTop(layer), z);
                // A pocket's ceiling and floor over the same spot share a biome
                Assert.Equal(biome, HellBiomes.At(x, LayerTop(layer) - HellLayers.PocketHeight(layer) + 1, z));
                inLayer.Add(biome);
            }

            seen.UnionWith(inLayer);
            if (inLayer.Count > 1) mixedLayers++;
        }

        Assert.Equal(AllBiomes.Length, seen.Count);
        Assert.True(mixedLayers > 0, "no layer mixes biomes");
        Assert.True(columnsChangingWithLayer > 0, "every column keeps one biome through all layers");
    }
}

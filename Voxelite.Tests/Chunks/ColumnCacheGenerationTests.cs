using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using Xunit;
using static VoxelEngine.Chunks.Chunk;

namespace VoxelEngine.Tests.Chunks;

[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ColumnCacheGenerationTests
{
    private static readonly Biome[] Biomes =
    [
        Biome.Forest, Biome.Desert, Biome.Ocean, Biome.Taiga,
        Biome.Frozen, Biome.Steppe, Biome.Savanna, (Biome)255
    ];

    [Fact]
    public void ColumnFillMatchesPinnedLegacyAcrossBiomeAndDepthBoundaries()
    {
        TestContent.EnsureLoaded();
        var soilDepths = new byte[] { 0, 1, 2, 5, 8, 9, 255 };
        var offsets = new[] { -2, -1, 0, 1, 2, 4, 5, 8, 9, 14, 15, 16, 17, 40 };
        var floors = new[] { -112, -16, 0, 16 };
        var caseIndex = 0;

        foreach (var biome in Biomes)
        foreach (var dirtDepth in soilDepths)
        {
            var effectiveSoilDepth = LegacySoilDepth(biome, dirtDepth);
            var caseOffsets = new HashSet<int>(offsets);
            foreach (var boundary in new[]
                     {
                         effectiveSoilDepth - 1, effectiveSoilDepth, effectiveSoilDepth + 1,
                         effectiveSoilDepth + 14, effectiveSoilDepth + 15, effectiveSoilDepth + 16
                     })
                caseOffsets.Add(boundary);

            foreach (var offset in caseOffsets)
            foreach (var floor in floors)
            {
                var lowerBound = floor;
                var height = lowerBound + offset;
                var chunkX = -19 + caseIndex % 7;
                var chunkZ = -23 - caseIndex % 5;
                AssertEquivalent(chunkX, chunkZ, 13, 2, height, height - 11, dirtDepth, lowerBound, biome);
                caseIndex++;
            }
        }
    }

    private static void AssertEquivalent(int chunkX, int chunkZ, int x, int z,
        int height, int bed, byte dirtDepth, int lowerBoundY, Biome biome)
    {
        var expected = Enumerable.Repeat((ushort)0xA5A5, Size * Size * Size).ToArray();
        var actual = (ushort[])expected.Clone();
        LegacyGenerateColumn(expected, chunkX, chunkZ, x, z, height, bed, dirtDepth, lowerBoundY, biome);
        ColumnCache.GenerateColumn(actual, chunkX, chunkZ, x, z, height, bed, dirtDepth, lowerBoundY, biome);
        Assert.Equal(expected, actual);
    }

    // Frozen copy of the pre-optimization implementation. This is the behavior oracle; the
    // candidate's predicates are deliberately not reproduced here.
    private static void LegacyGenerateColumn(ushort[] blocks, int chunkX, int chunkZ, int x, int z,
        int terrainHeight, int bed, int dirtDepth, int lowerBoundY, Biome biome)
    {
        var worldX = chunkX * Size + x;
        var worldZ = chunkZ * Size + z;
        var topBlock = TerrainGenerator.IsWaterColumn(worldX, worldZ, bed)
            ? TerrainGenerator.SoilBlock
            : TerrainGenerator.SurfaceBlock;
        var soilBlock = TerrainGenerator.SoilBlock;
        var soilDepth = dirtDepth;

        switch (biome)
        {
            case Biome.Desert:
                topBlock = TerrainGenerator.SandBlock;
                soilBlock = TerrainGenerator.SandstoneBlock;
                soilDepth = dirtDepth == 0 ? 0 : WorldGenerationConfig.SandstoneDepth;
                break;
            case Biome.Ocean:
                (topBlock, soilBlock) = terrainHeight >= WorldGenerationConfig.SeaLevel - WorldGenerationConfig.OceanSandDepth
                    ? (TerrainGenerator.SandBlock, TerrainGenerator.SandBlock)
                    : terrainHeight >= WorldGenerationConfig.SeaLevel - WorldGenerationConfig.OceanGravelDepth
                        ? (TerrainGenerator.GravelBlock, TerrainGenerator.GravelBlock)
                        : (TerrainGenerator.RockBlock, TerrainGenerator.RockBlock);
                soilDepth = 2;
                break;
            case Biome.Frozen:
                topBlock = TerrainGenerator.PermafrostBlock;
                soilBlock = TerrainGenerator.PermafrostBlock;
                soilDepth = dirtDepth == 0 ? 0 : 2;
                break;
            default:
                if (dirtDepth != 0 && TerrainGenerator.IsBeachHeight(terrainHeight)
                    && TerrainGenerator.SurfaceWaterWeight(worldX, worldZ) > 0f)
                {
                    topBlock = TerrainGenerator.IsGravelPatch(worldX, worldZ)
                        ? TerrainGenerator.GravelBlock
                        : TerrainGenerator.SandBlock;
                    soilBlock = TerrainGenerator.SandBlock;
                }
                break;
        }

        for (var y = 0; y < Size; y++)
        {
            var depth = terrainHeight - (lowerBoundY + y);
            if (depth < 0) break;

            blocks[Idx(x, y, z)] = soilDepth == 0 ? TerrainGenerator.RockBlock
                : depth == 0 ? topBlock
                : depth <= soilDepth ? soilBlock
                : TerrainGenerator.RockBlock;
        }
    }

    // The legacy material switch's effective soil band, used only to choose test boundaries.
    private static int LegacySoilDepth(Biome biome, byte dirtDepth) => biome switch
    {
        Biome.Desert => dirtDepth == 0 ? 0 : WorldGenerationConfig.SandstoneDepth,
        Biome.Ocean => 2,
        Biome.Frozen => dirtDepth == 0 ? 0 : 2,
        _ => dirtDepth
    };
}

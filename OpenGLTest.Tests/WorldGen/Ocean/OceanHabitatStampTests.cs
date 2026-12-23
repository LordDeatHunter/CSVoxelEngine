using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Ocean;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>Controlled registered-block stamp facts; no generated columns or chunk fills.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OceanHabitatStampTests
{
    [Fact]
    public void HabitatFloorsAndCoralMoundsUseSupportedSourceWater()
    {
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        var applied = false;
        try
        {
            TestContent.EnsureLoaded();
            var amber = ContentRegistry.RequireBlock("coral_amber").Id;
            var rose = ContentRegistry.RequireBlock("coral_rose").Id;
            var blue = ContentRegistry.RequireBlock("coral_blue").Id;
            var seaMoss = ContentRegistry.RequireBlock("sea_moss").Id;
            var glowMoss = ContentRegistry.RequireBlock("glow_moss").Id;
            var water = ContentRegistry.RequireBlock("water").Id;
            var gravel = ContentRegistry.RequireBlock("gravel").Id;
            var stone = ContentRegistry.RequireBlock("stone").Id;

            WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
            applied = true;

            // The deepest reef, the deepest meadow (between the cold and the reef warmth) and a warm deep plain
            var sea = WorldGenerationConfig.SeaLevel;
            var mild = (WorldFeatureConfig.OceanColdShelfMaxWarmth + WorldFeatureConfig.OceanReefMinWarmth) * 0.5f;
            var deepDepth = Math.Max(WorldFeatureConfig.OceanGlowMossMinDepth,
                Math.Max(WorldFeatureConfig.OceanReefMaxDepth, WorldFeatureConfig.OceanMeadowMaxDepth) + 1);
            var reef = StampFloor(sea - WorldFeatureConfig.OceanReefMaxDepth, 1f, gravel, water);
            var meadow = StampFloor(sea - WorldFeatureConfig.OceanMeadowMaxDepth, mild, stone, water);
            var deep = StampFloor(sea - deepDepth, 1f, stone, water);

            AssertFloor(reef, amber, gravel);
            AssertFloor(meadow, seaMoss, stone);
            AssertFloor(deep, glowMoss, stone);
            AssertNoCoralColors(meadow, rose, blue);
            AssertNoCoralColors(deep, rose, blue);

            // Every mound the reef grew: a three-cell core of one color standing on coral, each
            // flat side neighbor's cell beside the core's foot the same color, on coral too
            var ly = reef.LocalFloorY;
            var mounds = 0;
            for (var x = 1; x < Chunk.Size - 1; x++)
            for (var z = 1; z < Chunk.Size - 1; z++)
            {
                var color = reef.Blocks[Chunk.Idx(x, ly + 3, z)];
                if (color != rose && color != blue) continue;
                mounds++;
                Assert.Equal(amber, reef.Blocks[Chunk.Idx(x, ly, z)]);
                Assert.Equal(color, reef.Blocks[Chunk.Idx(x, ly + 1, z)]);
                Assert.Equal(color, reef.Blocks[Chunk.Idx(x, ly + 2, z)]);
                foreach (var (dx, dz) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
                {
                    Assert.Equal(amber, reef.Blocks[Chunk.Idx(x + dx, ly, z + dz)]);
                    Assert.Equal(color, reef.Blocks[Chunk.Idx(x + dx, ly + 1, z + dz)]);
                    Assert.Equal((byte)0, reef.States[Chunk.Idx(x + dx, ly + 1, z + dz)]);
                }
            }
            Assert.True(mounds > 0, "the origin reef chunk grew no coral mound");
        }
        finally
        {
            if (applied) WorldSeed.Apply(previousSeed, previousProfile);
        }
    }

    private static Fixture StampFloor(int floorY, float warmth, ushort host, ushort water)
    {
        // The floor sits low in its chunk, so a mound's three cells over it stay inside
        var worldY0 = floorY - 4;
        var heights = new int[Chunk.Size * Chunk.Size];
        var waterLevels = new int[heights.Length];
        var biomes = new Biome[heights.Length];
        Array.Fill(heights, floorY);
        Array.Fill(waterLevels, WorldGenerationConfig.SeaLevel);
        Array.Fill(biomes, Biome.Ocean);
        var column = new ColumnData(heights, new byte[heights.Length],
            new float[heights.Length], new float[heights.Length],
            biomes: biomes, bed: heights, waterLevel: waterLevels);
        var blocks = new ushort[Chunk.BlockCount];
        var states = new byte[Chunk.BlockCount];
        Array.Fill(blocks, water);
        var localFloorY = floorY - worldY0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            blocks[Chunk.Idx(x, localFloorY, z)] = host;

        var field = new OceanHabitatField(warmth, warmth, warmth, warmth);
        OceanHabitats.Stamp(blocks, states, column, 0, worldY0, 0, field);
        return new Fixture(blocks, states, localFloorY);
    }

    // A habitat floor lies in patches: its material where the patch covers the column, the host left elsewhere
    private static void AssertFloor(Fixture fixture, ushort expected, ushort host)
    {
        var dressed = 0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var index = Chunk.Idx(x, fixture.LocalFloorY, z);
            var covered = OceanFloorMaterials.Covers(x, z);
            Assert.Equal(covered ? expected : host, fixture.Blocks[index]);
            Assert.Equal((byte)0, fixture.States[index]);
            if (covered) dressed++;
        }
        Assert.True(dressed > 0, "the habitat patch covers no column of the origin chunk");
    }

    private static void AssertNoCoralColors(Fixture fixture, ushort rose, ushort blue)
    {
        foreach (var id in fixture.Blocks)
            Assert.True(id != rose && id != blue, "moss floor may not grow a coral mound");
    }

    private readonly record struct Fixture(ushort[] Blocks, byte[] States, int LocalFloorY);
}

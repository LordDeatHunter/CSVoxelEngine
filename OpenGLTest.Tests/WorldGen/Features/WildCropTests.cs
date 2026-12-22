using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Loot;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// Wild crops (<see cref="WildCropGenerator"/>): a Dynamic world stamps each one only on dry grass inside a clump centered
/// in that crop's biome, a Legacy world none at all, and breaking one yields a plant that crafts into seeds that plant a
/// crop. The clump pattern itself is <see cref="PlantClumpTests"/>.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WildCropTests : IDisposable
{
    public WildCropTests() => TestContent.EnsureLoaded();

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    /// <summary>The surface chunks over the first few gated clumps of crop <paramref name="crop"/> near the origin.</summary>
    private static List<Vector3> ChunksOverClumps(int crop, int wanted)
    {
        var spec = WildCropGenerator.Clumps[crop];
        var chunks = new HashSet<Vector3>();
        var clumps = 0;
        for (var r = 0; r <= 40 && clumps < wanted; r++)
        for (var cellX = -r; cellX <= r && clumps < wanted; cellX++)
        for (var cellZ = -r; cellZ <= r && clumps < wanted; cellZ++)
        {
            if (Math.Max(Math.Abs(cellX), Math.Abs(cellZ)) != r) continue;
            if (!PlantClumps.TryGetClump(spec, WorldGenerationConfig.Seed, cellX, cellZ, out var x, out var z)) continue;
            if (TerrainGenerator.BiomeAt(x, z) != WildCropGenerator.Biomes[crop]) continue;
            clumps++;
            for (var dx = -spec.Radius; dx <= spec.Radius; dx++)
            for (var dz = -spec.Radius; dz <= spec.Radius; dz++)
            {
                var wx = x + dx;
                var wz = z + dz;
                var height = ColumnCache.GetHeights(wx >> Chunk.SizeShift, wz >> Chunk.SizeShift)
                    [((wx & Chunk.SizeMask) << Chunk.SizeShift) | (wz & Chunk.SizeMask)];
                chunks.Add(new Vector3(wx >> Chunk.SizeShift, (height + 1) >> Chunk.SizeShift, wz >> Chunk.SizeShift));
            }
        }

        Assert.True(clumps >= wanted, $"found only {clumps} clumps of {wanted}");
        return [.. chunks];
    }

    private static IEnumerable<(Chunk Chunk, int X, int Y, int Z)> Cells(IEnumerable<Vector3> positions, ushort id)
    {
        foreach (var position in positions)
        {
            var chunk = new Chunk(null!, position, generateBlockData: true);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                if (chunk.GetLocalBlock(x, y, z) == id)
                    yield return (chunk, x, y, z);
        }
    }

    [Fact]
    public void AWildCropStampsOnlyOnDryGrassInsideAClumpCenteredInItsBiome()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var grass = ContentRegistry.RequireBlock("grass").Id;
        for (var crop = 0; crop < WildCropGenerator.Blocks.Length; crop++)
        {
            var id = WildCropGenerator.Blocks[crop];
            var found = 0;
            foreach (var (chunk, x, y, z) in Cells(ChunksOverClumps(crop, 4), id))
            {
                found++;
                var wx = (int)chunk.Position.X * Chunk.Size + x;
                var wy = (int)chunk.Position.Y * Chunk.Size + y;
                var wz = (int)chunk.Position.Z * Chunk.Size + z;
                Assert.True(y > 0);
                Assert.Equal(grass, chunk.GetLocalBlock(x, y - 1, z));
                Assert.False(TerrainGenerator.IsWaterColumn(wx, wz, wy - 1));
                Assert.Equal(id, WildCropGenerator.CropAt(wx, wz));
                Assert.True(PlantClumps.TryGetMember(WildCropGenerator.Clumps[crop], WorldGenerationConfig.Seed, wx, wz, null,
                    out var cx, out var cz));
                Assert.Equal(WildCropGenerator.Biomes[crop], TerrainGenerator.BiomeAt(cx, cz));
            }

            Assert.True(found > 0, $"expected {BlockType.ById[id]!.Name} over its sampled clumps");
        }
    }

    [Fact]
    public void ALegacyWorldGrowsNoWildCrops()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var positions = Enumerable.Range(0, WildCropGenerator.Blocks.Length).SelectMany(crop => ChunksOverClumps(crop, 2)).ToList();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        foreach (var id in WildCropGenerator.Blocks)
            Assert.Empty(Cells(positions, id));
    }

    [Fact]
    public void BreakingAWildCropYieldsAPlantThatCraftsIntoSeedsThatPlantACrop()
    {
        foreach (var wild in WildCropGenerator.Blocks)
        {
            var drops = new List<ushort>();
            DropManager.RollLoot(wild, new LootContext(5, 40, -3), drops);
            var plant = Assert.Single(drops.Distinct());
            var seeds = ContentRegistry.Recipes
                .Where(r => r.Ingredients.Length == 1 && r.Ingredients[0].Accepts(plant))
                .Select(r => ItemRegistry.TryGet(r.ResultId))
                .Where(item => item?.UseAction == ItemUseAction.PlantCrop)
                .ToList();
            Assert.NotEmpty(seeds);
            Assert.All(seeds, item => Assert.NotNull(BlockType.ById[item!.UseBlockId]!.Harvest));
        }
    }
}

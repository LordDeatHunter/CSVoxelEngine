using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// The volcanic ground's sulfur (<see cref="SulfurDeposits"/>) in generated chunks: crusts and mounds on a share of the
/// scorchlands' dry tops, never most of them and never off Charred land, denser by its lava; small pockets on a minority
/// of hell's cave faces. In the "Worldgen seed" collection because it applies the Dynamic profile.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SulfurDepositsTests(ITestOutputHelper output)
{
    private static void InDynamic(Action body, int seed = WorldSeed.Default)
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
            body();
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    // The tops of every dry column of the chunk columns whose center is Charred land, found on a coarse grid
    private static List<(int Cx, int Cz, ColumnData Column)> CharredColumns(int count)
    {
        var found = new List<(int, int, ColumnData)>();
        for (var r = 0; r <= 600 && found.Count < count; r += 2)
        for (var cx = -r; cx <= r && found.Count < count; cx += 2)
        for (var cz = -r; cz <= r && found.Count < count; cz += 2)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != r) continue;
            var column = ColumnCache.Get(cx, cz);
            if (column.Biomes[(8 << Chunk.SizeShift) | 8] == Biome.Charred) found.Add((cx, cz, column));
        }
        return found;
    }

    [Fact]
    public void TheScorchlandsWearSulfurOnAMinorityOfTheirDryTopsAndNoOtherLandDoes()
    {
        // Several seeds: each lava pool's rim gathers sulfur wherever the patch noise lies there
        foreach (var seed in new[] { WorldSeed.Default, 4242, 90210 })
        InDynamic(() =>
        {
            var charred = CharredColumns(40);
            Assert.NotEmpty(charred);
            int tops = 0, crusted = 0, nearLava = 0, nearLavaCrusted = 0;
            foreach (var (cx, cz, column) in charred)
            {
                var chunks = new Dictionary<int, ushort[]>();
                for (var x = 0; x < Chunk.Size; x++)
                for (var z = 0; z < Chunk.Size; z++)
                {
                    var i = (x << Chunk.SizeShift) | z;
                    if (column.WaterLevel[i] != TerrainGenerator.NoWater) continue;
                    var height = column.Heights[i];
                    var cy = height >> Chunk.SizeShift;
                    if (!chunks.TryGetValue(cy, out var blocks))
                    {
                        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
                        ChunkTerrainFill.GenerateBlockData(chunk);
                        chunks[cy] = blocks = chunk.Storage.ToDense();
                    }
                    var top = blocks[Chunk.Idx(x, height & Chunk.SizeMask, z)];
                    var sulfur = top == SulfurDeposits.Sulfur;
                    if (sulfur)
                        Assert.Equal(Biome.Charred, column.Biomes[i]);
                    if (column.Biomes[i] != Biome.Charred) continue;
                    tops++;
                    if (sulfur) crusted++;
                    var lava = false;
                    for (var dx = -2; dx <= 2; dx++)
                    for (var dz = -2; dz <= 2; dz++)
                    {
                        var (nx, nz) = (x + dx, z + dz);
                        lava |= (uint)nx < Chunk.Size && (uint)nz < Chunk.Size
                                && column.LavaPool[(nx << Chunk.SizeShift) | nz];
                    }
                    if (!lava) continue;
                    nearLava++;
                    if (sulfur) nearLavaCrusted++;
                }
            }
            output.WriteLine($"seed {seed}: {tops} dry charred tops, {crusted} sulfur; by lava {nearLava}, {nearLavaCrusted} sulfur");
            Assert.True(crusted > 0, "no sulfur on the scorchlands");
            Assert.True(crusted * 8 < tops, "sulfur carpets the scorchlands");
            if (nearLava > 50)
                Assert.True((float)nearLavaCrusted / nearLava > (float)crusted / tops, "the sulfur does not gather by the lava");
        }, seed);
    }

    [Fact]
    public void HellHasSulfurPocketsOnAMinorityOfItsCaveFaces()
    {
        InDynamic(() =>
        {
            int faces = 0, sulfur = 0;
            var top = WorldGenerationConfig.HellTopY >> Chunk.SizeShift;
            for (var cx = -6; cx <= 6; cx += 3)
            for (var cz = -6; cz <= 6; cz += 3)
            for (var cy = top - 1; cy >= top - 6; cy--)
            {
                var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                var blocks = chunk.Storage.ToDense();
                for (var x = 1; x < Chunk.SizeMask; x++)
                for (var y = 1; y < Chunk.SizeMask; y++)
                for (var z = 1; z < Chunk.SizeMask; z++)
                {
                    var id = blocks[Chunk.Idx(x, y, z)];
                    if (id == BlockType.Air || BlockType.IsFluid(id)) continue;
                    if (blocks[Chunk.Idx(x - 1, y, z)] != BlockType.Air && blocks[Chunk.Idx(x + 1, y, z)] != BlockType.Air
                        && blocks[Chunk.Idx(x, y - 1, z)] != BlockType.Air && blocks[Chunk.Idx(x, y + 1, z)] != BlockType.Air
                        && blocks[Chunk.Idx(x, y, z - 1)] != BlockType.Air && blocks[Chunk.Idx(x, y, z + 1)] != BlockType.Air)
                        continue;
                    faces++;
                    if (id == SulfurDeposits.Sulfur) sulfur++;
                }
            }
            output.WriteLine($"{faces} hell cave faces, {sulfur} sulfur");
            Assert.True(sulfur > 0, "no sulfur in hell");
            Assert.True(sulfur * 10 < faces, "sulfur covers too much of hell");
        });
    }
}

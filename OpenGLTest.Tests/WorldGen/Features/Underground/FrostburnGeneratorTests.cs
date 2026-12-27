using System;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>The frostburn ore (<see cref="FrostburnGenerator"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FrostburnGeneratorTests
{
    public FrostburnGeneratorTests() => TestContent.EnsureLoaded();

    // A column biome per (x, z) cell: stripes of frozen, taiga and forest, so every chunk holds all three
    private static Biome StripeAt(int localX) => (localX % 3) switch { 0 => Biome.Frozen, 1 => Biome.Taiga, _ => Biome.Forest };

    [Fact]
    public void StampOnlyReplacesStoneUnderColdColumnsAndEqualsThePointQuery()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var dirt = ContentRegistry.RequireBlock("dirt").Id;
        var biomes = new Biome[Chunk.Size * Chunk.Size];
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
            biomes[(x << Chunk.SizeShift) | z] = StripeAt(x);

        var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        var oreCells = 0;
        // Chunks across the band's top and bottom edges and its middle
        foreach (var y0 in new[] { WorldGenerationConfig.FrostburnMaxY, -64, WorldGenerationConfig.FrostburnMinY }
                     .Select(y => (y >> Chunk.SizeShift) << Chunk.SizeShift))
        for (var x0 = 0; x0 < 96; x0 += Chunk.Size)
        for (var z0 = 0; z0 < 96; z0 += Chunk.Size)
        {
            Array.Fill(blocks, stone);
            blocks[Chunk.Idx(1, 1, 1)] = dirt;
            FrostburnGenerator.Stamp(blocks, x0, y0, z0, biomes);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var got = blocks[Chunk.Idx(x, y, z)];
                if (x == 1 && y == 1 && z == 1) { Assert.Equal(dirt, got); continue; }
                var surface = StripeAt(x);
                Assert.Equal(FrostburnGenerator.HasOre(x0 + x, y0 + y, z0 + z, surface) ? FrostburnGenerator.OreBlock : stone, got);
                if (got != FrostburnGenerator.OreBlock) continue;
                oreCells++;
                Assert.True(FrostburnGenerator.IsColdSurface(surface));
                Assert.InRange(y0 + y, WorldGenerationConfig.FrostburnMinY, WorldGenerationConfig.FrostburnMaxY);
            }
        }
        Assert.True(oreCells > 0);
    }

    [Fact]
    public void TheFrozenCavesLostTheirExtraTinAndTinIsStillFoundEverywhere()
    {
        var tin = 0;
        for (var x = 0; x < 128; x++)
        for (var y = WorldGenerationConfig.TinMinY; y <= WorldGenerationConfig.TinMaxY; y += 4)
        for (var z = 0; z < 128; z += 2)
        {
            var plain = TinGenerator.HasOre(x, y, z, CaveBiome.Plain);
            Assert.Equal(plain, TinGenerator.HasOre(x, y, z, CaveBiome.FrozenEcho));
            if (plain) tin++;
        }
        Assert.True(tin > 0);
    }
}

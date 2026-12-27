using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>The cave biome richness of the four Y-band ores (CB-2).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveOreRichnessTests
{
    private sealed record Ore(
        string Name,
        Action<ushort[], int, int, int, CaveBiomeMap?> Stamp,
        Func<int, int, int, CaveBiome, bool> HasOre,
        CaveRichness Richness,
        ushort Block,
        int[] ChunkYs,
        bool Sandstone);

    private static readonly int[] ChunkXz = { -1, 0 };

    public CaveOreRichnessTests() => TestContent.EnsureLoaded();

    private static IEnumerable<Ore> Ores()
    {
        const int hematiteTop = WorldGenerationConfig.HematiteMaxY >> Chunk.SizeShift;
        yield return new Ore("malachite", MalachiteGenerator.Stamp, MalachiteGenerator.HasOre,
            MalachiteGenerator.Richness, MalachiteGenerator.OreBlock, new[] { -3, -2 }, false);
        yield return new Ore("coal", CoalGenerator.Stamp, CoalGenerator.HasOre,
            CoalGenerator.Richness, CoalGenerator.OreBlock, new[] { -3, -2 }, true);
        yield return new Ore("hematite", HematiteGenerator.Stamp, HematiteGenerator.HasOre,
            HematiteGenerator.Richness, HematiteGenerator.OreBlock, new[] { hematiteTop - 1, hematiteTop }, false);
        yield return new Ore("tin", TinGenerator.Stamp, TinGenerator.HasOre,
            TinGenerator.Richness, TinGenerator.OreBlock,
            new[] { WorldGenerationConfig.TinMinY >> Chunk.SizeShift, WorldGenerationConfig.TinMaxY >> Chunk.SizeShift },
            false);
    }

    /// <summary>Stone, with about a third of the cells sandstone when the ore hosts on it too.</summary>
    private static void FillHosts(ushort[] blocks, Ore ore, int x0, int y0, int z0)
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var sandstone = ContentRegistry.RequireBlock("sandstone").Id;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var h = SplitMix64.Mix((ulong)(uint)(x0 + x) * 0x9E3779B97F4A7C15UL
                                   ^ (ulong)(uint)(y0 + y) * 0xC2B2AE3D27D4EB4FUL
                                   ^ (ulong)(uint)(z0 + z) * 0x165667B19E3779F9UL);
            blocks[Chunk.Idx(x, y, z)] = ore.Sandstone && h % 3 == 0 ? sandstone : stone;
        }
    }

    private static CaveBiomeMap MapOf(Func<int, CaveBiome> biomeOf)
    {
        var map = new CaveBiomeMap();
        for (var i = 0; i < map.Cells.Length; i++) map.Cells[i] = (byte)biomeOf(i);
        map.Recount();
        return map;
    }

    private static ushort[] Stamped(Ore ore, CaveBiomeMap? map, int x0, int y0, int z0)
    {
        var blocks = new ushort[Chunk.BlockCount];
        FillHosts(blocks, ore, x0, y0, z0);
        ore.Stamp(blocks, x0, y0, z0, map);
        return blocks;
    }

    [Fact]
    public void TheStampEqualsThePointQueryInEveryBiome()
    {
        foreach (var ore in Ores())
        {
            var oreCells = 0;
            foreach (var biome in Enum.GetValues<CaveBiome>())
            {
                var map = MapOf(_ => biome);
                // Two chunks a biome keep the point queries affordable; the seams are covered by OreNoiseLatticeTests
                var (x0, y0, z0) = (ChunkXz[0] * Chunk.Size, ore.ChunkYs[^1] * Chunk.Size, ChunkXz[1] * Chunk.Size);
                oreCells += AssertMatchesPointQuery(ore, map, x0, y0, z0);
            }

            Assert.True(oreCells > 0, $"no {ore.Name} at all, so the comparison proves nothing");
        }
    }

    /// <summary>Asserts every cell of the stamp equals the point query with that cell's map biome; returns the ore count.</summary>
    private static int AssertMatchesPointQuery(Ore ore, CaveBiomeMap map, int x0, int y0, int z0)
    {
        var input = new ushort[Chunk.BlockCount];
        FillHosts(input, ore, x0, y0, z0);
        var output = Stamped(ore, map, x0, y0, z0);
        var oreCells = 0;
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var idx = Chunk.Idx(x, y, z);
            var biome = (CaveBiome)map.Cells[idx];
            var expected = ore.HasOre(x0 + x, y0 + y, z0 + z, biome) ? ore.Block : input[idx];
            if (output[idx] == ore.Block) oreCells++;
            if (output[idx] != expected)
                Assert.Fail($"{ore.Name}: the stamp and the point query disagree at ({x0 + x}, {y0 + y}, {z0 + z}) in {biome}");
        }

        return oreCells;
    }
}

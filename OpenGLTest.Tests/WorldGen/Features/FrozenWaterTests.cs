using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>
/// Which water freezes where (<see cref="SnowGenerator.SurfaceFreezes"/>) and the snow on its ice: a frozen tundra's
/// lakes and rivers freeze one cell deep over liquid water and wear no snow, a taiga's never freeze, and the sea's snow
/// fades out inside its ice edge, so the fringe of the frozen sea is bare ice. Read on the default Dynamic world.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FrozenWaterTests : IDisposable
{
    public FrozenWaterTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private static readonly Biome[] LandBiomes =
        [Biome.Forest, Biome.Desert, Biome.Taiga, Biome.Frozen, Biome.Steppe, Biome.Savanna, Biome.Jungle];

    [Fact]
    public void LakeAndRiverIceNeverWearsSnowAndTaigaWaterNeverFreezes()
    {
        var inlandIce = 0;
        for (var x = -3000; x <= 3000; x += 71)
        for (var z = -3000; z <= 3000; z += 71)
        foreach (var biome in LandBiomes)
        foreach (var height in (ReadOnlySpan<int>)[0, 40, 120, 180])
        {
            var frozen = SnowGenerator.SurfaceFreezes(x, z, height, biome, out var snowed);
            Assert.False(snowed, $"snow on {biome} lake ice at ({x}, {height}, {z})");
            if (biome == Biome.Taiga) Assert.False(frozen, $"taiga water froze at ({x}, {height}, {z})");
            if (frozen) inlandIce++;
        }

        Assert.True(inlandIce > 0, "no lake or river froze anywhere in the sweep");
    }

    [Fact]
    public void SeaSnowLiesInsideTheIceEdge()
    {
        Assert.True(WorldGenerationConfig.SeaIceSnowColdStart >= WorldGenerationConfig.FreezeColdThreshold);
        var bareFringe = 0;
        var buckets = new Dictionary<int, (bool Snow, bool Bare)>();
        for (var x = -1024; x <= 1024; x += 37)
        for (var z = -1024; z <= 1024; z += 37)
        {
            if (HotSpringGenerator.IsSite(x, z)) continue;
            var firstIce = -1;
            var firstSnow = -1;
            for (var step = 0; step <= 100; step++)
            {
                var cold = step / 100f;
                var frozen = SnowGenerator.IsFrozenWater(x, z, cold);
                var snowed = SnowGenerator.SnowsOnSeaIce(x, z, cold);
                Assert.False(snowed && !frozen, $"snow on open sea at ({x}, {z}), cold {cold}");
                Assert.False(firstSnow >= 0 && !snowed, $"sea snow at ({x}, {z}) melted as the cold rose to {cold}");
                if (frozen && firstIce < 0) firstIce = step;
                if (snowed && firstSnow < 0) firstSnow = step;
                if (!frozen) continue;
                var key = (int)MathF.Floor(cold * 100f);
                if (cold <= WorldGenerationConfig.SeaIceSnowColdStart
                    || cold >= WorldGenerationConfig.SeaIceSnowFullCold) continue;
                buckets.TryGetValue(key, out var seen);
                buckets[key] = (seen.Snow || snowed, seen.Bare || !snowed);
            }
            // Snow comes strictly later than the ice in every column, and the coldest sea wears it
            Assert.True(firstIce >= 0 && firstSnow > firstIce, $"no bare-ice fringe at ({x}, {z})");
            bareFringe++;
        }

        Assert.True(bareFringe > 0);
        // A ragged edge, not a contour: some cold inside the fade has both bare and snowed columns
        var mixed = false;
        foreach (var (snow, bare) in buckets.Values) mixed |= snow && bare;
        Assert.True(mixed, "every column of one cold agrees: the snow edge is a contour line");
    }

    [Fact]
    public void PermafrostLakesFreezeOneLayerOverLiquidWithoutSnow()
    {
        var blocks = new Blocks();
        var checkedColumns = 0;
        foreach (var (x, z, column, i) in WaterColumns(c => c == Biome.Frozen, 2, 16))
        {
            var level = column.WaterLevel[i];
            if (!SnowGenerator.SurfaceFreezes(x, z, column.Heights[i], Biome.Frozen, out _)) continue;
            Assert.Equal(TerrainGenerator.IceBlock, blocks.At(x, level, z));
            Assert.Equal(TerrainGenerator.SeaBlock, blocks.At(x, level - 1, z));
            Assert.NotEqual(TerrainGenerator.SnowBlock, blocks.At(x, level + 1, z));
            checkedColumns++;
        }

        Assert.True(checkedColumns > 0, "no frozen tundra lake column was checked");
    }

    [Fact]
    public void TaigaLakesAndRiversStayLiquid()
    {
        var blocks = new Blocks();
        var checkedColumns = 0;
        foreach (var (x, z, column, i) in WaterColumns(c => c == Biome.Taiga, 1, 16))
        {
            Assert.Equal(TerrainGenerator.SeaBlock, blocks.At(x, column.WaterLevel[i], z));
            checkedColumns++;
        }

        Assert.True(checkedColumns > 0, "no taiga lake column was checked");
    }

    [Fact]
    public void TheFrozenSeaWearsSnowOnlyWhereTheRuleSays()
    {
        var blocks = new Blocks();
        var bare = 0;
        var snowed = 0;
        // The cold sea's edge lies far from the spawn: walk a coarse grid on the cheap undithered biome first
        for (var x = -6000; x <= 6000 && (bare < 8 || snowed < 8); x += 24)
        for (var z = -6000; z <= 6000 && (bare < 8 || snowed < 8); z += 24)
        {
            var cold = TerrainGenerator.ColdWeight(x, z);
            if (cold <= WorldGenerationConfig.FreezeColdThreshold || cold >= WorldGenerationConfig.SeaIceSnowFullCold + 0.05f)
                continue;
            if (TerrainGenerator.BiomeAt(x, z) != Biome.Ocean) continue;
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var i = VoxelCoords.ColumnIndex(x & Chunk.SizeMask, z & Chunk.SizeMask);
            var level = column.WaterLevel[i];
            if (column.Heights[i] >= level) continue;
            if (!SnowGenerator.SurfaceFreezes(x, z, column.Heights[i], column.Biomes[i], out var snows)) continue;
            if (snows ? snowed >= 8 : bare >= 8) continue;
            // A feature standing in the sea (a skerry, a stack) owns its cells
            if (blocks.At(x, level, z) != TerrainGenerator.IceBlock) continue;
            var above = blocks.At(x, level + 1, z);
            Assert.True(snows == (above == TerrainGenerator.SnowBlock),
                $"the sea ice at ({x}, {z}) is {(snows ? "bare" : "snowed")} against the rule");
            if (snows) snowed++;
            else bare++;
        }

        Assert.True(bare > 0, "no bare sea ice was checked");
        Assert.True(snowed > 0, "no snowed sea ice was checked");
    }

    // Water columns of the chosen biome nearest the spawn whose water stands at least minDepth deep, one per chunk column
    private static IEnumerable<(int X, int Z, ColumnData Column, int Index)> WaterColumns(Func<Biome, bool> biome,
        int minDepth, int count)
    {
        var found = 0;
        for (var ring = 1; ring < 160 && found < count; ring++)
        for (var cx = -ring; cx <= ring && found < count; cx += 2)
        for (var cz = -ring; cz <= ring && found < count; cz += 2)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            if (TerrainGenerator.ColdWeight(cx * Chunk.Size + 8, cz * Chunk.Size + 8) < WorldGenerationConfig.ColdBiomeMinCold)
                continue;
            var column = ColumnCache.Get(cx, cz);
            for (var i = 0; i < column.Heights.Length; i++)
            {
                if (!biome(column.Biomes[i]) || column.LavaPool[i]) continue;
                var level = column.WaterLevel[i];
                if (level == TerrainGenerator.NoWater || level - column.Heights[i] < minDepth) continue;
                var x = cx * Chunk.Size + (i >> Chunk.SizeShift);
                var z = cz * Chunk.Size + (i & Chunk.SizeMask);
                if (FeatureExclusion.Intersects(x, z, x, z) || HotSpringGenerator.IsSite(x, z)) continue;
                found++;
                yield return (x, z, column, i);
                break;
            }
        }
    }

    /// <summary>Generated blocks on demand, one chunk per key.</summary>
    private sealed class Blocks
    {
        private readonly Dictionary<(int, int, int), Chunk> _chunks = new();

        internal ushort At(int x, int y, int z)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_chunks.TryGetValue(key, out var chunk))
                _chunks[key] = chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: true);
            return chunk.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
        }
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Volcanoes;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Volcanoes;

/// <summary>
/// The Charred province's rivers and its heat: a river keeps its channel into Charred land and runs with lava past the
/// Charred line, where it meets water the water column is quenched to obsidian so the two fluids never touch, nothing
/// grows over a lava river and no waterfall opens at one, and no snow or ice lies on Charred land at any
/// height.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CharredRiverTests : IDisposable
{
    private const int Seed = 1337;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public CharredRiverTests()
    {
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    private static VolcanoSite NearestVolcano()
    {
        Assert.True(VolcanoSites.TryFindNearest(0, 0, WorldGenerationConfig.VolcanoLocateRings, out var site),
            "no volcano within the locate rings of the origin");
        return site;
    }

    private static float Province(float x, float z) =>
        BiomeClassifier.VolcanicProvince(x, z, BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _));

    /// <summary>River points (a strong river weight, no lake) around the nearest volcano whose province lies within
    /// <paramref name="band"/> of the Charred line, on a coarse grid.</summary>
    private static List<(int X, int Z)> RiverPointsNearTheLine(float band, int max)
    {
        var volcano = NearestVolcano();
        var points = new List<(int, int)>();
        for (var dx = -4000; dx <= 4000 && points.Count < max; dx += 12)
        for (var dz = -4000; dz <= 4000 && points.Count < max; dz += 12)
        {
            var x = (int)volcano.X + dx;
            var z = (int)volcano.Z + dz;
            if (WaterBodies.RiverWeight(x, z) < 0.5f) continue;
            if (MathF.Abs(Province(x, z) - WorldGenerationConfig.VolcanicClassifyThreshold) > band) continue;
            points.Add((x, z));
        }
        return points;
    }

    private static (ColumnData Column, int Local) ColumnAt(int x, int z) =>
        (ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift),
            ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));

    [Fact]
    public void ARiverRunsWithLavaExactlyPastTheCharredLine()
    {
        int lava = 0, water = 0;
        foreach (var (px, pz) in RiverPointsNearTheLine(0.2f, 400))
        for (var d = -6; d <= 6; d += 3)
        {
            var x = px + d;
            var z = pz;
            var level = WaterBodies.WaterLevelAt(x, z, out var isLava);
            WaterBodies.SampleSurfaceWater(x, z, BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _),
                out var lake, out _, out _, out _, out var riverLevel, out _, out _, out _);
            // A pure river column: water standing at the river's level, no lake reaching it
            if (level == WaterBodies.NoWater || lake > 0f || level != riverLevel) continue;
            var past = Province(x, z) >= WorldGenerationConfig.VolcanicClassifyThreshold;
            // The sea is never lava, even where a river mouth reaches the province's coast
            Assert.Equal(past && TerrainGenerator.BiomeAt(x, z) != Biome.Ocean, isLava);
            var (column, local) = ColumnAt(x, z);
            if (column.WaterLevel[local] == level) Assert.Equal(isLava, column.LavaPool[local]);
            if (isLava) lava++;
            else water++;
        }
        Assert.True(lava > 0 && water > 0, $"sampled {lava} lava and {water} water river columns by the line");
    }

    [Fact]
    public void GeneratedWaterNeverTouchesGeneratedLava()
    {
        // The first river crossing the Charred line: a wet lava column beside a wet water column
        (int X, int Z)? crossing = null;
        foreach (var (px, pz) in RiverPointsNearTheLine(0.04f, 60))
        {
            for (var dx = -24; dx <= 24 && crossing == null; dx++)
            for (var dz = -24; dz <= 24 && crossing == null; dz++)
            {
                var (column, local) = ColumnAt(px + dx, pz + dz);
                if (!column.LavaPool[local] || column.Bed[local] >= column.WaterLevel[local]) continue;
                var (side, sideLocal) = ColumnAt(px + dx + 1, pz + dz);
                if (!side.LavaPool[sideLocal] && side.Bed[sideLocal] < side.WaterLevel[sideLocal])
                    crossing = (px + dx + 1, pz + dz);
            }
            if (crossing != null) break;
        }
        Assert.True(crossing != null, "no river crosses the Charred line near the volcano");
        var (cx, cz) = crossing!.Value;

        var (plugColumn, plugLocal) = ColumnAt(cx, cz);
        Assert.True(LavaPoolCrust.IsQuenched(plugColumn, cx & Chunk.SizeMask, cz & Chunk.SizeMask,
            cx & ~Chunk.SizeMask, cz & ~Chunk.SizeMask), "a water column beside lava is not quenched");

        // Generate the 3x3 chunks around the crossing at the river's level and check every face around the fluids
        var level = plugColumn.WaterLevel[plugLocal];
        var cy = level >> Chunk.SizeShift;
        var chunkX = cx >> Chunk.SizeShift;
        var chunkZ = cz >> Chunk.SizeShift;
        var cells = new Dictionary<(int, int, int), ushort>();
        for (var gx = chunkX - 1; gx <= chunkX + 1; gx++)
        for (var gz = chunkZ - 1; gz <= chunkZ + 1; gz++)
        {
            var chunk = new Chunk(null!, new Vector3(gx, cy, gz), generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                cells[((gx << Chunk.SizeShift) + x, (cy << Chunk.SizeShift) + y, (gz << Chunk.SizeShift) + z)] =
                    chunk.GetLocalBlock(x, y, z);
        }

        Assert.Equal(LavaPoolCrust.CrustBlock, cells[(cx, level, cz)]);
        var lavaCells = 0;
        (int, int, int)[] faces = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];
        foreach (var ((x, y, z), id) in cells)
        {
            if (id != LavaGenerator.LavaBlock) continue;
            lavaCells++;
            foreach (var (fx, fy, fz) in faces)
                if (cells.TryGetValue((x + fx, y + fy, z + fz), out var next))
                    Assert.True(next != TerrainGenerator.SeaBlock, $"lava at ({x}, {y}, {z}) touches water");
        }
        Assert.True(lavaCells > 0, "the crossing's chunks hold no lava");
    }

    [Fact]
    public void NoWaterfallOpensAtALavaRiver()
    {
        var columns = 0;
        foreach (var (px, pz) in RiverPointsNearTheLine(0.2f, 200))
        {
            var (column, local) = ColumnAt(px, pz);
            if (!column.LavaPool[local] || column.Bed[local] >= column.WaterLevel[local]) continue;
            columns++;
            Assert.True(WaterfallSites.NearLavaRivers(px, pz), $"a waterfall may open at the lava river ({px}, {pz})");
        }
        Assert.True(columns > 0, "no lava river column sampled");
    }

    [Fact]
    public void NothingGrowsOrStandsOverALavaRiver()
    {
        var checkedColumns = 0;
        foreach (var (px, pz) in RiverPointsNearTheLine(0.2f, 80))
        {
            var (column, local) = ColumnAt(px, pz);
            if (!column.LavaPool[local] || column.Bed[local] >= column.WaterLevel[local]) continue;
            var level = column.WaterLevel[local];
            // The channel holds lava from its crusted bed up to its level, and open air over it: no trunk, root, reed
            // or leaf stands in it
            for (var y = column.Heights[local] + 1; y <= level + 3; y++)
            {
                var chunk = new Chunk(null!, new Vector3(px >> Chunk.SizeShift, y >> Chunk.SizeShift, pz >> Chunk.SizeShift),
                    generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                var id = chunk.GetLocalBlock(px & Chunk.SizeMask, y & Chunk.SizeMask, pz & Chunk.SizeMask);
                Assert.Equal(y <= level ? LavaGenerator.LavaBlock : BlockType.Air, id);
            }
            if (++checkedColumns >= 6) break;
        }
        Assert.True(checkedColumns > 0, "no lava river column sampled");
    }

    [Fact]
    public void CharredLandHoldsNoSnowOrIceAtAnyHeight()
    {
        var volcano = NearestVolcano();
        int charred = 0, snowyElsewhere = 0;
        for (var dx = -3000; dx <= 3000; dx += 97)
        for (var dz = -3000; dz <= 3000; dz += 97)
        {
            var x = (int)volcano.X + dx;
            var z = (int)volcano.Z + dz;
            var (column, local) = ColumnAt(x, z);
            // Far above any snow line: anywhere else this height is full snow
            var peak = (int)WorldGenerationConfig.DynamicMountainSnowFullHeight + 10;
            if (column.Biomes[local] != Biome.Charred)
            {
                if (SnowGenerator.DepthAt(x, z, peak) > 0) snowyElsewhere++;
                continue;
            }
            charred++;
            foreach (var height in new[] { column.Heights[local], peak })
            {
                var cold = SnowGenerator.ColdWeightAt(x, z, height);
                Assert.Equal(0, SnowGenerator.DepthAt(x, z, height));
                Assert.False(SnowGenerator.HasSnow(x, z, cold), $"snow on Charred land at ({x}, {height}, {z})");
                Assert.False(SnowGenerator.IsFrozenWater(x, z, cold), $"ice on Charred land at ({x}, {z})");
            }
        }
        Assert.True(charred > 0 && snowyElsewhere > 0, $"sampled {charred} Charred and {snowyElsewhere} snowy columns");
    }
}

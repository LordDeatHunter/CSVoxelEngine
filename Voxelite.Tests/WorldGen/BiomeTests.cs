using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>Covers the biome split.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BiomeTests
{
    public BiomeTests() => TestContent.EnsureLoaded();

    /// <summary>The surface chunk of a world column and the height's local Y inside it.</summary>
    private static (Chunk Chunk, int Ly) SurfaceChunk(int x, int z, out int height)
    {
        height = ColumnCache.GetHeights(x >> Chunk.SizeShift, z >> Chunk.SizeShift)
            [((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
        var cy = height >> Chunk.SizeShift;
        var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, cy, z >> Chunk.SizeShift),
            generateBlockData: true);
        return (chunk, height - cy * Chunk.Size);
    }

    [Fact]
    public void OriginColumnIsForest()
    {
        Assert.Equal(Biome.Forest, TerrainGenerator.BiomeAt(0, 0));
    }

    [Fact]
    public void BiomeClassificationIsDeterministic()
    {
        for (var x = -600; x <= 600; x += 37)
        for (var z = -600; z <= 600; z += 41)
            Assert.Equal(TerrainGenerator.BiomeAt(x, z), TerrainGenerator.BiomeAt(x, z));
    }

    [Fact]
    public void EveryTreeGrowsInItsSpeciesBiome()
    {
        // Whatever roots in a land chunk is a species whose worldgen rules name the column's biome,
        // so no forest tree takes root in the sand and no desert species grows in the forest. Every
        // land biome some species is planted in (an oasis species counts only through its oases)
        // and whose chunk centers the scan meets must produce a tree, so no biome's check is vacuous.
        var required = new HashSet<Biome>();
        foreach (var species in TreeSpeciesRegistry.All)
        {
            if (species.Worldgen is not { Oasis: false } worldgen
                || !worldgen.Allows(WorldSeed.Profile)) continue;
            foreach (var biome in Enum.GetValues<Biome>())
                if (biome != Biome.Ocean && worldgen.GrowsIn(biome))
                    required.Add(biome);
        }

        Assert.NotEmpty(required);
        var seen = new HashSet<Biome>();
        var centers = new HashSet<Biome>();

        // Chebyshev rings outward, so the scan stops early once every biome has produced a tree;
        // a sparse biome keeps it going to the edge of the window, widened only if still unseen.
        bool Done() => required.IsSubsetOf(seen);
        bool CenterBiomesSeen() => required.Where(centers.Contains).All(seen.Contains);
        void ScanChunk(int cx, int cz)
        {
            var center = TerrainGenerator.BiomeAt(cx * Chunk.Size + 8, cz * Chunk.Size + 8);
            if (center == Biome.Ocean) return;
            centers.Add(center);

            for (var x = 0; x < Chunk.Size; x++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var worldX = cx * Chunk.Size + x;
                var worldZ = cz * Chunk.Size + z;
                if (!TreeGenerator.TryGetTree(worldX, worldZ, out var species, out _))
                    continue;
                var biome = TerrainGenerator.BiomeAt(worldX, worldZ);
                Assert.True(species.Worldgen!.GrowsIn(biome), $"{species.Name} rooted in {biome} at ({worldX}, {worldZ})");
                seen.Add(biome);
            }
        }

        const int window = 64;
        const int widened = 96;
        for (var ring = 0; ring <= widened && !Done(); ring++)
        {
            if (ring > window && CenterBiomesSeen()) break;
            for (var cx = -ring; cx <= ring && !Done(); cx++)
            for (var cz = -ring; cz <= ring && !Done(); cz++)
                if (Math.Max(Math.Abs(cx), Math.Abs(cz)) == ring)
                    ScanChunk(cx, cz);
        }

        foreach (var biome in required.Where(centers.Contains))
            Assert.True(seen.Contains(biome), $"no tree rooted in {biome}, though the scan met its chunks");
    }

    [Theory]
    [InlineData(WorldGenProfile.Legacy)]
    [InlineData(WorldGenProfile.Dynamic)]
    public void DesertAndSnowAreNeverNearAndTheDryCorridorIsSteppeOrTundra(WorldGenProfile profile)
    {
        WorldSeed.Apply(WorldSeed.Default, profile);
        try { AssertDesertSnowSeparation(profile); }
        finally { WorldSeed.Apply(WorldSeed.Default); }
    }

    private static void AssertDesertSnowSeparation(WorldGenProfile profile)
    {
        // The temperate band must be at least the full-detail load radius wide, so a player standing
        // on the last dune never has snow loaded around them. Hot = would be desert if fully dry (the
        // temperature band itself, independent of humidity luck); cold = the snow line. And the dry
        // corridor between them never passes a forest: every dry land column is desert, steppe or
        // frozen tundra unless the independent Dynamic volcanic province owns it. The coast is no part of the corridor:
        // the sea, and a Dynamic world's wide beaches.
        var bufferBlocks = StreamingConfig.ChunkRadius * Chunk.Size;
        const int stride = 8;
        const int window = 2048;
        // Cold seeds just outside the asserted window still count.
        var reach = window + bufferBlocks;
        var size = reach * 2 / stride + 1;
        int Coord(int g) => g * stride - reach;
        bool InWindow(int g) => Math.Abs(Coord(g)) <= window;

        var hot = new bool[size * size];
        var seed = new int[size * size];
        Array.Fill(seed, -1);
        var frontier = new List<int>();
        var hotInWindow = 0;
        var dryLandInWindow = 0;
        for (var gz = 0; gz < size; gz++)
        for (var gx = 0; gx < size; gx++)
        {
            var x = Coord(gx);
            var z = Coord(gz);
            var k = gz * size + gx;
            var band = profile == WorldGenProfile.Dynamic ? WorldGenerationConfig.DynamicEcotoneBand : 0f;
            hot[k] = BiomeClassifier.Classify(0f, TerrainGenerator.ColdWeight(x, z) - band,
                TerrainGenerator.WarmWeight(x, z) + band, 1f, 1f) == Biome.Desert;
            if (InWindow(gx) && InWindow(gz))
            {
                if (hot[k]) hotInWindow++;
                BiomeClassifier.SampleClimate(x, z, out _, out var humidity);
                var biome = TerrainGenerator.BiomeWeights(x, z, out var ocean, out _);
                if (biome == Biome.Charred && profile == WorldGenProfile.Dynamic)
                {
                    Assert.True(BiomeClassifier.VolcanicProvince(x, z, ocean) >= WorldGenerationConfig.VolcanicClassifyThreshold,
                        $"dry corridor volcanic override at ({x},{z}) lacks an owning province");
                }
                else if (biome != Biome.Ocean && !(biome == Biome.Beach && profile == WorldGenProfile.Dynamic)
                         && BiomeClassifier.DryOf(humidity) >= 0.5f)
                {
                    dryLandInWindow++;
                    Assert.True(biome is Biome.Desert or Biome.Steppe or Biome.Frozen,
                        $"dry land at ({x},{z}) classifies {biome}");
                }
            }

            if (SnowGenerator.DepthAt(x, z, 0) <= 0) continue;
            seed[k] = k;
            frontier.Add(k);
        }

        Assert.True(frontier.Count > 0, "no snow found in the scanned area");
        Assert.True(hotInWindow > 0, "no hot column found in the asserted window");
        Assert.True(dryLandInWindow > 0, "no dry land column found in the asserted window");

        // Multi-source 8-connected BFS from the snow. Ring r is a Chebyshev distance of r * stride,
        // a lower bound on the Euclidean band, so a failure measured on the diagonal is a real
        // shortfall rather than a test artifact. The rule is "no hot cell closer than bufferBlocks",
        // so rings stop before reaching it and a hot cell exactly bufferBlocks away is never visited.
        void Check(int k, int ring)
        {
            int gx = k % size, gz = k / size;
            if (!hot[k] || !InWindow(gx) || !InWindow(gz)) return;
            var s = seed[k];
            Assert.Fail($"hot column ({Coord(gx)},{Coord(gz)}) is {ring * stride} blocks (Chebyshev) from " +
                        $"snow at ({Coord(s % size)},{Coord(s / size)}), under the {bufferBlocks}-block load radius");
        }

        foreach (var k in frontier) Check(k, 0);
        for (var ring = 1; ring * stride < bufferBlocks && frontier.Count > 0; ring++)
        {
            var next = new List<int>();
            foreach (var k in frontier)
            {
                int gx = k % size, gz = k / size;
                for (var dz = -1; dz <= 1; dz++)
                for (var dx = -1; dx <= 1; dx++)
                {
                    int nx = gx + dx, nz = gz + dz;
                    if ((uint)nx >= (uint)size || (uint)nz >= (uint)size) continue;
                    var n = nz * size + nx;
                    if (seed[n] >= 0) continue;
                    seed[n] = seed[k];
                    next.Add(n);
                }
            }

            foreach (var n in next) Check(n, ring);
            frontier = next;
        }
    }
}

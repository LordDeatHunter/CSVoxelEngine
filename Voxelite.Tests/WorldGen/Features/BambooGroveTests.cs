using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>The bamboo groves (<see cref="BambooGroves"/>, <see cref="BambooStamp"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BambooGroveTests : IDisposable
{
    // A world with a grove a short walk from its origin, so the search stays quick
    internal const int NearbySeed = 42;

    public BambooGroveTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(NearbySeed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    /// <summary>The grove nearest the origin.</summary>
    internal static BambooGroves.Site Nearest()
    {
        for (var ring = 0; ring < 60; ring++)
        {
            var best = (from x in Enumerable.Range(-ring, 2 * ring + 1)
                from z in Enumerable.Range(-ring, 2 * ring + 1)
                where Math.Max(Math.Abs(x), Math.Abs(z)) == ring
                select BambooGroves.SiteOf(x, z)).FirstOrDefault(site => site != null);
            if (best != null) return best;
        }
        throw new InvalidOperationException("no bamboo grove near the origin");
    }

    [Fact]
    public void APandaLivesOnlyInABambooForest()
    {
        bool LivesIn(Biome biome, bool grove) => Enumerable.Range(0, 200).Any(roll =>
            WildlifeSpawnRules.Pick(biome, nearWater: true, roll / 200f, _ => true, grove: grove)?.Kind == WildlifeKind.Panda);

        Assert.DoesNotContain(Enum.GetValues<Biome>(), biome => LivesIn(biome, grove: false));
        // A grove grows in the jungle and in the forest at its edge
        Assert.True(LivesIn(Biome.Jungle, grove: true) && LivesIn(Biome.Forest, grove: true));
    }

    [Fact]
    public void EveryCulmStandsWholeFromTheGroundUpAcrossItsChunks()
    {
        var site = Nearest();
        var bamboo = ContentRegistry.RequireBlock("bamboo").Id;
        var reach = (int)site.Radius;
        var chunks = new Dictionary<(int, int, int), Chunk>();
        ushort At(int x, int y, int z, out byte state)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!chunks.TryGetValue(key, out var chunk))
            {
                chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                chunks[key] = chunk;
            }
            var cell = Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
            state = chunk.StateArray?[cell] ?? 0;
            return chunk.Storage.Get(cell);
        }

        int culms = 0, crossing = 0;
        for (var x = site.X - reach; x <= site.X + reach; x++)
        for (var z = site.Z - reach; z <= site.Z + reach; z++)
        {
            var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            var ground = column.Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
            var height = 0;
            byte foot = 0;
            for (var n = 1; n <= BambooConfig.MaxHeight + 1; n++)
            {
                if (At(x, ground + n, z, out var state) != bamboo) continue;
                if (n == 1) foot = state;
                Assert.True(n == height + 1, $"bamboo hangs at ({x}, {ground + n}, {z})");
                Assert.Equal(foot % BambooStamp.Places, state % BambooStamp.Places);
                height = n;
            }
            if (height == 0) continue;
            culms++;
            if (ground + 1 >> Chunk.SizeShift != ground + height >> Chunk.SizeShift) crossing++;
            Assert.True(BlockType.IsSolid(At(x, ground, z, out _)), $"nothing under the culm at ({x}, {ground}, {z})");
        }
        Assert.True(culms > 100 && crossing > 0, $"{culms} culms, {crossing} of them over a chunk border");
    }
}

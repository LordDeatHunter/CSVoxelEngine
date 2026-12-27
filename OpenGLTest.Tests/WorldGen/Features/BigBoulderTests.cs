using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>Big boulders (<see cref="BigBoulders"/>, <see cref="BoulderShape"/>, <see cref="BigBoulderStamp"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BigBoulderTests
{
    private const int SearchCells = 40;

    private static void WithSeed(WorldGenProfile profile, Action body)
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, profile);
            body();
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    // The accepted clusters in a square of cells round the origin, nearest first
    private static List<BoulderSite> Sites(int cells, int max)
    {
        var sites = new List<BoulderSite>();
        for (var ring = 0; ring <= cells && sites.Count < max; ring++)
        for (var gx = -ring; gx <= ring; gx++)
        for (var gz = -ring; gz <= ring; gz++)
        {
            if (Math.Max(Math.Abs(gx), Math.Abs(gz)) != ring) continue;
            var site = BigBoulders.SiteAt(gx, gz);
            if (site.Exists) sites.Add(site);
        }
        return sites;
    }

    // Generated chunks by chunk coordinate, each filled once
    private sealed class World
    {
        private readonly Dictionary<(int, int, int), Chunk> _chunks = new();

        internal ushort BlockAt(int x, int y, int z)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_chunks.TryGetValue(key, out var chunk))
            {
                chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                _chunks[key] = chunk;
            }
            return chunk.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask);
        }
    }

    [Fact]
    public void ASiteIsTheSameFromEveryChunkItReaches()
    {
        WithSeed(WorldGenProfile.Dynamic, () =>
        {
            var crossing = 0;
            foreach (var site in Sites(SearchCells, 60))
            {
                var crosses = site.MinX >> Chunk.SizeShift != site.MaxX >> Chunk.SizeShift
                              || site.MinZ >> Chunk.SizeShift != site.MaxZ >> Chunk.SizeShift
                              || site.MinY >> Chunk.SizeShift != site.MaxY >> Chunk.SizeShift;
                if (!crosses) continue;
                crossing++;
                var world = new World();
                for (var i = 0; i < site.Count; i++)
                {
                    var id = world.BlockAt(site.X[i], site.Y[i], site.Z[i]);
                    if (id == site.Block[i]) continue;
                    // Only a branch's wood keeps its cell above the ground; under it a cave or a buried mineshaft may dig
                    // the boulder's foot away
                    Assert.True(!site.AboveGround[i] || BlockType.IsTreeWood(id),
                        $"cell {site.X[i]},{site.Y[i]},{site.Z[i]} holds {BlockType.ById[id]?.Name} instead of {BlockType.ById[site.Block[i]]?.Name}");
                }
                if (crossing >= 6) break;
            }
            Assert.True(crossing > 0, "some boulders cross a chunk border");
        });
    }
}

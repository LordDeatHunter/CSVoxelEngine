using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Shapes;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Desert;

/// <summary>The desert's oil pools (<see cref="OilPools"/>) as the world lays them, over several seeds.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OilPoolTests
{
    private static readonly int[] Seeds = [WorldSeed.Default, 4242];

    private static void WithSeeds(Action<int> body)
    {
        TestContent.EnsureLoaded();
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                body(seed);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    // The pools of the cells within the given ring of the origin under the applied seed
    private static List<BowlPool> Sites(int ring)
    {
        var sites = new List<BowlPool>();
        for (var cellX = -ring; cellX <= ring; cellX++)
        for (var cellZ = -ring; cellZ <= ring; cellZ++)
            if (OilPools.SiteInCell(cellX, cellZ) is { } site)
                sites.Add(site);
        return sites;
    }

    // Generated cells by world position, one chunk at a time as asked for
    private sealed class Cells
    {
        private readonly Dictionary<(int, int, int), ushort[]> _chunks = new();

        internal ushort At(int x, int y, int z)
        {
            var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_chunks.TryGetValue(key, out var cells))
            {
                var chunk = new Chunk(null!, new Vector3(key.Item1, key.Item2, key.Item3), generateBlockData: false);
                ChunkTerrainFill.GenerateBlockData(chunk);
                _chunks[key] = cells = chunk.Storage.ToDense();
            }
            return cells[Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)];
        }
    }

    private static int GroundAt(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        return column.Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
    }

    [Fact]
    public void TheOilIsHeldOnEverySideStandsLevelAndSitsFlush()
    {
        var oil = OilPools.OilBlock;
        var pools = 0;
        WithSeeds(seed =>
        {
            foreach (var site in Sites(24).Take(6))
            {
                pools++;
                var cells = new Cells();
                var oilCells = 0;
                var flush = false;
                for (var x = site.X - site.Reach; x <= site.X + site.Reach; x++)
                for (var z = site.Z - site.Reach; z <= site.Z + site.Reach; z++)
                {
                    if (!site.InFootprint(x, z)) continue;
                    if (!site.IsFluid(x, z))
                    {
                        // A dry column beside the oil is never under its surface, and one is level with it
                        if (site.IsFluid(x - 1, z) || site.IsFluid(x + 1, z) || site.IsFluid(x, z - 1) || site.IsFluid(x, z + 1))
                        {
                            var shore = GroundAt(x, z);
                            Assert.True(shore >= site.Level,
                                $"seed {seed} pool ({site.X},{site.Z}) shore ({x},{z}) at {shore} is under the oil at {site.Level}");
                            flush |= shore == site.Level;
                        }
                        continue;
                    }
                    for (var y = site.Level - 6; y <= site.Level + 2; y++)
                    {
                        if (cells.At(x, y, z) != oil) continue;
                        oilCells++;
                        Assert.True(y <= site.Level, $"seed {seed} pool ({site.X},{site.Z}) oil at ({x},{y},{z}) over its level");
                        // Every side and the cell under it hold the oil: more oil or a solid, never air or another fluid
                        foreach (var (nx, ny, nz) in new[] { (x - 1, y, z), (x + 1, y, z), (x, y, z - 1), (x, y, z + 1), (x, y - 1, z) })
                        {
                            var n = cells.At(nx, ny, nz);
                            Assert.True(n == oil || (n != BlockType.Air && !BlockType.IsFluid(n)),
                                $"seed {seed} pool ({site.X},{site.Z}) oil at ({x},{y},{z}) spills into ({nx},{ny},{nz}) id {n}");
                        }
                    }
                }
                Assert.True(oilCells > 0, $"seed {seed} pool ({site.X},{site.Z}) holds no oil");
                Assert.True(flush, $"seed {seed} pool ({site.X},{site.Z}) sits sunk: no shore is level with its oil");
            }
        });
        Assert.True(pools > 0, "no pool in the scan");
    }

    [Fact]
    public void EveryColumnOfAPoolFindsThatPool()
    {
        WithSeeds(seed =>
        {
            foreach (var site in Sites(24).Take(6))
            for (var x = site.X - site.Reach; x <= site.X + site.Reach; x++)
            for (var z = site.Z - site.Reach; z <= site.Z + site.Reach; z++)
            {
                if (!site.InFootprint(x, z)) continue;
                Assert.True(OilPools.TryGetSite(x, z, out var found) && found.X == site.X && found.Z == site.Z
                            && found.Level == site.Level,
                    $"seed {seed} pool ({site.X},{site.Z}) column ({x},{z}) finds another or none");
                Assert.True(OilPools.Meets(x, z, x, z), $"seed {seed} pool ({site.X},{site.Z}) Meets misses ({x},{z})");
            }
        });
    }
}

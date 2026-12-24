using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Shapes;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Desert;

/// <summary>
/// The desert's oil pools (<see cref="OilPools"/>) as the world lays them, over several seeds: the oil is held on every
/// side and from below, stands level and flush with its lowest shore (never spilling or hanging), every column of a
/// pool finds that same pool, the pools keep clear of the spawn and the desert's other landmarks, and one is found
/// from the middle of every desert. In the "Worldgen seed" collection because it swaps the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OilPoolTests(ITestOutputHelper output)
{
    private static readonly int[] Seeds = [WorldSeed.Default, 4242, 90210, 777];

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
        var sizes = new List<string>();
        WithSeeds(seed =>
        {
            foreach (var site in Sites(24))
            {
                pools++;
                var cells = new Cells();
                var oilCells = 0;
                var flush = false;
                var (minX, maxX, minZ, maxZ, deepest) = (int.MaxValue, int.MinValue, int.MaxValue, int.MinValue, 0);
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
                        (minX, maxX, minZ, maxZ) = (Math.Min(minX, x), Math.Max(maxX, x), Math.Min(minZ, z), Math.Max(maxZ, z));
                        deepest = Math.Max(deepest, site.Level - y + 1);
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
                sizes.Add($"{maxX - minX + 1}x{maxZ - minZ + 1}x{deepest}");
            }
        });
        output.WriteLine($"{pools} pools checked, across x along x deep: {string.Join(' ', sizes)}");
        Assert.True(pools >= 10, $"only {pools} pools in the scan");
    }

    [Fact]
    public void EveryColumnOfAPoolFindsThatPool()
    {
        WithSeeds(seed =>
        {
            foreach (var site in Sites(10))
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

    [Fact]
    public void PoolsKeepClearOfTheSpawnTheWaterAndTheDesertsLandmarks()
    {
        WithSeeds(seed =>
        {
            foreach (var site in Sites(16))
            {
                var where = $"seed {seed} pool ({site.X},{site.Z})";
                Assert.True(Math.Sqrt((double)site.X * site.X + (double)site.Z * site.Z) > OilPoolConfig.SpawnClearance,
                    $"{where} lies by the spawn");
                Assert.False(FeatureExclusion.Intersects(site.X - site.Reach, site.Z - site.Reach, site.X + site.Reach,
                    site.Z + site.Reach), $"{where} meets a big feature");
                for (var x = site.X - site.Reach; x <= site.X + site.Reach; x++)
                for (var z = site.Z - site.Reach; z <= site.Z + site.Reach; z++)
                {
                    if (!site.InFootprint(x, z)) continue;
                    Assert.False(OasisGenerator.IsDisc(x, z), $"{where} reaches an oasis at ({x},{z})");
                    Assert.False(HotSpringGenerator.TryGetSite(x, z, out _), $"{where} reaches a hot spring at ({x},{z})");
                    Assert.True(BowlPool.IsDryLand(x, z), $"{where} reaches the sea, a lake or a river at ({x},{z})");
                }
            }
        });
    }

    [Fact]
    public void APoolIsFoundFromTheMiddleOfEveryDesert()
    {
        const int step = 96;
        const int scan = 3000;
        var found = new List<double>();
        var oasisFound = new List<double>();
        WithSeeds(seed =>
        {
            var middles = 0;
            for (var x = -scan; x <= scan; x += step)
            for (var z = -scan; z <= scan; z += step)
            {
                // A desert's middle: desert itself and all round it a few hundred blocks out
                if (!IsDeepDesert(x, z) || !IsDeepDesert(x - 256, z) || !IsDeepDesert(x + 256, z)
                    || !IsDeepDesert(x, z - 256) || !IsDeepDesert(x, z + 256)) continue;
                middles++;
                Assert.True(OilPools.TryFindNearest(x, z, OilPoolConfig.LocateRings, out var pool),
                    $"seed {seed}: no pool from the desert at ({x},{z})");
                found.Add(Math.Sqrt(Math.Pow(pool.X - x, 2) + Math.Pow(pool.Z - z, 2)));
                oasisFound.Add(NearestOasis(x, z));
            }
            output.WriteLine($"seed {seed}: {middles} desert middles");
        });
        if (found.Count == 0) return;
        found.Sort();
        oasisFound.Sort();
        output.WriteLine($"nearest pool from a desert middle: median {found[found.Count / 2]:0}, max {found[^1]:0} over {found.Count}");
        output.WriteLine($"nearest oasis from a desert middle: median {oasisFound[oasisFound.Count / 2]:0}, max {oasisFound[^1]:0}");
    }

    private static bool IsDeepDesert(int x, int z) =>
        TerrainGenerator.BiomeWeights(x, z, out _, out var desert) == Biome.Desert && desert >= 0.9f;

    private static double NearestOasis(int x, int z)
    {
        var best = double.MaxValue;
        const int shift = WorldFeatureConfig.OasisCellShift;
        for (var cellX = (x >> shift) - 16; cellX <= (x >> shift) + 16; cellX++)
        for (var cellZ = (z >> shift) - 16; cellZ <= (z >> shift) + 16; cellZ++)
            if (OasisGenerator.TryGetCenter(cellX, cellZ, out var ox, out var oz, out _))
                best = Math.Min(best, Math.Sqrt(Math.Pow(ox - x, 2) + Math.Pow(oz - z, 2)));
        return best;
    }
}

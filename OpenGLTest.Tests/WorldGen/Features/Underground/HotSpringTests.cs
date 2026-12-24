using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features.Underground;
using Xunit;
using Xunit.Abstractions;
using VoxelEngine.WorldGen.Shapes;

namespace VoxelEngine.Tests.WorldGen.Features.Underground;

/// <summary>
/// The hot springs (<see cref="HotSpringGenerator"/>, <see cref="BowlPool"/>) as the world lays them, over many
/// sites and seeds: the water never stands over the ground beside it, its shore is a step at most and meets the water
/// somewhere, sizes run from small pools to a few wide ones, the floor is sulfur, the generation is deterministic, and
/// <see cref="HotSpringGenerator.Meets"/> never misses a footprint column. In the "Worldgen seed" collection because it
/// swaps the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class HotSpringTests(ITestOutputHelper output)
{
    private static readonly int[] Seeds = [WorldSeed.Default, 4242, 90210];

    // The springs of the cells within the given ring of the origin under the applied seed
    private static List<BowlPool> Sites(int ring)
    {
        var sites = new List<BowlPool>();
        for (var cellX = -ring; cellX <= ring; cellX++)
        for (var cellZ = -ring; cellZ <= ring; cellZ++)
            if (HotSpringGenerator.SiteInCell(cellX, cellZ) is { } site)
                sites.Add(site);
        return sites;
    }

    private static (int Height, int Water) Column(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return (column.Heights[i], column.WaterLevel[i]);
    }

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

    [Fact]
    public void TheWaterNeverStandsOverItsShoreAndTheShoreIsAStepAtMost()
    {
        var checkedSites = 0;
        WithSeeds(seed =>
        {
            foreach (var site in Sites(12))
            {
                checkedSites++;
                var meets = false;
                for (var x = site.X - site.Reach; x <= site.X + site.Reach; x++)
                for (var z = site.Z - site.Reach; z <= site.Z + site.Reach; z++)
                {
                    if (!site.IsFluid(x, z)) continue;
                    var (height, water) = Column(x, z);
                    Assert.True(water == site.Level && height < water,
                        $"seed {seed} spring ({site.X},{site.Z}) column ({x},{z}) holds h {height} w {water}, level {site.Level}");
                    foreach (var (nx, nz) in new[] { (x - 1, z), (x + 1, z), (x, z - 1), (x, z + 1) })
                    {
                        if (site.IsFluid(nx, nz)) continue;
                        var (shore, shoreWater) = Column(nx, nz);
                        // The shore holds the water in (never under its surface) and is a step at most over it
                        Assert.True(shore >= site.Level && shoreWater < shore,
                            $"seed {seed} spring ({site.X},{site.Z}): water at ({x},{z}) stands over the shore ({nx},{nz}) h {shore}");
                        Assert.True(shore - site.Level <= 1,
                            $"seed {seed} spring ({site.X},{site.Z}): shore ({nx},{nz}) h {shore} walls the water at {site.Level}");
                        meets |= shore == site.Level;
                    }
                }
                Assert.True(meets, $"seed {seed} spring ({site.X},{site.Z}): no shore column is level with its water");
            }
        });
        output.WriteLine($"{checkedSites} springs checked");
        Assert.True(checkedSites >= 30, $"only {checkedSites} springs in the scan");
    }

    [Fact]
    public void SizesRunFromSmallPoolsToAFewWideOnes()
    {
        var radii = new List<float>();
        WithSeeds(_ => radii.AddRange(Sites(30).Select(site => site.Radius)));

        var small = radii.Count(r => r < 3.5f);
        var wide = radii.Count(r => r >= 7f);
        output.WriteLine($"{radii.Count} springs, {small} small, {wide} wide, largest {radii.Max():0.0}");
        Assert.True(wide > 0, "no wide spring");
        Assert.True(small > wide, "wide springs are no rarer than small ones");
        Assert.True(radii.Max() >= 2f * radii.Min(), "the springs are all about one size");
    }

    [Fact]
    public void EveryWaterColumnHasASulfurFloor()
    {
        var sulfur = ContentRegistry.RequireBlock("sulfur_block").Id;
        WithSeeds(seed =>
        {
            foreach (var site in Sites(4))
            {
                var chunks = new Dictionary<int, ushort[]>();
                for (var x = site.X - site.Reach; x <= site.X + site.Reach; x++)
                for (var z = site.Z - site.Reach; z <= site.Z + site.Reach; z++)
                {
                    if (!site.IsFluid(x, z)) continue;
                    var (height, _) = Column(x, z);
                    var key = HashCode.Combine(x >> Chunk.SizeShift, height >> Chunk.SizeShift, z >> Chunk.SizeShift);
                    if (!chunks.TryGetValue(key, out var cells))
                    {
                        var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, height >> Chunk.SizeShift,
                            z >> Chunk.SizeShift), generateBlockData: false);
                        ChunkTerrainFill.GenerateBlockData(chunk);
                        chunks[key] = cells = chunk.Storage.ToDense();
                    }
                    var cell = cells[Chunk.Idx(x & Chunk.SizeMask, height & Chunk.SizeMask, z & Chunk.SizeMask)];
                    Assert.True(cell == sulfur,
                        $"seed {seed} spring ({site.X},{site.Z}) floor ({x},{height},{z}) is id {cell}");
                }
            }
        });
    }

    [Fact]
    public void SitesAreAPureFunctionOfTheCellAndTheSeed()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(4242, WorldGenProfile.Dynamic);
            var first = Sites(10).Select(Describe).ToList();
            WorldSeed.Apply(90210, WorldGenProfile.Dynamic);
            var other = Sites(10).Select(Describe).ToList();
            WorldSeed.Apply(4242, WorldGenProfile.Dynamic);
            var again = Sites(10).Select(Describe).ToList();

            Assert.Equal(first, again);
            Assert.NotEqual(first, other);
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }

        static string Describe(BowlPool site) => $"{site.X},{site.Z},{site.Radius},{site.Level},{site.Twin}";
    }

    [Fact]
    public void MeetsNeverMissesAFootprintColumn()
    {
        WithSeeds(seed =>
        {
            foreach (var site in Sites(6))
            for (var x = site.X - site.Reach; x <= site.X + site.Reach; x++)
            for (var z = site.Z - site.Reach; z <= site.Z + site.Reach; z++)
            {
                if (!HotSpringGenerator.IsSite(x, z)) continue;
                Assert.True(HotSpringGenerator.Meets(x, z, x, z), $"seed {seed}: Meets misses footprint column ({x},{z})");
            }
        });
    }
}

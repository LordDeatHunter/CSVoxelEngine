using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Desert;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Desert;

/// <summary>
/// The desert's salt flats (<see cref="SaltFlats"/>) as the world lays them: a pan is dead level, meets the ground round
/// it without a ledge, and is salt with some lithium crust on it. In the "Worldgen seed" collection
/// because it swaps the seed.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SaltFlatTests
{
    [Fact]
    public void APanIsLevelSaltWithCrustsAndMeetsTheGroundRoundIt()
    {
        TestContent.EnsureLoaded();
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            foreach (var (x, z) in new[] { (0, 0), (4500, 0) })
            {
                Assert.True(SaltFlats.TryFindNearest(x, z, SaltFlatConfig.LocateRings, out var site), $"no flat round ({x}, {z})");
                Check(site, $"flat ({site.X}, {site.Level}, {site.Z})");
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    private static void Check(SaltFlat site, string name)
    {
        var cells = new GeneratedCells();
        var crusts = 0;
        for (var x = site.X - site.Reach; x <= site.X + site.Reach; x++)
        for (var z = site.Z - site.Reach; z <= site.Z + site.Reach; z++)
        {
            var ground = GroundAt(x, z);
            if (site.InFootprint(x, z))
                foreach (var next in new[] { GroundAt(x + 1, z), GroundAt(x, z + 1) })
                    Assert.True(Math.Abs(next - ground) <= 2, $"{name} steps from {ground} to {next} at ({x}, {z})");
            if (!site.IsPan(x, z)) continue;
            Assert.True(ground == site.Level, $"{name} stands at {ground} at ({x}, {z})");
            var over = cells.Cell(x, site.Level + 1, z).Id;
            if (over != SaltFlats.CrustBlock) continue;
            crusts++;
            Assert.Equal(SaltFlats.PanBlock, cells.Cell(x, site.Level, z).Id);
        }
        Assert.True(crusts > 0, $"{name} has no lithium on it");
    }

    private static int GroundAt(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        return column.Heights[((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask)];
    }
}

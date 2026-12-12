using System;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>
/// Rivers run in valleys (<see cref="WaterBodies.WithRiverValley"/>): the river sits at sea level, and
/// cutting its channel straight into forest land a dozen or more blocks higher left water at the bottom
/// of a narrow, walled trench. The valley lowers the land around a channel to a floodplain just over
/// the water, so the banks beside a river stay low, and it only ever lowers land.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RiverValleyTests
{
    public RiverValleyTests() => TestContent.EnsureLoaded();

    private const int Range = 4000;

    public static TheoryData<WorldGenProfile> Profiles => [WorldGenProfile.Legacy, WorldGenProfile.Dynamic];

    [Theory]
    [MemberData(nameof(Profiles))]
    public void TheValleyOnlyLowersLandAndCutsSomewhere(WorldGenProfile profile) =>
        InProfile(profile, ValleyOnlyLowersLand);

    private static void ValleyOnlyLowersLand()
    {
        var lowered = 0;
        for (var x = -Range; x <= Range; x += 23)
        for (var z = -Range; z <= Range; z += 23)
        {
            var valley = TerrainGenerator.LandHeight(x, z, out _, out _, out _, out _);
            var free = TerrainGenerator.ValleyFreeLandHeight(x, z, out _, out _, out _, out _);
            Assert.True(valley <= free + 1e-3f, $"the valley raised ({x}, {z}) from {free} to {valley}");
            if (valley < free - 1f) lowered++;
        }

        Assert.True(lowered > 0, "no river valley lowered any sampled column");
    }

    /// <summary>
    /// Beside a river's water the ground stands at most a channel's depth over the water within a few
    /// blocks: the channel cuts <see cref="WorldGenerationConfig.RiverBedDepth"/> into a floodplain
    /// <see cref="WorldGenerationConfig.RiverValleyFloorHeight"/> over it, never a trench into the full
    /// land. Measured on the generated columns, away from an elevated great lake (whose raised river ramp
    /// keeps its own banks) and from the sea.
    /// </summary>
    [Theory]
    [MemberData(nameof(Profiles))]
    public void RiverWaterRunsBetweenLowBanks(WorldGenProfile profile) => InProfile(profile, WaterRunsBetweenLowBanks);

    private static void WaterRunsBetweenLowBanks()
    {
        const int ring = 8;
        const float bankRise = WorldGenerationConfig.RiverValleyFloorHeight + WorldGenerationConfig.RiverBedDepth;
        var wet = 0;
        var trenched = 0;
        for (var x = -Range; x <= Range; x += 7)
        for (var z = -Range; z <= Range; z += 7)
        {
            if (WaterBodies.RiverWeight(x, z) < 0.9f) continue;
            var (height, level) = Column(x, z);
            if (level != WorldGenerationConfig.SeaLevel || height >= level) continue;
            if (GreatLakes.RiverValleyShield(x, z) > 0f) continue;
            TerrainGenerator.LandHeight(x, z, out var biome, out var ocean, out _, out _);
            if (biome == Biome.Ocean || ocean > 0f) continue;

            wet++;
            // A trench walls the water in on both sides: along some axis through the column (the four
            // pairs of opposite ring points), both ends stand high. Along the river both ends are water,
            // and a valley side may climb on one hand where a hill meets the floodplain, never on both.
            var walled = false;
            foreach (var (dx, dz) in Axes)
            {
                var a = Column(x + dx * ring, z + dz * ring).Height;
                var b = Column(x - dx * ring, z - dz * ring).Height;
                if (Math.Min(a, b) > level + bankRise) walled = true;
            }

            if (walled) trenched++;
        }

        Assert.True(wet >= 20, $"only {wet} wet river columns in the scanned region");
        Assert.True(trenched * 10 <= wet, $"{trenched} of {wet} river columns lie in a trench");
    }

    // Runs a check on the default seed under one generation profile, restoring the shared seed after
    private static void InProfile(WorldGenProfile profile, Action check)
    {
        var seed = WorldSeed.Value;
        var previous = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, profile);
            check();
        }
        finally { WorldSeed.Apply(seed, previous); }
    }

    private static readonly (int Dx, int Dz)[] Axes = [(1, 0), (0, 1), (1, 1), (1, -1)];

    private static (int Height, int Level) Column(int x, int z)
    {
        var cx = x >> Chunk.SizeShift;
        var cz = z >> Chunk.SizeShift;
        var column = ColumnCache.Get(cx, cz);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        return (column.Heights[i], column.WaterLevel[i]);
    }
}

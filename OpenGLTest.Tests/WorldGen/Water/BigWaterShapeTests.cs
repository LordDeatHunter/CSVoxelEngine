using System;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Water;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>
/// The Dynamic world's bigger water shapes: big rivers (<see cref="BigRivers"/>), which grow out of the ordinary river
/// band, and pond islands (<see cref="LakeIslands"/>), which stand dry inside a ring of water.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BigWaterShapeTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Fact]
    public void AGradeZeroRiverIsTheOrdinaryRiver()
    {
        Assert.Equal(WorldGenerationConfig.RiverWidth, BigRivers.ChannelWidth(0f));
        Assert.Equal(WorldGenerationConfig.RiverValleyWidth, BigRivers.ValleyWidth(0f));
        Assert.Equal(WorldGenerationConfig.RiverFloodplainShare, BigRivers.FloodplainShare(0f), 5);
    }

    [Fact]
    public void ABiggerGradeNeverNarrowsOrShallowsTheRiver()
    {
        for (var g = 0; g < 10; g++)
        {
            float a = g / 10f, b = (g + 1) / 10f;
            Assert.True(BigRivers.ChannelWidth(b) > BigRivers.ChannelWidth(a));
            Assert.True(BigRivers.ValleyWidth(b) > BigRivers.ValleyWidth(a));
            Assert.True(BigRivers.ValleyWidth(b) > BigRivers.ChannelWidth(b), "the channel outgrew its valley");
            Assert.InRange(BigRivers.FloodplainShare(b), 0f, 1f);
        }
        Assert.True(BigWaterConfig.BigRiverBedDepth > WorldGenerationConfig.RiverBedDepth);
    }

    [Fact]
    public void ALegacyWorldHasOnlyOrdinaryRivers()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        for (var x = -4000; x < 4000; x += 97)
        for (var z = -4000; z < 4000; z += 97)
        {
            Assert.Equal(0f, BigRivers.Grade(x, z));
            Assert.Equal(WorldGenerationConfig.RiverBedDepth, BigRivers.BedDepth(x, z));
        }
    }

    [Fact]
    public void BigRiversAreWiderAndDeeperThanOrdinaryOnes()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        int big = 0, bigRiver = 0, ordinary = 0, ordinaryRiver = 0, deepBig = 0;
        for (var x = -4000; x < 4000; x += 13)
        for (var z = -4000; z < 4000; z += 13)
        {
            var grade = BigRivers.Grade(x, z);
            var inRiver = WaterBodies.RiverWeight(x, z) > 0f;
            if (grade > 0.7f)
            {
                big++;
                if (!inRiver) continue;
                bigRiver++;
                if (WaterBodies.RiverWeight(x, z) > 0.9f && Height(x, z) < -WorldGenerationConfig.RiverBedDepth) deepBig++;
            }
            else if (grade == 0f)
            {
                ordinary++;
                if (inRiver) ordinaryRiver++;
            }
        }

        Assert.True(bigRiver > 0 && ordinaryRiver > 0, "the scan found no rivers of one kind");
        // The same river band covers more ground where it is big, and its channel is cut under the ordinary bed
        Assert.True(bigRiver / (float)big > ordinaryRiver / (float)ordinary,
            $"big {bigRiver}/{big} vs ordinary {ordinaryRiver}/{ordinary}");
        Assert.True(deepBig > 0, "no big river channel is cut deeper than an ordinary river's bed");
    }

    [Fact]
    public void AnIslandCrestIsNeverCarvedUnderTheWater()
    {
        const int surface = 10;
        foreach (var height in new[] { 2f, 10f, 30f })
        {
            // An island's crest is where the column ends, whatever stood there
            Assert.Equal(surface + 3, LakeIslands.CarveTarget(surface + 3, surface, height));
            // A lake floor only ever digs
            Assert.Equal(MathF.Min(surface - 4, height), LakeIslands.CarveTarget(surface - 4, surface, height));
        }
    }

    [Fact]
    public void APondIslandStandsDryInARingOfWater()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var islands = 0;
        for (var gx = -20; gx < 20; gx++)
        for (var gz = -20; gz < 20; gz++)
        {
            if (!TerrainSites.TryRoll(gx, gz, WorldGenerationConfig.LakeCellBlocks, WaterBodies.LakeSalt,
                    WorldGenerationConfig.LakeChance, WorldGenerationConfig.LakeRadiusSkew, out var hash, out var cx,
                    out var cz, out var size)) continue;
            var site = WaterBodies.PondSiteAt(gx, gz);
            if (!site.Accepted) continue;
            var nominal = MathUtils.Lerp(WorldGenerationConfig.LakeMinRadius, WorldGenerationConfig.LakeMaxRadius, size);
            if (!LakeIslands.TryGetIsland(new PondCandidate(hash, cx, cz, nominal, size, site.Steep), out var ix, out var iz,
                    out var radius, out _)) continue;
            int x = (int)MathF.Floor(ix), z = (int)MathF.Floor(iz);
            // Only a pond that holds water all round (a desert's, or one by its edge, never fills) and is no other
            // water body's
            var biome = BiomeClassifier.BiomeWeights(ix, iz, out _, out var desert);
            if (!WaterBodies.CanHoldSurfaceWater(biome) || WaterBodies.SurfaceWaterGate(desert) < 1f) continue;
            if (Level(x, z) != site.Surface && Level(x, z) != WaterBodies.NoWater) continue;
            islands++;

            Assert.True(Height(x, z) > site.Surface, $"the island at ({x},{z}) is under its lake");
            var wet = 0;
            const int ring = 16;
            var reach = radius * (1f + BigWaterConfig.LakeIslandShapeAmplitude) + 2f;
            for (var i = 0; i < ring; i++)
            {
                var angle = i * MathF.Tau / ring;
                int rx = (int)MathF.Floor(ix + MathF.Cos(angle) * reach), rz = (int)MathF.Floor(iz + MathF.Sin(angle) * reach);
                if (Height(rx, rz) < Level(rx, rz)) wet++;
            }
            // A pond on a steep slope fills only part of its bowl, so a small one can hug its island closely
            Assert.True(wet >= ring / 4, $"the island at ({x},{z}) has water on only {wet} of {ring} sides");
        }
        Assert.True(islands > 0, "the scan found no pond island");
    }

    private static int Height(int x, int z) => ColumnCache.Get(x >> 4, z >> 4).Heights[Index(x, z)];

    private static int Level(int x, int z) => ColumnCache.Get(x >> 4, z >> 4).WaterLevel[Index(x, z)];

    private static int Index(int x, int z) => ((x & 15) << 4) | (z & 15);
}

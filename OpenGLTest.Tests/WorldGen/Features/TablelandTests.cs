using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>The lowland tablelands (<see cref="TerrainShelves.TablelandMask"/>, <see cref="TerrainShelves.WithTablelands"/>):
/// the stair rule, the mask's exact zeros, treads on real terrain and the desert risers' strata.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class TablelandTests(ITestOutputHelper output)
{
    private const float Step = WorldGenerationConfig.TablelandStepHeight;
    private const float RiserStart = 1f - WorldGenerationConfig.TablelandRiserShare;

    // Tableland hearts on the default seed, found by a headless sweep of the mask: the workloads below
    private static readonly Vector2 ForestHeart = new(1188, -5052);
    private static readonly Vector2 DesertHeart = new(3620, -2876);

    [Fact]
    public void AFullMaskPutsEveryHeightOnATreadExceptAcrossItsRiser()
    {
        foreach (var rise in new[] { Step, 2.5f * Step, WorldGenerationConfig.TablelandRise })
        {
            var previous = float.MinValue;
            for (var height = 0f; height < 150f; height += 0.037f)
            {
                var stepped = TerrainShelves.WithTablelands(height, 1f, rise, out var riser);
                var scaled = (height + rise) / Step;
                var onRiser = scaled - MathF.Floor(scaled) > RiserStart;
                var onTread = stepped == MathF.Floor(stepped / Step) * Step;
                Assert.True(stepped >= height, $"a tread sank {height} to {stepped}");
                Assert.True(stepped >= previous, $"the stair inverted at {height}");
                Assert.Equal(onRiser, riser);
                // With a rise of at least a step a tread never sinks the land, so off the riser every
                // height lands exactly on a level and on it strictly between two
                if (!onRiser) Assert.True(onTread, $"{height} + {rise} gave {stepped}, off every tread");
                else Assert.True(stepped > MathF.Floor(scaled) * Step - rise, $"{height} + {rise} rose past its riser");
                previous = stepped;
            }
        }
    }

    [Fact]
    public void TheTerraceNeverLowersLandAndIsTheInputItselfAtAZeroMask()
    {
        foreach (var height in new[] { -0f, 0f, 1f, 12.345f, 63.9f, 127.5f })
        {
            var same = TerrainShelves.WithTablelands(height, 0f, 30f, out var riser);
            Assert.Equal(BitConverter.SingleToInt32Bits(height), BitConverter.SingleToInt32Bits(same));
            Assert.False(riser);
            for (var mask = 0.05f; mask <= 1f; mask += 0.05f)
            for (var rise = 0f; rise <= WorldGenerationConfig.TablelandRise; rise += 3.3f)
                Assert.True(TerrainShelves.WithTablelands(height, mask, rise, out _) >= height);
        }
    }

    [Fact]
    public void TheMaskIsZeroInTheSpawnClearingOverTheCoastInHighlandsAndOnLegacy()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            const float clear = WorldGenerationConfig.DynamicReliefSpawnClearStart;
            for (var x = -clear; x <= clear; x += 16f)
            for (var z = -clear; z <= clear; z += 16f)
            {
                if (x * x + z * z > clear * clear) continue;
                Assert.Equal(0f, TerrainShelves.TablelandMask(x, z, 0f, 0f, out var rise));
                Assert.Equal(0f, rise);
            }

            var inside = 0;
            foreach (var heart in new[] { ForestHeart, DesertHeart })
            for (var dx = -200f; dx <= 200f; dx += 25f)
            for (var dz = -200f; dz <= 200f; dz += 25f)
            {
                var x = heart.X + dx;
                var z = heart.Y + dz;
                if (TerrainShelves.TablelandMask(x, z, 0f, 0f, out _) <= 0f) continue;
                inside++;
                Assert.Equal(0f, TerrainShelves.TablelandMask(x, z, 0f, WorldGenerationConfig.OceanShoreWeight, out _));
                Assert.Equal(0f, TerrainShelves.TablelandMask(x, z, 1f, 0f, out _));
            }
            Assert.True(inside > 50, $"only {inside} samples fell inside the two tablelands");

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            Assert.Equal(0f, TerrainShelves.TablelandMask(ForestHeart.X, ForestHeart.Y, 0f, 0f, out _));
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    [Fact]
    public void TheMaskFadesInSmoothlyAndTheLandStaysAboveTheSea()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var masked = 0;
            foreach (var heart in new[] { ForestHeart, DesertHeart })
            foreach (var direction in new[] { Vector2.UnitX, Vector2.UnitY, -Vector2.UnitX, -Vector2.UnitY })
            {
                var last = Mask(heart, direction, 0f, out _);
                for (var t = 1f; t <= 700f; t += 1f)
                {
                    var mask = Mask(heart, direction, t, out var point);
                    // The region, coast, clearing and highland fades are smoothsteps of slow fields, so
                    // the mask takes at least about fifteen blocks to fade in (no cliff at the edge)
                    Assert.True(MathF.Abs(mask - last) < 0.1f, $"the mask jumped {last} -> {mask} at {point}");
                    last = mask;
                    if (mask <= 0f || (int)t % 7 != 0) continue;
                    masked++;
                    // A wetland in the mask's faint fringe pulls its land onto its sea-level marsh on purpose
                    var ocean = BiomeClassifier.FoldedOceanWeight(point.X, point.Y, out _, out _, out _);
                    if (BiomeClassifier.WetlandWeight(point.X, point.Y, ocean) > 0f) continue;
                    Assert.True(TerrainGenerator.LandHeight(point.X, point.Y, out _, out _, out _, out _)
                        > WorldGenerationConfig.SeaLevel, $"tableland land at {point} fell to the sea");
                }
            }
            Assert.True(masked > 100, $"only {masked} samples lay in a tableland");
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    [Fact]
    public void RealTablelandLandClustersOnTreads()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            foreach (var heart in new[] { ForestHeart, DesertHeart })
            {
                int full = 0, onTread = 0;
                for (var dx = -240f; dx <= 240f; dx += 6f)
                for (var dz = -240f; dz <= 240f; dz += 6f)
                {
                    var x = heart.X + dx;
                    var z = heart.Y + dz;
                    BiomeClassifier.BiomeWeights(x, z, out var ocean, out var desert);
                    if (TerrainShelves.TablelandMask(x, z, TerrainRelief.HighlandWeight(x, z), ocean, out _) < 1f) continue;
                    // A whole profile at full strength only: a forest-desert border lerps two staircases
                    // between their treads, and a sand sea's fringe fades the dune treads out
                    if (desert is > 0f and < 1f || desert >= 1f && TerrainErg.Weight(x, z, desert) > 0f) continue;
                    var height = TerrainGenerator.ReliefLandHeight(x, z);
                    full++;
                    if (MathF.Abs(height - MathF.Round(height / Step) * Step) < 1e-3f) onTread++;
                }

                var share = (float)onTread / full;
                output.WriteLine($"tableland at {heart}: {onTread}/{full} full-mask samples on a tread ({share:P1})");
                Assert.True(full > 100, $"only {full} full-mask samples around {heart}");
                // The risers take only their configured share of each step's climb
                Assert.True(share >= 1f - 2f * WorldGenerationConfig.TablelandRiserShare,
                    $"only {share:P1} of the tableland at {heart} sits on a tread");
            }
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    [Fact]
    public void ADesertRiserIsBareRockWearingTheStrata()
    {
        TestContent.EnsureLoaded();
        var previousSeed = WorldSeed.Value;
        var previousProfile = WorldSeed.Profile;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var z = (int)DesertHeart.Y;
            var checkedColumns = 0;
            for (var x = (int)DesertHeart.X - 200; x < (int)DesertHeart.X && checkedColumns < 3; x++)
            {
                var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
                var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
                if (column.DirtDepth[i] != 0 || column.Biomes[i] != Biome.Desert) continue;
                BiomeClassifier.BiomeWeights(x, z, out var ocean, out _);
                if (TerrainShelves.TablelandMask(x, z, TerrainRelief.HighlandWeight(x, z), ocean, out _) < 1f) continue;

                var height = column.Heights[i];
                var strata = 0;
                var rock = 0;
                for (var y = height - 1; y >= height - 8; y--)
                {
                    var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift,
                        z >> Chunk.SizeShift), generateBlockData: false);
                    ChunkTerrainFill.GenerateBlockData(chunk);
                    var block = chunk.Storage.Get(Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask));
                    if (block == TerrainGenerator.SandBlock) continue;
                    rock++;
                    if (block == TerrainStrata.BlockAt(x, y, z, Biome.Desert)) strata++;
                }
                output.WriteLine($"desert riser ({x}, {z}) at {height}: {strata}/{rock} rock cells on their strata band");
                Assert.True(rock >= 6 && strata >= rock - 2,
                    $"desert riser ({x}, {z}): {strata} of {rock} rock cells wear the strata");
                checkedColumns++;
            }
            Assert.True(checkedColumns > 0, "no bare desert riser in front of the desert tableland");
        }
        finally { WorldSeed.Apply(previousSeed, previousProfile); }
    }

    private static float Mask(Vector2 heart, Vector2 direction, float t, out Vector2 point)
    {
        point = heart + direction * t;
        BiomeClassifier.BiomeWeights(point.X, point.Y, out var ocean, out _);
        return TerrainShelves.TablelandMask(point.X, point.Y, TerrainRelief.HighlandWeight(point.X, point.Y), ocean, out _);
    }
}

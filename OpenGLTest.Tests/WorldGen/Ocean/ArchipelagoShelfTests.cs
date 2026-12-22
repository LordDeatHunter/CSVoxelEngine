using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Ocean;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Ocean;

/// <summary>
/// The archipelago shelf (<see cref="ArchipelagoShelf"/>): the exact identity outside every footprint and over
/// anything at or above the shelf top, a lift that never passes the top, a cull that never drops weight, a
/// shallow floor inside a chain on a Dynamic world and a rim that slopes back to the open ocean with no wall.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class ArchipelagoShelfTests
{
    private const int ScanHalfExtent = 16000;
    private const int ScanStride = 61;
    private static readonly float[] Floors = [-160f, -70f, -44f, -12f, -6.5f, -3f, 0f, 1f, 24f];

    private readonly ITestOutputHelper _output;

    public ArchipelagoShelfTests(ITestOutputHelper output)
    {
        TestContent.EnsureLoaded();
        _output = output;
    }

    private static int Bits(float v) => BitConverter.SingleToInt32Bits(v);

    /// <summary>The deepest floor the Dynamic ocean ramp can reach before the shelf.</summary>
    private static float DeepestFloor => WorldGenerationConfig.DynamicOceanFloorHeight
                                         - WorldGenerationConfig.DynamicTrenchDepth
                                         - WorldGenerationConfig.DynamicAbyssDepth;

    [Fact]
    public void OutsideEveryFootprintTheFloorKeepsItsBits()
    {
        var outside = 0;
        var inside = 0;
        for (var x = -ScanHalfExtent; x <= ScanHalfExtent; x += ScanStride)
        for (var z = -ScanHalfExtent; z <= ScanHalfExtent; z += ScanStride)
        {
            if (ArchipelagoShelf.Weight(x, z) > 0f)
            {
                inside++;
                continue;
            }

            outside++;
            foreach (var floor in Floors)
                Assert.True(Bits(ArchipelagoShelf.Lift(x, z, floor)) == Bits(floor),
                    $"({x}, {z}): weight 0 moved floor {floor}");
        }

        _output.WriteLine($"{outside} samples outside every shelf, {inside} inside");
        // Positive controls: both sides of the guard were exercised
        Assert.True(outside > 0 && inside > 0, "the scan never crossed a shelf footprint");
    }

    [Fact]
    public void TheShelfLiftsOnlyBelowItsTopAndNeverPastIt()
    {
        var lifted = 0;
        foreach (var (x, z) in ShelfSamples())
        {
            var top = ArchipelagoShelf.TopAt(x, z);
            var previous = float.NegativeInfinity;
            foreach (var floor in Floors)
            {
                var result = ArchipelagoShelf.Lift(x, z, floor);
                if (floor >= top)
                    Assert.True(Bits(result) == Bits(floor), $"({x}, {z}): floor {floor} at or above top {top} moved");
                else
                {
                    Assert.InRange(result, floor, top);
                    if (result > floor) lifted++;
                }

                // Monotone in the incoming floor up to float rounding: the shelf never reorders two floors
                Assert.True(result >= previous - 1e-4f, $"({x}, {z}): floor {floor} lifted to {result} below {previous}");
                previous = result;
            }
        }

        Assert.True(lifted > 0, "no floor was lifted");
    }

    [Fact]
    public void TheShelfTopIsWadeableWater()
    {
        foreach (var (x, z) in ShelfSamples())
        {
            var depth = WorldGenerationConfig.SeaLevel - ArchipelagoShelf.TopAt(x, z);
            // Always under water, never deeper than the shelf's deepest water
            Assert.InRange(depth, WorldGenerationConfig.ArchipelagoShelfMinDepth,
                WorldGenerationConfig.ArchipelagoShelfMaxDepth);
            Assert.True(depth > 0f);
        }
    }

    [Fact]
    public void TheFootprintCullNeverDropsWeight()
    {
        var reach = WorldGenerationConfig.ArchipelagoMaxHalfLength + WorldGenerationConfig.ArchipelagoShelfRimOutset;
        var cellBlocks = WorldGenerationConfig.ArchipelagoCellBlocks;
        var checkedPoints = 0;
        for (var x = -ScanHalfExtent; x <= ScanHalfExtent; x += ScanStride * 3)
        for (var z = -ScanHalfExtent; z <= ScanHalfExtent; z += ScanStride * 3)
        {
            // Every cell two cells past the reach, with no distance cull at all
            var minX = (int)MathF.Floor((x - reach) / cellBlocks) - 2;
            var maxX = (int)MathF.Floor((x + reach) / cellBlocks) + 2;
            var minZ = (int)MathF.Floor((z - reach) / cellBlocks) - 2;
            var maxZ = (int)MathF.Floor((z + reach) / cellBlocks) + 2;
            var best = 0f;
            for (var gx = minX; gx <= maxX; gx++)
            for (var gz = minZ; gz <= maxZ; gz++)
            {
                if (!TerrainIslands.TryGetFootprint(gx, gz, x, z, float.MaxValue, out var u, out var v,
                        out var halfLength, out var halfWidth))
                    continue;
                var w = 1f - MathUtils.SmoothStep(-WorldGenerationConfig.ArchipelagoShelfRimInset,
                    WorldGenerationConfig.ArchipelagoShelfRimOutset, ArchipelagoShelf.PastRim(u, v, halfLength,
                        halfWidth));
                best = MathF.Max(best, w);
            }

            Assert.Equal(best * TerrainRelief.SpawnClear(x, z), ArchipelagoShelf.Weight(x, z));
            if (best > 0f) checkedPoints++;
        }

        Assert.True(checkedPoints > 0, "no point near any footprint was checked");
    }

    [Fact]
    public void PastRimIsZeroOnTheRimAndGrowsAboutABlockPerBlockAcrossIt()
    {
        foreach (var (gx, gz) in ArchipelagoCells())
        {
            TerrainIslands.TryGetArchipelago(gx, gz, out _, out _, out var a, out var b, out _);
            for (var k = 0; k < 16; k++)
            {
                var phi = k * MathF.Tau / 16f;
                var (cu, cv) = (MathF.Cos(phi), MathF.Sin(phi));
                Assert.InRange(ArchipelagoShelf.PastRim(cu, cv, a, b), -0.01f, 0.01f);
                // One block out along the rim's normal (in block space) moves it by about one
                var nx = cu / a;
                var nz = cv / b;
                var n = MathF.Sqrt(nx * nx + nz * nz);
                var stepU = nx / n / a;
                var stepV = nz / n / b;
                var outward = ArchipelagoShelf.PastRim(cu + stepU, cv + stepV, a, b);
                Assert.InRange(outward, 0.9f, 1.1f);
            }
        }
    }

    [Fact]
    public void InsideAChainTheDynamicFloorIsShallow()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var core = 0;
            var minDepth = float.PositiveInfinity;
            var maxDepth = float.NegativeInfinity;
            foreach (var (gx, gz) in ArchipelagoCells())
            {
                TerrainIslands.TryGetArchipelago(gx, gz, out var cx, out var cz, out var a, out var b, out var dir);
                for (var i = -8; i <= 8; i++)
                for (var j = -4; j <= 4; j++)
                {
                    var along = i / 8f * (a - WorldGenerationConfig.ArchipelagoShelfRimInset);
                    var across = j / 4f * (b - WorldGenerationConfig.ArchipelagoShelfRimInset) * 0.5f;
                    var x = cx + along * dir.X - across * dir.Y;
                    var z = cz + along * dir.Y + across * dir.X;
                    if (ArchipelagoShelf.Weight(x, z) < 1f) continue;
                    var height = TerrainGenerator.LandHeight(x, z, out var biome, out _, out _, out _);
                    if (biome != Biome.Ocean) continue;
                    core++;
                    var depth = WorldGenerationConfig.SeaLevel - height;
                    minDepth = MathF.Min(minDepth, depth);
                    maxDepth = MathF.Max(maxDepth, depth);
                    Assert.True(depth <= WorldGenerationConfig.ArchipelagoShelfMaxDepth,
                        $"({x}, {z}) in the core of chain ({gx}, {gz}) is {depth} deep");

                    // The generated bed agrees: what Compute adds to the heightmap (a sea stack, the deep relief)
                    // never digs the shelf deeper. The bed is read before the ravine and canyon cuts, which keep
                    // their own rules on the shore band
                    var ix = (int)MathF.Floor(x);
                    var iz = (int)MathF.Floor(z);
                    var column = ColumnCache.Get(ix >> 4, iz >> 4);
                    var columnDepth = WorldGenerationConfig.SeaLevel - column.Bed[((ix & 15) << 4) | (iz & 15)];
                    Assert.True(columnDepth <= WorldGenerationConfig.ArchipelagoShelfMaxDepth + 1f,
                        $"column ({ix}, {iz}) in the core of chain ({gx}, {gz}) is {columnDepth} deep");
                }
            }

            _output.WriteLine($"{core} core ocean columns, depth {minDepth}..{maxDepth}");
            Assert.True(core > 0, "no chain core holds open water on the default seed");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void TheShelfSlopesBackToTheOpenOceanWithoutAWall()
    {
        // The steepest the shelf alone can tilt the deepest floor: its smoothstep's peak slope across the band
        // (PastRim changes by about a block per block) times the deepest lift, plus the top's own tilt
        var band = WorldGenerationConfig.ArchipelagoShelfRimInset + WorldGenerationConfig.ArchipelagoShelfRimOutset;
        var lift = WorldGenerationConfig.SeaLevel - WorldGenerationConfig.ArchipelagoShelfMinDepth - DeepestFloor;
        var bound = 1.5f / band * lift * 1.25f + 0.5f;
        var steepest = 0f;
        var walked = 0;
        foreach (var (gx, gz) in ArchipelagoCells())
        {
            TerrainIslands.TryGetArchipelago(gx, gz, out var cx, out var cz, out var a, out var b, out var dir);
            for (var k = 0; k < 8; k++)
            {
                var phi = k * MathF.Tau / 8f;
                var u = MathF.Cos(phi);
                var v = MathF.Sin(phi);
                // The rim point and the unit outward normal there, in world space
                var rimAlong = u * a;
                var rimAcross = v * b;
                var nAlong = u / a;
                var nAcross = v / b;
                var n = MathF.Sqrt(nAlong * nAlong + nAcross * nAcross);
                nAlong /= n;
                nAcross /= n;
                var previous = float.NaN;
                for (var s = -WorldGenerationConfig.ArchipelagoShelfRimInset - 32;
                     s <= WorldGenerationConfig.ArchipelagoShelfRimOutset + 32; s++)
                {
                    var along = rimAlong + nAlong * s;
                    var across = rimAcross + nAcross * s;
                    var x = cx + along * dir.X - across * dir.Y;
                    var z = cz + along * dir.Y + across * dir.X;
                    var h = ArchipelagoShelf.Lift(x, z, DeepestFloor);
                    if (!float.IsNaN(previous))
                    {
                        steepest = MathF.Max(steepest, MathF.Abs(h - previous));
                        walked++;
                    }

                    previous = h;
                }
            }
        }

        _output.WriteLine($"{walked} rim steps, steepest {steepest} (bound {bound})");
        Assert.True(walked > 0, "no rim was walked");
        Assert.True(steepest <= bound, $"the shelf tilts the deepest floor {steepest} per block, past {bound}");
    }

    [Fact]
    public void NoSeaStackStandsOnTheShelf()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var shallow = WorldGenerationConfig.SeaLevel - (int)WorldGenerationConfig.ArchipelagoShelfMinDepth;
            var onShelf = 0;
            var offShelf = 0;
            var shift = WorldFeatureConfig.SeaStackCellShift;
            for (var cellX = -150; cellX <= 150; cellX += 3)
            for (var cellZ = -150; cellZ <= 150; cellZ += 3)
            {
                if (!SeaStackGenerator.TryGetStack(cellX, cellZ, out var x, out var z, out var top)) continue;
                var raised = SeaStackGenerator.TopAt(x, z, shallow, Biome.Ocean);
                if (ArchipelagoShelf.Weight(x, z) > 0f)
                {
                    onShelf++;
                    Assert.True(raised == shallow, $"stack ({x}, {z}) rose to {raised} on the shelf");
                }
                else if (raised == top) offShelf++;
            }

            _output.WriteLine($"{onShelf} stack sites on a shelf, {offShelf} raised off it (cells of {1 << shift})");
            // Positive controls: both sides of the gate were seen
            Assert.True(onShelf > 0 && offShelf > 0, "the sweep never met both a shelf stack and an open one");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    /// <summary>Points of the scan grid that carry some shelf weight.</summary>
    private static IEnumerable<(float X, float Z)> ShelfSamples()
    {
        for (var x = -ScanHalfExtent; x <= ScanHalfExtent; x += ScanStride)
        for (var z = -ScanHalfExtent; z <= ScanHalfExtent; z += ScanStride)
            if (ArchipelagoShelf.Weight(x, z) > 0f)
                yield return (x, z);
    }

    /// <summary>Every archipelago cell that rolls a candidate over the scanned box outside the spawn clearing.</summary>
    private static IEnumerable<(int Gx, int Gz)> ArchipelagoCells()
    {
        var cellBlocks = WorldGenerationConfig.ArchipelagoCellBlocks;
        var min = (int)MathF.Floor(-ScanHalfExtent / (float)cellBlocks);
        var max = (int)MathF.Floor(ScanHalfExtent / (float)cellBlocks);
        for (var gx = min; gx <= max; gx++)
        for (var gz = min; gz <= max; gz++)
            if (TerrainIslands.TryGetArchipelago(gx, gz, out var cx, out var cz, out _, out _, out _)
                && TerrainRelief.SpawnClear(cx, cz) >= 1f)
                yield return (gx, gz);
    }
}

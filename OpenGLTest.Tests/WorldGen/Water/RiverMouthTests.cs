using System;
using System.Collections.Generic;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Water;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Water;

/// <summary>
/// Rivers meet the sea (<see cref="RiverMouth"/>): a river still running where the ocean biome begins reaches the sea's own
/// water through the beach, at one level and with no solid ground across it, on any seed; beaches stand everywhere else,
/// and an inland river and a Legacy world keep theirs untouched.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class RiverMouthTests : IDisposable
{
    private const int ScanReach = 2600;
    private const int ScanStride = 14;

    // How far apart two judged mouths lie, and how far from the coast line a mouth may take to reach the sea
    private const int MouthSpacing = 220;
    private const int MouthReach = 160;
    private const int MouthsPerSeed = 6;

    private static readonly (int X, int Z)[] Neighbors = [(1, 0), (-1, 0), (0, 1), (0, -1)];

    private readonly ITestOutputHelper _output;

    public RiverMouthTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    [Theory]
    [InlineData(639535579)]
    [InlineData(1337)]
    [InlineData(42)]
    [InlineData(7)]
    public void ARiverAtTheCoastRunsIntoTheSea(int seed)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
        var mouths = Mouths();
        _output.WriteLine($"seed {seed}: {mouths.Count} mouths: {string.Join(", ", mouths)}");
        Assert.True(mouths.Count > 0, $"no river reaches the coast near the spawn of seed {seed}");

        foreach (var (x, z) in mouths)
        {
            var path = PathToSea(x, z);
            Assert.True(path is not null, $"seed {seed}: the river at ({x},{z}) is cut off from the sea");
            // The point query every GL-free reader asks agrees with the generated column all the way out
            foreach (var (px, pz) in path!)
                Assert.Equal(WorldGenerationConfig.SeaLevel, WaterBodies.WaterLevelAt(px, pz));
        }

        // And in the finished cells of one of them, after every later stage: nothing solid at the sea level but ice
        var cells = new GeneratedCells();
        foreach (var (px, pz) in PathToSea(mouths[0].X, mouths[0].Z)!)
        {
            var id = cells.Cell(px, WorldGenerationConfig.SeaLevel, pz).Id;
            Assert.True(!cells.IsSolid(px, WorldGenerationConfig.SeaLevel, pz) || id == TerrainGenerator.IceBlock,
                $"seed {seed}: block {id} dams the river mouth at ({px},{pz})");
        }
    }

    [Theory]
    [InlineData(639535579)]
    [InlineData(1337)]
    public void BeachesStandWhereNoRiverRuns(int seed)
    {
        WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
        int beach = 0, mouth = 0;
        for (var x = -ScanReach; x <= ScanReach; x += 2 * ScanStride)
        for (var z = -ScanReach; z <= ScanReach; z += 2 * ScanStride)
        {
            // The strip just past the coast line, where a shore stands dry
            var ocean = Ocean(x, z);
            if (ocean < WorldGenerationConfig.OceanShoreWeight || ocean > CoastConfig.CliffEdgeWeight) continue;
            if (WaterBodies.InRiverMouth(x, z)) mouth++;
            else if (Height(x, z) >= WorldGenerationConfig.SeaLevel) beach++;
        }

        _output.WriteLine($"seed {seed}: {beach} beach columns, {mouth} in river mouths");
        Assert.True(mouth > 0, "the scan met no river mouth");
        Assert.True(beach > mouth, $"river mouths took the coast: {beach} beach columns against {mouth}");
    }

    [Fact]
    public void ARaisedRiverIsDownAtTheSeaLevelBeforeTheCoastLine()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        int coast = 0, raised = 0;
        for (var x = -6000; x <= 6000; x += 53)
        for (var z = -6000; z <= 6000; z += 53)
        {
            var ocean = Ocean(x, z);
            if (ocean >= WorldGenerationConfig.OceanShoreWeight || ocean <= 0f)
            {
                if (ocean <= 0f && HighRivers.LevelAt(x, z) > WorldGenerationConfig.SeaLevel) raised++;
                continue;
            }
            if (ocean < HighWaterConfig.RiverCoastEnd) continue;
            coast++;
            Assert.Equal(WorldGenerationConfig.SeaLevel, HighRivers.LevelAt(x, z));
        }
        Assert.True(coast > 0 && raised > 0, $"sampled {coast} coast points and {raised} raised ones");
    }

    [Fact]
    public void ARiverGathersTowardTheCoastLineAndIsItselfInland()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        const float river = 0.2f;
        for (var w = 0f; w <= BigWaterConfig.MouthStart; w += 0.02f)
        {
            Assert.Equal(river, RiverMouth.Strength(river, w));
            Assert.Equal(1f, RiverMouth.WidthScale(w));
            Assert.Equal(0f, RiverMouth.MaskOpening(w));
        }

        // So a channel that is wet at the coast line cannot close again on its way through the beach
        for (var w = BigWaterConfig.MouthStart; w + 0.01f <= BigWaterConfig.MouthSeaStart; w += 0.01f)
        {
            Assert.True(RiverMouth.Strength(river, w + 0.01f) >= RiverMouth.Strength(river, w));
            Assert.True(RiverMouth.WidthScale(w + 0.01f) >= RiverMouth.WidthScale(w));
            Assert.True(RiverMouth.MaskOpening(w + 0.01f) >= RiverMouth.MaskOpening(w));
        }
        Assert.True(RiverMouth.Strength(river, WorldGenerationConfig.OceanShoreWeight) > river);
        Assert.Equal(0f, RiverMouth.Strength(0f, WorldGenerationConfig.OceanShoreWeight));
    }

    [Fact]
    public void ALegacyWorldKeepsItsCoasts()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        for (var w = 0f; w <= 1f; w += 0.05f)
        {
            Assert.Equal(0.4f, RiverMouth.Strength(0.4f, w));
            Assert.Equal(1f, RiverMouth.WidthScale(w));
            Assert.Equal(0f, RiverMouth.MaskOpening(w));
            Assert.Equal(60f, RiverMouth.ClimbHeight(60f, w));
        }
        for (var x = -ScanReach; x <= ScanReach; x += 97)
        for (var z = -ScanReach; z <= ScanReach; z += 97)
        {
            Assert.False(WaterBodies.InRiverMouth(x, z));
            Assert.Equal(0f, WaterBodies.SeaChannel(x, z, Ocean(x, z)));
        }
    }

    /// <summary>River columns standing at the coast line, one per mouth: wet water (never lava) on land beside a column of
    /// the ocean biome, in the river's inland channel at half strength or more, so the river really arrives there.</summary>
    private static List<(int X, int Z)> Mouths()
    {
        var mouths = new List<(int X, int Z)>();
        for (var x = -ScanReach; x <= ScanReach && mouths.Count < MouthsPerSeed; x += ScanStride)
        for (var z = -ScanReach; z <= ScanReach && mouths.Count < MouthsPerSeed; z += ScanStride)
        {
            if (WaterBodies.RiverWeight(x, z) <= 0f) continue;
            var ocean = Ocean(x, z);
            if (ocean < BigWaterConfig.MouthStart || ocean > CoastConfig.CliffEdgeWeight) continue;
            if (IsNearAny(mouths, x, z) || !TryMouthNear(x, z, out var mouth) || IsNearAny(mouths, mouth.X, mouth.Z)) continue;
            mouths.Add(mouth);
        }
        return mouths;
    }

    private static bool IsNearAny(List<(int X, int Z)> mouths, int x, int z)
    {
        foreach (var (mx, mz) in mouths)
            if (Math.Abs(mx - x) < MouthSpacing && Math.Abs(mz - z) < MouthSpacing) return true;
        return false;
    }

    private static bool TryMouthNear(int x0, int z0, out (int X, int Z) mouth)
    {
        for (var x = x0 - ScanStride; x <= x0 + ScanStride; x++)
        for (var z = z0 - ScanStride; z <= z0 + ScanStride; z++)
        {
            if (WaterBodies.RiverWeight(x, z) < 0.5f || !IsBesideTheSea(x, z)) continue;
            if (!IsWaterAtSeaLevel(x, z)) continue;
            mouth = (x, z);
            return true;
        }
        mouth = default;
        return false;
    }

    private static bool IsBesideTheSea(int x, int z)
    {
        if (Ocean(x, z) >= WorldGenerationConfig.OceanShoreWeight) return false;
        foreach (var (dx, dz) in Neighbors)
            if (Ocean(x + dx, z + dz) >= WorldGenerationConfig.OceanShoreWeight) return true;
        return false;
    }

    /// <summary>The shortest way over water columns from (x, z) to the sea's own water, a wet ocean column no river channel
    /// reaches, or null when none lies within <see cref="MouthReach"/>.</summary>
    private static List<(int X, int Z)>? PathToSea(int x, int z)
    {
        var from = new Dictionary<(int X, int Z), (int X, int Z)> { [(x, z)] = (x, z) };
        var open = new Queue<(int X, int Z)>();
        open.Enqueue((x, z));
        while (open.TryDequeue(out var at))
        {
            if (Ocean(at.X, at.Z) >= WorldGenerationConfig.OceanShoreWeight && !WaterBodies.InRiverMouth(at.X, at.Z))
                return PathBack(from, at);
            foreach (var (dx, dz) in Neighbors)
            {
                var next = (X: at.X + dx, Z: at.Z + dz);
                if (Math.Abs(next.X - x) > MouthReach || Math.Abs(next.Z - z) > MouthReach) continue;
                if (from.ContainsKey(next) || !IsWaterAtSeaLevel(next.X, next.Z)) continue;
                from[next] = at;
                open.Enqueue(next);
            }
        }
        return null;
    }

    private static List<(int X, int Z)> PathBack(Dictionary<(int X, int Z), (int X, int Z)> from, (int X, int Z) at)
    {
        var path = new List<(int X, int Z)> { at };
        while (from[at] != at)
        {
            at = from[at];
            path.Add(at);
        }
        return path;
    }

    private static bool IsWaterAtSeaLevel(int x, int z)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = Index(x, z);
        return column.WaterLevel[i] == WorldGenerationConfig.SeaLevel && !column.LavaPool[i]
               && column.Heights[i] < WorldGenerationConfig.SeaLevel;
    }

    private static int Height(int x, int z) =>
        ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Heights[Index(x, z)];

    private static int Index(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    private static float Ocean(int x, int z) => BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
}

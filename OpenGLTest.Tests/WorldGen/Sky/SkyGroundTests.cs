using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Ground;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>
/// The sky's own ground: in a Dynamic world every island column, in both great sky biomes and across the band where the
/// frost weight eases, is sky grass (or its sparkle) over a little skysoil over skystone, and bare rock where the land falls
/// away beside it; a Legacy world never builds an island of them; and a landmass's frost flora thins out across the band
/// instead of starting at a line.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyGroundTests : IDisposable
{
    private readonly ushort _skyGrass;
    private readonly ushort _skysoil;
    private readonly ushort _skystone;

    public SkyGroundTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        _skyGrass = ContentRegistry.RequireBlock("sky_grass").Id;
        _skysoil = ContentRegistry.RequireBlock("skysoil").Id;
        _skystone = ContentRegistry.RequireBlock("skystone").Id;
    }

    public void Dispose()
    {
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    /// <summary>Which side of the sky's blend a sampled column lies on.</summary>
    private enum Side
    {
        Meadow,
        Band,
        Frost,
    }

    private static Side SideOf(float x, float z) => SkyBiomeField.FrostWeight(x, z) switch
    {
        0f => Side.Meadow,
        1f => Side.Frost,
        _ => Side.Band,
    };

    /// <summary>
    /// Chunk columns whose center column holds an island, <paramref name="perSide"/> on each side of the blend (deep
    /// meadow, the band, deep frost), from a ring scan around the origin.
    /// </summary>
    private static List<(int ChunkX, int ChunkZ, Side Side)> IslandChunkColumns(int perSide)
    {
        var found = new List<(int, int, Side)>();
        var counts = new int[3];
        for (var ring = 0; ring < 400 && counts.Min() < perSide; ring += 2)
        for (var cx = -ring; cx <= ring; cx += 2)
        for (var cz = -ring; cz <= ring; cz += 2)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            var x = (cx << Chunk.SizeShift) + 8;
            var z = (cz << Chunk.SizeShift) + 8;
            var side = SideOf(x, z);
            if (counts[(int)side] >= perSide || !SkyIslandGenerator.TryGetColumn(x, z, out _, out _)) continue;
            counts[(int)side]++;
            found.Add((cx, cz, side));
        }

        Assert.True(counts.Min() >= perSide, $"found {string.Join("/", counts)} island chunk columns per side");
        return found;
    }

    /// <summary>
    /// Chunk columns whose center column lies on a landmass where the sky frost weight eases, <paramref name="perHalf"/>
    /// on each half of the band.
    /// </summary>
    private static List<(int ChunkX, int ChunkZ)> LandmassChunkColumnsInTheBand(int perHalf)
    {
        var found = new List<(int, int)>();
        int meadowHalf = 0, frostHalf = 0;
        for (var ring = 0; ring < 600 && (meadowHalf < perHalf || frostHalf < perHalf); ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            var x = (cx << Chunk.SizeShift) + 8;
            var z = (cz << Chunk.SizeShift) + 8;
            var weight = SkyBiomeField.FrostWeight(x, z);
            if (weight is <= 0f or >= 1f) continue;
            var frosty = weight >= 0.5f;
            if ((frosty ? frostHalf : meadowHalf) >= perHalf) continue;
            if (!SkyIslandGenerator.TryGetColumn(x, z, out var island, out _, out _) || !island.IsLandmass) continue;
            found.Add((cx, cz));
            if (frosty) frostHalf++;
            else meadowHalf++;
        }

        Assert.True(meadowHalf == perHalf && frostHalf == perHalf,
            $"found {meadowHalf} and {frostHalf} landmass chunk columns on the two halves of the band");
        return found;
    }

    /// <summary>Every island column of the chunk column with the cells of each island over it, top down.</summary>
    private static IEnumerable<(int X, int Z, int[] Cells)> IslandColumns(int chunkX, int chunkZ)
    {
        Span<(int Bottom, int Top)> spans = stackalloc (int, int)[SkyIslandGenerator.MaxSpans];
        var columns = new List<(int, int, int[])>();
        for (var lx = 0; lx < Chunk.Size; lx++)
        for (var lz = 0; lz < Chunk.Size; lz++)
        {
            var x = (chunkX << Chunk.SizeShift) + lx;
            var z = (chunkZ << Chunk.SizeShift) + lz;
            var count = SkyIslandGenerator.CollectSpans(x, z, spans);
            for (var k = 0; k < count; k++)
            {
                var (bottom, top) = spans[k];
                var cells = new int[top - bottom + 1];
                for (var y = top; y >= bottom; y--)
                    cells[top - y] = SkyIslandGenerator.BlockAt(x, y, z);
                columns.Add((x, z, cells));
            }
        }

        return columns;
    }

    [Fact]
    public void TurfOverThinSoilOverSkystoneAndBareRockWhereTheFlankWouldShowTheSoil()
    {
        int sparkles = 0, turf = 0, steep = 0;
        var seen = new HashSet<Side>();
        foreach (var (chunkX, chunkZ, side) in IslandChunkColumns(4))
        for (var x = chunkX << Chunk.SizeShift; x < (chunkX + 1) << Chunk.SizeShift; x++)
        for (var z = chunkZ << Chunk.SizeShift; z < (chunkZ + 1) << Chunk.SizeShift; z++)
        {
            if (!SkyIslandGenerator.TryGetColumn(x, z, out var island, out var bottom, out var top)) continue;
            if (SkyBiomes.OfColumn(island, x, z) == SkyBiome.BalancingStones) continue;
            seen.Add(side);
            var surface = SkyIslandGenerator.BlockAt(x, top, z);
            if (surface == _skyGrass) turf++;
            else if (surface == SkyBiomes.Palette(SkyBiome.FrostHighland).Sparkle) sparkles++;
            else Assert.True(surface == _skystone || surface == _skysoil, $"({x}, {top}, {z}) is {BlockType.ById[surface]!.Name}");

            var y = top - 1;
            while (y >= bottom && SkyIslandGenerator.BlockAt(x, y, z) == _skysoil) y--;
            Assert.True(top - 1 - y <= SkyGroundConfig.SoilDepth, $"{top - 1 - y} blocks of soil under ({x}, {z})");
            if (SkySlope.Of(island, x, z, top).Drop >= SkyGroundConfig.RockDrop)
            {
                steep++;
                Assert.Equal(top - 1, y);
            }

            for (; y >= bottom; y--) Assert.Equal(_skystone, SkyIslandGenerator.BlockAt(x, y, z));
        }

        Assert.Equal(3, seen.Count);
        Assert.True(turf > 0 && steep > 0, $"{turf} columns of turf, {steep} steep ones");
        Assert.True(sparkles > 0, "no crystal outcrop on any frosty island");
    }

    [Fact]
    public void ALegacyWorldNeverBuildsAnIslandOfTheSkyGround()
    {
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        var cells = 0;
        foreach (var (chunkX, chunkZ, _) in IslandChunkColumns(2))
        foreach (var (x, z, column) in IslandColumns(chunkX, chunkZ))
        {
            cells += column.Length;
            Assert.DoesNotContain(column, id => id == _skyGrass || id == _skysoil || id == _skystone);
        }

        Assert.True(cells > 0);
    }

    [Fact]
    public void ALandmassThinsItsFrostFloraOutAcrossTheBlendInsteadOfStartingAtALine()
    {
        int lowFrost = 0, low = 0, highFrost = 0, high = 0;
        foreach (var (chunkX, chunkZ) in LandmassChunkColumnsInTheBand(6))
        for (var lx = 0; lx < Chunk.Size; lx++)
        for (var lz = 0; lz < Chunk.Size; lz++)
        {
            var x = (chunkX << Chunk.SizeShift) + lx;
            var z = (chunkZ << Chunk.SizeShift) + lz;
            if (!SkyIslandGenerator.TryGetColumn(x, z, out var island, out _, out _) || !island.IsLandmass) continue;
            if (SkyBiomes.OfColumn(island, x, z) == SkyBiome.BalancingStones) continue;
            var weight = SkyBiomeField.FrostWeight(x, z);
            var frost = SkyBiomes.OfColumn(island, x, z) == SkyBiome.FrostHighland;
            // Deep on either side the column is its side's biome outright
            if (weight == 0f) Assert.False(frost, $"({x}, {z}) is frost highland deep in the meadow");
            if (weight == 1f) Assert.True(frost, $"({x}, {z}) is meadow deep in the frost highland");
            if (weight is > 0f and < 0.5f)
            {
                low++;
                if (frost) lowFrost++;
            }
            else if (weight is >= 0.5f and < 1f)
            {
                high++;
                if (frost) highFrost++;
            }
        }

        Assert.True(low > 20 && high > 20, $"only {low} and {high} landmass columns in the two halves of the band");
        // Both biomes mix on each half of the band, and the frosty half holds more frost
        Assert.InRange(lowFrost, 1, low - 1);
        Assert.InRange(highFrost, 1, high - 1);
        Assert.True(highFrost / (float)high > lowFrost / (float)low,
            $"frost share {highFrost}/{high} on the frosty half, {lowFrost}/{low} on the meadow half");
    }
}

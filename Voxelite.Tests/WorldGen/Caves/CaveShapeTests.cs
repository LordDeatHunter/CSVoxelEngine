using System;
using System.Linq;
using System.Threading.Tasks;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Caves;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Caves;

/// <summary>The cave biome shape (CB-2).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CaveShapeTests
{
    // Synthetic all-stone chunks deep in the sub-band, around two chunk columns
    private static readonly (int Cx, int Cy, int Cz)[] DeepChunks =
    {
        (0, -15, 0), (-1, -15, 0), (3, -16, -2), (-5, -16, 4), (7, -14, 7), (-9, -15, -6),
    };

    public CaveShapeTests() => TestContent.EnsureLoaded();

    private static ushort[] Carved(int cx, int cy, int cz, CaveBiomeMap? map)
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var blocks = new ushort[Chunk.BlockCount];
        Array.Fill(blocks, stone);
        NoiseCaves.Carve(blocks, ColumnCache.Get(cx, cz), cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size, map);
        return blocks;
    }

    private static CaveBiomeMap MapOf(Func<int, CaveBiome> biomeOf)
    {
        var map = new CaveBiomeMap();
        for (var i = 0; i < map.Cells.Length; i++) map.Cells[i] = (byte)biomeOf(i);
        map.Recount();
        return map;
    }

    [Fact]
    public void DesertPocketOwnershipSurvivesNegativeChunkSeamsQueryOrderAndReseeding()
    {
        var positions = (from x in Enumerable.Range(-8, 16)
                         from z in Enumerable.Range(-8, 16)
                         select (X: x * Chunk.Size, Y: -128, Z: z * Chunk.Size)).ToArray();
        bool[] Sample((int X, int Y, int Z) p) =>
            (from x in Enumerable.Range(0, Chunk.Size)
             from y in Enumerable.Range(0, Chunk.Size)
             from z in Enumerable.Range(0, Chunk.Size)
             select DesertCaves.InPocket(p.X + x, p.Y + y, p.Z + z, 340, 1f)).ToArray();
        var baseline = positions.Select(Sample).ToArray();
        Assert.Contains(baseline, cells => cells.Any(open => open));
        Parallel.For(0, positions.Length, i => Assert.Equal(baseline[i], Sample(positions[i])));
        foreach (var i in Enumerable.Range(0, positions.Length).Reverse()) Assert.Equal(baseline[i], Sample(positions[i]));
        try
        {
            WorldSeed.Apply(WorldSeed.Default + 7919);
            Assert.Contains(Enumerable.Range(0, positions.Length), i => !baseline[i].SequenceEqual(Sample(positions[i])));
        }
        finally { WorldSeed.Apply(WorldSeed.Default); }
        foreach (var i in Enumerable.Range(0, positions.Length)) Assert.Equal(baseline[i], Sample(positions[i]));

        // Whole ownership planes, including both sides of zero and negative cells, remain rock.
        var wall = WorldGenerationConfig.DesertPocketWallBlocks;
        var cell = WorldGenerationConfig.DesertPocketCellBlocks;
        for (var boundary = -cell; boundary <= cell; boundary += cell)
        for (var offset = -wall; offset < wall; offset++)
        for (var x = -cell; x < cell; x += 3)
        for (var y = -128; y < -64; y += 3)
        {
            Assert.False(DesertCaves.InPocket(boundary + offset, y, x, 340, 1));
            Assert.False(DesertCaves.InPocket(x, y, boundary + offset, 340, 1));
        }
        // Every open pocket cell is actually carved through the bulk path in adjacent chunks.
        var map = MapOf(_ => CaveBiome.DesertEcho);
        foreach (var p in positions)
        {
            var blocks = Enumerable.Repeat(TerrainGenerator.RockBlock, Chunk.BlockCount).ToArray();
            var heights = Enumerable.Repeat(p.Y + 340, Chunk.Size * Chunk.Size).ToArray();
            var column = new ColumnData(heights, new byte[heights.Length], new float[heights.Length], new float[heights.Length]);
            NoiseCaves.Carve(blocks, column, p.X, p.Y, p.Z, map);
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                if (DesertCaves.InPocket(p.X + x, p.Y + y, p.Z + z, heights[0] - p.Y - y, 1))
                    Assert.Equal(BlockType.Air, blocks[Chunk.Idx(x, y, z)]);
        }
    }

    [Fact]
    public void TheShapedCarveIsAPureFunctionOfTheSeed()
    {
        var map = MapOf(i => (CaveBiome)(i % 6));
        var first = DeepChunks.Select(c => Carved(c.Cx, c.Cy, c.Cz, map)).ToList();
        Assert.True(DeepChunks.Select(c => Carved(c.Cx, c.Cy, c.Cz, map)).Zip(first).All(p => p.First.SequenceEqual(p.Second)),
            "carving twice gave different caves");
        try
        {
            WorldSeed.Apply(WorldSeed.Default + 7919);
            Assert.False(DeepChunks.Select(c => Carved(c.Cx, c.Cy, c.Cz, map)).Zip(first).All(p => p.First.SequenceEqual(p.Second)),
                "another seed carved exactly the same caves");
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }

        Assert.True(DeepChunks.Select(c => Carved(c.Cx, c.Cy, c.Cz, map)).Zip(first).All(p => p.First.SequenceEqual(p.Second)),
            "the same seed carved different caves after a reseed");
    }

    [Fact]
    public void AWidenedWormStaysInsideTheCellsAChunkChecks()
    {
        var maxFactor = Enum.GetValues<CaveBiome>().Max(CaveShape.WormRadiusFactor);
        const float cell = WorldGenerationConfig.CarverCellBlocks;
        Assert.True(WorldGenerationConfig.WormExcursionCap + cell + WorldGenerationConfig.WormMaxRadius * maxFactor + 1f
                    <= (WorldGenerationConfig.WormReachCells + 1) * cell,
            "a widened worm node can reach past the cells a chunk checks");
        Assert.True(WorldGenerationConfig.WormRoomRadius * maxFactor + 1f <= WorldGenerationConfig.WormReachCells * cell,
            "a widened opening chamber can reach past the cells a chunk checks");
    }

    [Fact]
    public void WormsCarveTheSameAfterTheirCacheIsDropped()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        foreach (var (cx, cy, cz) in new[] { (0, -2, 0), (2, -14, -3), (-4, -16, 5), (6, -4, 1) })
        {
            var column = ColumnCache.Get(cx, cz);
            var first = new ushort[Chunk.BlockCount];
            Array.Fill(first, stone);
            WormCarver.Carve(first, column, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size);

            WormCarver.ResetCellCache();
            var second = new ushort[Chunk.BlockCount];
            Array.Fill(second, stone);
            WormCarver.Carve(second, column, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size);
            Assert.True(first.AsSpan().SequenceEqual(second), $"the worms carved chunk ({cx}, {cy}, {cz}) differently");
        }
    }
}

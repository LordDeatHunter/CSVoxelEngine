using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.WorldGen;

// Shares a collection with TreeWorldgenTests so its shape-cache reset never lands between
// TrunkShapeIsCachedAcrossChunks' two adjacent ShapeOf calls - that assertion compares the shapes
// by reference. See WorldgenShapeCacheCollection.
[Collection("Worldgen shape cache")]
public sealed class WorldgenTests
{
    public WorldgenTests() => TestContent.EnsureLoaded();

    private static int SurfaceChunkY()
    {
        var heights = ColumnCache.GetHeights(0, 0);
        var max = 0;
        foreach (var h in heights)
            if (h > max) max = h;
        return max >> Chunk.SizeShift;
    }

    [Fact]
    public void SameChunkGeneratesIdenticalBlocks()
    {
        var pos = new Vector3(0, SurfaceChunkY(), 0);
        var a = new Chunk(null!, pos, generateBlockData: true);
        var b = new Chunk(null!, pos, generateBlockData: true);

        Assert.Equal(a.SurfaceMinY, b.SurfaceMinY);
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
            Assert.Equal(a.GetLocalBlock(x, y, z), b.GetLocalBlock(x, y, z));
    }

    /// <summary>
    /// First ocean chunk column whose whole 16x16 footprint ends below sea level, so the chunk at
    /// chunk-Y 0 is kept alive by <c>needsWater</c> yet is entirely above its own terrain —
    /// exactly the case C10's carve guard skips (MaxHeight &lt; lowerBoundY == 0). It must be
    /// ocean: a forest basin below the waterline is now dry, so only ocean is guaranteed wet
    /// (see TerrainGenerator.IsWaterColumn).
    /// </summary>
    private static (int cx, int cz) FindSubmergedChunkColumn()
    {
        // Gate on the cheap biome test first: GetColumnData is a full column of noise.
        for (var cx = -160; cx <= 160; cx++)
        for (var cz = -160; cz <= 160; cz++)
        {
            if (TerrainGenerator.BiomeAt(cx * Chunk.Size + 8, cz * Chunk.Size + 8) != Biome.Ocean)
                continue;
            if (ColumnCache.Get(cx, cz).MaxHeight < WorldGenerationConfig.SeaLevel)
                return (cx, cz);
        }

        Assert.Fail("no fully submerged ocean chunk column within 160 chunks");
        return (0, 0);
    }

    [Fact]
    public void CarversWriteNothingBelowTheColumnTop()
    {
        // The premise C10's guard rests on: over a chunk whose columns all end below its
        // floor, both carvers are pure no-ops. The probe starts all-solid so NoiseCaves'
        // `blocks[idx] == BlockType.Air` continue cannot mask a write.
        var (cx, cz) = FindSubmergedChunkColumn();
        var column = ColumnCache.Get(cx, cz);
        var probe = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
        Array.Fill(probe, TerrainGenerator.RockBlock);

        NoiseCaves.Carve(probe, column, cx * Chunk.Size, 0, cz * Chunk.Size);
        WormCarver.Carve(probe, column, cx * Chunk.Size, 0, cz * Chunk.Size);

        Assert.DoesNotContain(BlockType.Air, probe);
    }

    [Fact]
    public void SubmergedSeaChunkGeneratesIdenticalBlocks()
    {
        // Same shape as SameChunkGeneratesIdenticalBlocks, but on the chunk C10's guard
        // actually fires on: fully submerged, so the carvers are skipped and only the
        // needsWater body runs.
        var (cx, cz) = FindSubmergedChunkColumn();
        Assert.True(ColumnCache.Get(cx, cz).MaxHeight < WorldGenerationConfig.SeaLevel);

        var pos = new Vector3(cx, 0, cz);
        var a = new Chunk(null!, pos, generateBlockData: true);
        var b = new Chunk(null!, pos, generateBlockData: true);

        Assert.Equal(a.SurfaceMinY, b.SurfaceMinY);
        for (var x = 0; x < Chunk.Size; x++)
        for (var y = 0; y < Chunk.Size; y++)
        for (var z = 0; z < Chunk.Size; z++)
            Assert.Equal(a.GetLocalBlock(x, y, z), b.GetLocalBlock(x, y, z));

        // A cold sea's top cell freezes, so the flooded layer may hold its ice instead of water
        var water = ContentRegistry.RequireBlock("water").Id;
        var ice = ContentRegistry.RequireBlock("ice").Id;
        var flooded = false;
        for (var x = 0; x < Chunk.Size && !flooded; x++)
        for (var y = 0; y < Chunk.Size && !flooded; y++)
        for (var z = 0; z < Chunk.Size && !flooded; z++)
            flooded = a.GetLocalBlock(x, y, z) == water || a.GetLocalBlock(x, y, z) == ice;
        Assert.True(flooded, $"submerged chunk ({cx},0,{cz}) holds neither water nor its ice");
    }
}

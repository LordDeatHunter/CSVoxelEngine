using System;
using System.Numerics;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The solid cloud patches (L-11).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class CloudPatchTests
{
    public CloudPatchTests() => TestContent.EnsureLoaded();

    private static int SlabChunkY => WorldGenerationConfig.CloudSlabBottomY >> Chunk.SizeShift;

    /// <summary>The chunk column nearest the origin whose center column holds cloud.</summary>
    private static (int Cx, int Cz) CloudyChunkColumn()
    {
        for (var ring = 0; ring < 64; ring++)
        for (var cx = -ring; cx <= ring; cx++)
        for (var cz = -ring; cz <= ring; cz++)
        {
            if (Math.Max(Math.Abs(cx), Math.Abs(cz)) != ring) continue;
            if (CloudPatchGenerator.TryGetColumn(cx * Chunk.Size + 8, cz * Chunk.Size + 8, out _, out _))
                return (cx, cz);
        }

        throw new InvalidOperationException("no cloud within 64 chunk columns of the origin");
    }

    private static Chunk Generate(int cx, int cy, int cz)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    [Fact]
    public void GeneratedSkyChunksEqualThePointQueryAcrossSeams()
    {
        var (cx, cz) = CloudyChunkColumn();
        var sawCloud = false;
        for (var dcx = 0; dcx <= 1; dcx++)
        for (var dcz = 0; dcz <= 1; dcz++)
        for (var cy = SlabChunkY - 1; cy <= SlabChunkY + 1; cy++)
        {
            var chunk = Generate(cx + dcx, cy, cz + dcz);
            Assert.True(chunk.IsBlockDataReady);
            var clouds = 0;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var wx = (cx + dcx) * Chunk.Size + x;
                var wy = cy * Chunk.Size + y;
                var wz = (cz + dcz) * Chunk.Size + z;
                var block = chunk.GetLocalBlock(x, y, z);
                // The sky up here is empty but for the cloud
                Assert.Equal(CloudPatchGenerator.IsCloud(wx, wy, wz) ? CloudPatchGenerator.CloudBlock : BlockType.Air, block);
                if (block != BlockType.Air) clouds++;
            }

            // A chunk holding cloud counts it, so it meshes like any other non-empty chunk
            Assert.Equal(clouds, chunk.SolidCount);
            sawCloud |= clouds > 0;
        }

        Assert.True(sawCloud, "the cloudy column's chunks held no cloud");
    }
}

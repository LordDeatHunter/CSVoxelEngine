using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Sky;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The chunky cloud batches between the sky islands (<see cref="SkyCloudBatches"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyCloudBatchTests
{
    public SkyCloudBatchTests() => TestContent.EnsureLoaded();

    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7];

    private const int Cells = 10;

    private static void ForEachSeed(Action body)
    {
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                body();
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    // Every batch of the cells within Cells of the origin, with its cell and slot
    private static List<(int X, int Z, int Slot, PuffCloud Batch)> Batches()
    {
        var found = new List<(int, int, int, PuffCloud)>();
        for (var x = -Cells; x <= Cells; x++)
        for (var z = -Cells; z <= Cells; z++)
        for (var slot = 0; slot < SkyCloudBatches.Slots; slot++)
            if (SkyCloudBatches.BatchAt(x, z, slot) is { } batch)
                found.Add((x, z, slot, batch));
        return found;
    }

    [Fact]
    public void TheStampWritesExactlyThePointQueryIntoAirAcrossChunkSeams()
    {
        ForEachSeed(() =>
        {
            foreach (var (_, _, _, batch) in Batches().Take(6))
            {
                var (minX, minY, minZ, _, _, _) = batch.Bounds;
                // The chunks round the batch's low corner, so their seams cut through it
                for (var cx = Floor(minX) - 1; cx <= Floor(minX) + 2; cx++)
                for (var cy = Floor(minY); cy <= Floor(minY) + 1; cy++)
                for (var cz = Floor(minZ) - 1; cz <= Floor(minZ) + 2; cz++)
                {
                    var blocks = new ushort[Chunk.Size * Chunk.Size * Chunk.Size];
                    SkyCloudBatches.Stamp(blocks, cx * Chunk.Size, cy * Chunk.Size, cz * Chunk.Size);
                    for (var x = 0; x < Chunk.Size; x++)
                    for (var y = 0; y < Chunk.Size; y++)
                    for (var z = 0; z < Chunk.Size; z++)
                        Assert.Equal(SkyCloudBatches.IsCloud(cx * Chunk.Size + x, cy * Chunk.Size + y, cz * Chunk.Size + z),
                            blocks[Chunk.Idx(x, y, z)] == CloudPatchGenerator.CloudBlock);
                }
            }
        });
    }

    private static int Floor(int v) => (int)MathF.Floor(v / (float)Chunk.Size);
}

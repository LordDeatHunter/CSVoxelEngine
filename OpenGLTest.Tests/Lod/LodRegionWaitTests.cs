using System;
using System.Numerics;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// A far-LOD region whose columns are not all scanned yet (<see cref="LodRegionClaims"/>): the build finds it
/// incomplete and the worker moves on instead of retrying it, and the column that completes it, once recorded, has it
/// built straight away.
/// </summary>
public sealed class LodRegionWaitTests
{
    public LodRegionWaitTests() => TestContent.EnsureLoaded();

    private static LodColumnRecord Floor(int cx, int cz)
    {
        var stone = ContentRegistry.TryResolveBlock("stone", out var id) ? id : throw new InvalidOperationException();
        return new LodColumnRecord(cx, cz, 0, [LodChunkCells.FromBlocks(ChunkBlocks.Uniform(stone))]);
    }

    [Fact]
    public void AnIncompleteRegionWaitsAndBuildsOnceItsLastColumnIsRecorded()
    {
        var lod = new LodManager();
        var camera = new Camera(null, null);
        camera.TestTeleport(new Vector3(32, 40, 32), 0f, 0f);
        lod.AttachCamera(camera);
        var span = LodRegion.Levels[0].RegionBlocks / Chunk.Size;
        for (var cx = 0; cx < span; cx++)
        for (var cz = 0; cz < span; cz++)
            if (cx != 0 || cz != 0)
                lod.Cells.Put(Floor(cx, cz));
        var chunks = new ChunkManager(null!);
        lod.Update(chunks);

        // The region under the camera is claimed first, found incomplete, and nothing is queued for it
        Assert.Equal(LodBuildOutcome.Built, lod.TryBuildOneRegion());
        Assert.Equal(0, lod.PendingUploadCount);

        lod.Cells.Put(Floor(0, 0));
        lod.Update(chunks);
        Assert.Equal(LodBuildOutcome.Built, lod.TryBuildOneRegion());
        Assert.True(lod.TryTakeCompletedMesh(out var data));
        Assert.Equal((0, 0, 0), (data.Level, data.X, data.Z));
    }
}

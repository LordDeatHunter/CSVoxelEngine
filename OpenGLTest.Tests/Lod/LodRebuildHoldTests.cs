using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Lod;
using VoxelEngine.Lod.Cells;
using VoxelEngine.Player;
using Xunit;

namespace VoxelEngine.Tests.Lod;

/// <summary>
/// When a far-LOD region that changed is rebuilt (<see cref="LodRebuildHold"/>): one the camera could see at once, one
/// that real chunks hide only when it may show again, so water running through the caves around the player costs no region
/// builds and no change is ever lost.
/// </summary>
public sealed class LodRebuildHoldTests
{
    private readonly LodManager _lod = new();
    private readonly Camera _camera = new(null, null);
    private readonly ChunkManager _chunks = new(null!);
    private static readonly int Span = LodRegion.Levels[0].RegionBlocks / Chunk.Size;

    public LodRebuildHoldTests()
    {
        TestContent.EnsureLoaded();
        _lod.AttachCamera(_camera);
        MoveTo(0);
    }

    private void MoveTo(int blocksEast)
    {
        _camera.TestTeleport(new Vector3(blocksEast + 32, 40, 32), 0f, 0f);
        _lod.Update(_chunks);
    }

    // Claims every region the camera wants (as the workers would) and stands an empty one in for region (0, 0)
    private void HaveRegionUnderTheCamera()
    {
        while (_lod.FindClosestNeededRegion() is { } key) _lod.ReleaseRegion(key);
        var region = new LodRegion(null, new LodMeshData(0, 0, 0, [], [], [], [], 0f, 16f, [new LodGroup(0, 0, 2, 0, 6, 0, 0)]));
        _lod.Regions[(0, 0, 0)] = region;
        _lod.AddRegion((0, 0, 0), region);
        _lod.Update(_chunks);
    }

    private void ChangeColumn(int cx, int cz)
    {
        var stone = ContentRegistry.TryResolveBlock("stone", out var id) ? id : throw new InvalidOperationException();
        _lod.Cells.Put(new LodColumnRecord(cx, cz, 0, [LodChunkCells.FromBlocks(ChunkBlocks.Uniform(stone))]));
        _lod.Update(_chunks);
    }

    private HashSet<(int, int, int)> TakeDue()
    {
        var due = new HashSet<(int, int, int)>();
        while (_lod.TakeDirtyRegion() is { } key)
        {
            due.Add(key);
            _lod.ReleaseRegion(key);
        }

        return due;
    }

    [Fact]
    public void AChangeInARegionNobodySeesWaitsUntilItMayShow()
    {
        HaveRegionUnderTheCamera();
        ChangeColumn(1, 1);
        Assert.DoesNotContain((0, 0, 0), TakeDue());

        // Walking away, it is due before the camera's chunks are out of its reach
        MoveTo((StreamingConfig.ChunkRadius - 1) * Chunk.Size);
        Assert.Contains((0, 0, 0), TakeDue());
        MoveTo((StreamingConfig.ChunkRadius - 1) * Chunk.Size);
        Assert.DoesNotContain((0, 0, 0), TakeDue());
    }

    [Fact]
    public void AChangeInARegionThatDrawsIsDueAtOnce()
    {
        HaveRegionUnderTheCamera();
        // Far enough that no rule hides it with no chunk loaded, near enough to be held if it were hidden
        MoveTo((LodConfig.NearHideChunks + Span) * Chunk.Size);
        TakeDue();
        ChangeColumn(1, 1);
        Assert.Contains((0, 0, 0), TakeDue());
    }

    [Fact]
    public void ARegionThatKeepsChangingIsRebuiltOncePerIntervalAndNotAgainWithoutAChange()
    {
        HaveRegionUnderTheCamera();
        MoveTo((LodConfig.NearHideChunks + Span) * Chunk.Size);
        var builds = 0;
        const double step = LodConfig.RebuildIntervalSeconds / 8;
        for (var i = 0; i < 40; i++)
        {
            ChangeColumn(1, 1 + i % 2);
            _lod.Update(_chunks, step);
            if (TakeDue().Contains((0, 0, 0))) builds++;
        }

        Assert.InRange(builds, 2, 6);
        // The last change is never lost, and costs one build
        _lod.Update(_chunks, LodConfig.RebuildIntervalSeconds);
        TakeDue();
        for (var i = 0; i < 20; i++)
        {
            _lod.Update(_chunks, step);
            Assert.DoesNotContain((0, 0, 0), TakeDue());
        }

        ChangeColumn(1, 1);
        Assert.Contains((0, 0, 0), TakeDue());
    }

    [Fact]
    public void AHeldRegionThatIsUnloadedIsForgotten()
    {
        HaveRegionUnderTheCamera();
        ChangeColumn(1, 1);
        MoveTo(LodRegion.Levels[0].RegionBlocks * (LodRegion.Levels[0].RegionRadius + 3));
        Assert.False(_lod.Regions.ContainsKey((0, 0, 0)));
        Assert.DoesNotContain((0, 0, 0), TakeDue());
    }
}

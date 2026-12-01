using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.Lod;

/// <summary>
/// One main-thread coverage adapter for all tree draw passes. A finer tile replaces a
/// coarse tree only when its own result is empty, its fade has finished, or a still
/// finer/full-detail result completely covers the same tile and Y interval.
/// <para>
/// The result depends only on which chunks are loaded, meshed and drawn (<see cref="ChunkManager.MeshVersion"/>),
/// on the region set (<see cref="LodRegionSet.Version"/>) and on fades still running, so the production
/// <see cref="Update(ChunkManager)"/> skips the pass while neither version moved and the last pass read no
/// unfinished fade (a fade is the one input that changes with time alone).
/// </para>
/// </summary>
internal sealed class LodTreeCoverPass(LodRegionSet regions)
{
    private int _lastMeshVersion = -1;
    private int _lastRegionSetVersion = -1;
    // Set when the last pass read a chunk or finer region whose fade had not finished
    private bool _readUnfinishedFade;
    private ChunkManager? _fullReadyChunks;
    private Func<int, int, int, int, bool>? _fullReady;

    internal void Update(ChunkManager chunks)
    {
        if (!_readUnfinishedFade && chunks.MeshVersion == _lastMeshVersion && regions.Version == _lastRegionSetVersion)
            return;
        _lastMeshVersion = chunks.MeshVersion;
        _lastRegionSetVersion = regions.Version;
        if (!ReferenceEquals(_fullReadyChunks, chunks))
        {
            _fullReadyChunks = chunks;
            _fullReady = (cx, cz, minY, maxY) => FullY(chunks, cx, cz, minY, maxY);
        }
        Update(_fullReady!);
    }

    // The callback is the exact production full-detail readiness seam. Tests can
    // supply explicit chunk draw states without initializing a world or renderer.
    internal void Update(Func<int, int, int, int, bool> fullReady)
    {
        _readUnfinishedFade = false;
        foreach (var region in regions.RegionList)
            UpdateRegion(region, fullReady);
    }

    private void UpdateRegion(LodRegion region, Func<int, int, int, int, bool> fullReady)
    {
        if (region.TreeSourceTiles.Length == 0) return;
        // The ground trees and the sky boxes hand over apart: an island's chunks hundreds of blocks overhead load long
        // after the grove under it, and must not keep the grove's proxies drawn (or the grove the island's)
        region.SetTreeCoverage(LayerCoverage(region, false, fullReady).Words, LayerCoverage(region, true, fullReady).Words);
    }

    private static (int[] Min, int[] Max) Layer(LodRegion region, bool sky) =>
        sky ? (region.TreeSkyYMin, region.TreeSkyYMax) : (region.TreeYMin, region.TreeYMax);

    private LodTreeCoverage LayerCoverage(LodRegion region, bool sky, Func<int, int, int, int, bool> fullReady)
    {
        var (yMin, yMax) = Layer(region, sky);
        var side = region.SizeBlocks / Chunk.Size;
        Span<bool> supplied = stackalloc bool[256];
        Span<bool> child = stackalloc bool[256];
        Span<bool> full = stackalloc bool[256];
        for (var x = 0; x < side; x++)
        for (var z = 0; z < side; z++)
        {
            var i = x * side + z;
            supplied[i] = !region.HasTreeInstances ||
                (region.TreeSourceTiles[i >> 6] & (1UL << (i & 63))) == 0 ||
                yMin[i] >= yMax[i];
            if (supplied[i]) continue;
            var cx = region.X * side + x;
            var cz = region.Z * side + z;
            if (region.Level == 0)
                full[i] = fullReady(cx, cz, yMin[i], yMax[i]);
            else
                child[i] = ReadyAt(region.Level - 1, cx, cz, yMin[i], yMax[i], sky, fullReady);
        }
        return LodTreeCoverage.Build(region.SizeBlocks, region.Level,
            supplied[..(side * side)], child[..(side * side)], full[..(side * side)]);
    }

    private bool ReadyAt(int level, int cx, int cz, int minY, int maxY, bool sky,
        Func<int, int, int, int, bool> fullReady)
    {
        var side = LodRegion.Levels[level].RegionBlocks / Chunk.Size;
        var key = (level, MathUtils.FloorDiv(cx, side), MathUtils.FloorDiv(cz, side));
        if (!regions.Regions.TryGetValue(key, out var finer)) return false;
        if (!finer.HasTreeInstances || finer.TreeSourceTiles.Length == 0) return true;
        var x = cx - finer.X * side;
        var z = cz - finer.Z * side;
        var i = x * side + z;
        var (finerMin, finerMax) = Layer(finer, sky);
        if (finerMin[i] >= finerMax[i] ||
            (finer.TreeSourceTiles[i >> 6] & (1UL << (i & 63))) == 0 ||
            finer.Lifetime >= LodRegion.MAX_LIFETIME)
            return true;
        _readUnfinishedFade = true;
        return level == 0
            ? fullReady(cx, cz, minY, maxY)
            : ReadyAt(level - 1, cx, cz, minY, maxY, sky, fullReady);
    }

    private bool FullY(ChunkManager chunks, int cx, int cz, int minY, int maxY)
    {
        if (minY >= maxY) return true;
        var first = minY >> Chunk.SizeShift;
        var last = (maxY - 1) >> Chunk.SizeShift;
        if ((long)last - first + 1 > 128) return false;
        for (var cy = first; cy <= last; cy++)
        {
            if (!chunks.Chunks.TryGetValue(cx, cy, cz, out var chunk) || !chunk.IsMeshed)
                return false;
            if ((chunk.HasMesh || chunk.HasTranslucentMesh) &&
                chunk.lifetime < Chunk.MAX_LIFETIME)
            {
                _readUnfinishedFade = true;
                return false;
            }
        }
        return true;
    }
}

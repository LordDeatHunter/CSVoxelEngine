using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Culling;

namespace VoxelEngine.Lod;

/// <summary>
/// Decides which chunk-sized groups of every far-LOD region draw (plans/LOD.md): a group draws only when (a) its
/// column is farther than <see cref="LodConfig.NearHideChunks"/> from the camera's, (b) the real chunk in its place is
/// not loaded, meshed and faded in, and (c) no faded-in finer region covers its column. So exactly one of the chunks
/// and the three levels shows per chunk volume, levels never overlap, and nothing but real chunks shows next to the
/// player. Each rule has its own cause, and only the regions a cause reaches are decided again: the camera's column moved
/// (the regions near it), a chunk began or stopped showing in full (<see cref="MeshedChunkWindow.ChangedWithin"/>), or a
/// region or one of its finer children came, went or faded in (<see cref="LodRegion.CoverDue"/>). Main thread only;
/// <see cref="LodManager.Update"/> runs it last. Headless-safe.
/// </summary>
internal sealed class LodCoverPass(LodRegionSet regionSet)
{
    // Chunks exist only this far from the camera's column, so a column beyond it never has one to stand in
    private const int ChunkReach = StreamingConfig.ChunkRadius + 1;

    private readonly LodRegionSet _regionSet = regionSet;
    private readonly LodDrawRuns _opaque = new();
    private readonly LodDrawRuns _water = new();

    private (int X, int Z)? _lastColumn;

    /// <summary>Refreshes the visible runs of every region something changed for since the last call, with the camera in
    /// chunk <paramref name="camChunk"/>.</summary>
    internal void UpdateCoverFlags(ChunkManager chunkManager, Vector3 camChunk)
    {
        var chunks = chunkManager.Chunks.Meshed;
        var column = ((int)camChunk.X, (int)camChunk.Z);
        var moved = _lastColumn != column;
        if (!moved && !chunks.HasChangedColumns && !_regionSet.HasCoverDue) return;

        _lastColumn = column;
        foreach (var region in _regionSet.RegionList)
        {
            var span = region.SizeBlocks / Chunk.Size;
            var baseCx = region.X * span;
            var baseCz = region.Z * span;
            var wasNear = region.CoverNear;
            if (moved || region.CoverDue)
                region.CoverNear = NearestColumnDistanceSq(baseCx, baseCz, span, column) <= ChunkReach * ChunkReach;

            if (region.CoverDue || (moved && (wasNear || region.CoverNear))
                || (region.CoverNear && chunks.HasChangedColumns && chunks.ChangedWithin(baseCx, baseCz, span)))
                Refresh(region, chunks, column);
            region.CoverDue = false;
        }

        chunks.ForgetChangedColumns();
        _regionSet.HasCoverDue = false;
    }

    /// <summary>The cover half of <see cref="LodManager.ReleaseAll"/>: the next pass decides every near region.</summary>
    internal void ResetCover() => _lastColumn = null;

    private void Refresh(LodRegion region, MeshedChunkWindow chunks, (int X, int Z) column)
    {
        var span = region.SizeBlocks / Chunk.Size;
        var baseCx = region.X * span;
        var baseCz = region.Z * span;
        var mask = FinerCoverMask(region);

        _opaque.Clear();
        _water.Clear();
        var half = span / 2;
        foreach (var g in region.Groups)
        {
            if (mask != 0 && (mask >> ((g.Ci / half) * 2 + g.Cj / half) & 1) != 0) continue;
            if (region.CoverNear && IsStoodInFor(baseCx + g.Ci, g.Cy, baseCz + g.Cj, chunks, column)) continue;
            _opaque.Append(g.OpaqueFirst, g.OpaqueCount);
            _water.Append(g.WaterFirst, g.WaterCount);
        }

        region.SetVisibleRuns(_opaque, _water);
    }

    // Rules (a) and (b) for one chunk volume
    private static bool IsStoodInFor(int cx, int cy, int cz, MeshedChunkWindow chunks, (int X, int Z) column)
    {
        var dx = cx - column.X;
        var dz = cz - column.Z;
        var distSq = dx * dx + dz * dz;
        if (distSq <= LodConfig.NearHideChunks * LodConfig.NearHideChunks) return true;
        return distSq <= ChunkReach * ChunkReach && chunks.IsShownInFull(cx, cy, cz);
    }

    // Rule (c): one bit per finer child (2x2, bit qi * 2 + qj) that is loaded and faded in
    private int FinerCoverMask(LodRegion region)
    {
        if (region.Level == 0) return 0;
        var mask = 0;
        for (var qi = 0; qi < 2; qi++)
        for (var qj = 0; qj < 2; qj++)
            if (_regionSet.Regions.TryGetValue((region.Level - 1, region.X * 2 + qi, region.Z * 2 + qj), out var child)
                && child.IsFadedIn)
                mask |= 1 << (qi * 2 + qj);
        return mask;
    }

    private static int NearestColumnDistanceSq(int baseCx, int baseCz, int span, (int X, int Z) column)
    {
        var dx = Math.Max(0, Math.Max(baseCx - column.X, column.X - (baseCx + span - 1)));
        var dz = Math.Max(0, Math.Max(baseCz - column.Z, column.Z - (baseCz + span - 1)));
        return dx * dx + dz * dz;
    }
}

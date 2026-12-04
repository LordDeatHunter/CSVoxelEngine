using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Lod;

/// <summary>
/// Decides which chunk-sized groups of every far-LOD region draw (plans/LOD.md): a group draws only when (a) its
/// column is farther than <see cref="LodConfig.NearHideChunks"/> from the camera's, (b) the real chunk in its place is
/// not loaded, meshed and faded in, and (c) no faded-in finer region covers its column. So exactly one of the chunks
/// and the three levels shows per chunk volume, levels never overlap, and nothing but real chunks shows next to the
/// player. Re-runs only when its inputs move (and for one fade after), and skips a region whose inputs did not
/// change. Main thread only; <see cref="LodManager.Update"/> runs it last. Headless-safe.
/// </summary>
internal sealed class LodCoverPass(LodRegionSet regionSet)
{
    // Chunks exist only this far from the camera's column, so a column beyond it never has one to stand in
    private const int ChunkReach = StreamingConfig.ChunkRadius + 1;

    private readonly LodRegionSet _regionSet = regionSet;
    private readonly LodDrawRuns _opaque = new();
    private readonly LodDrawRuns _water = new();

    private int _lastMeshVersion = -1;
    private int _lastRegionSetVersion = -1;
    private Vector3? _lastCamChunk;

    // Re-run until this clock time even when nothing moved: chunks and regions finish fading in after they appear
    private double _clock;
    private double _settleUntil;

    /// <summary>
    /// Refreshes every region's visible runs when a chunk was meshed or unloaded, a region was added or removed, the
    /// camera changed chunk, or a fade that started since may have finished. <paramref name="deltaTime"/> advances
    /// the pass's clock.
    /// </summary>
    internal void UpdateCoverFlags(ChunkManager chunkManager, Vector3 camChunk, double deltaTime)
    {
        _clock += Math.Max(0, deltaTime);
        var moved = chunkManager.MeshVersion != _lastMeshVersion || _regionSet.Version != _lastRegionSetVersion ||
                    camChunk != _lastCamChunk;
        if (moved)
        {
            _lastMeshVersion = chunkManager.MeshVersion;
            _lastRegionSetVersion = _regionSet.Version;
            _lastCamChunk = camChunk;
            _settleUntil = _clock + 2 * Math.Max(Chunk.MAX_LIFETIME, LodRegion.MAX_LIFETIME);
        }
        else if (_clock > _settleUntil)
        {
            return;
        }

        var camCx = (int)camChunk.X;
        var camCz = (int)camChunk.Z;
        foreach (var region in _regionSet.RegionList)
            Refresh(region, chunkManager, camCx, camCz);
    }

    /// <summary>The cover half of <see cref="LodManager.ReleaseAll"/>: the next pass runs whatever it sees.</summary>
    internal void ResetCover()
    {
        _lastMeshVersion = -1;
        _lastRegionSetVersion = -1;
        _lastCamChunk = null;
    }

    private void Refresh(LodRegion region, ChunkManager chunkManager, int camCx, int camCz)
    {
        var span = region.SizeBlocks / Chunk.Size;
        var baseCx = region.X * span;
        var baseCz = region.Z * span;
        var near = NearestColumnDistanceSq(baseCx, baseCz, span, camCx, camCz) <= ChunkReach * ChunkReach;
        var mask = FinerCoverMask(region);
        // Far from every chunk and covered as before: the runs cannot have changed
        if (!near && !region.CoverNear && mask == region.CoverMask) return;
        region.CoverMask = mask;
        region.CoverNear = near;

        _opaque.Clear();
        _water.Clear();
        var half = span / 2;
        foreach (var g in region.Groups)
        {
            if (mask != 0 && (mask >> ((g.Ci / half) * 2 + g.Cj / half) & 1) != 0) continue;
            if (near && IsStoodInFor(baseCx + g.Ci, g.Cy, baseCz + g.Cj, chunkManager, camCx, camCz)) continue;
            _opaque.Append(g.OpaqueFirst, g.OpaqueCount);
            _water.Append(g.WaterFirst, g.WaterCount);
        }

        region.SetVisibleRuns(_opaque, _water);
    }

    // Rules (a) and (b) for one chunk volume
    private static bool IsStoodInFor(int cx, int cy, int cz, ChunkManager chunkManager, int camCx, int camCz)
    {
        var dx = cx - camCx;
        var dz = cz - camCz;
        var distSq = dx * dx + dz * dz;
        if (distSq <= LodConfig.NearHideChunks * LodConfig.NearHideChunks) return true;
        if (distSq > ChunkReach * ChunkReach) return false;
        return chunkManager.Chunks.TryGetValue(cx, cy, cz, out var chunk) && IsShownInFull(chunk);
    }

    /// <summary>Whether a real chunk draws all of itself: meshed, and done fading in if it has anything to draw (an
    /// empty chunk's fade never runs).</summary>
    internal static bool IsShownInFull(Chunk chunk) =>
        chunk.IsMeshed && (!(chunk.HasMesh || chunk.HasTranslucentMesh) || chunk.lifetime >= Chunk.MAX_LIFETIME);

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

    private static int NearestColumnDistanceSq(int baseCx, int baseCz, int span, int camCx, int camCz)
    {
        var dx = Math.Max(0, Math.Max(baseCx - camCx, camCx - (baseCx + span - 1)));
        var dz = Math.Max(0, Math.Max(baseCz - camCz, camCz - (baseCz + span - 1)));
        return dx * dx + dz * dz;
    }
}

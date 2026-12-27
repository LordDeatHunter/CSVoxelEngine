using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Chunks.Culling;
using VoxelEngine.Rendering.Geometry;

namespace VoxelEngine.Lod;

/// <summary>
/// Decides which chunk-sized groups of every far-LOD region draw (plans/LOD.md): a group draws only when (a) it
/// is farther than <see cref="LodConfig.NearHideChunks"/> from the camera's chunk, up and down too, (b) the real chunk in its place is
/// not loaded, meshed and faded in, and (c) no faded-in finer region covers its column. So exactly one of the chunks
/// and the levels shows per chunk volume, levels never overlap, and nothing but real chunks shows next to the
/// player. The outermost ring stands in for finer regions still to come, so a quarter of its region draws where no
/// finer one covers it, but never nearer than <see cref="LodConfig.DistantNearBlocks"/>. Each rule has its own cause, and only the regions a cause reaches are decided again: the camera's chunk moved
/// (the regions near it; those next to it alone when it only rose or sank), a chunk began or stopped showing in full
/// (<see cref="MeshedChunkWindow.ChangedWithin"/>), or a region or one of its finer children came, went or faded in
/// (<see cref="LodRegion.CoverDue"/>). Main thread only;
/// <see cref="LodManager.Update"/> runs it last. Headless-safe.
/// </summary>
internal sealed class LodCoverPass(LodRegionSet regionSet)
{
    // Chunks exist only this far from the camera's column, so a column beyond it never has one to stand in
    private const int ChunkReach = StreamingConfig.ChunkRadius + 1;
    private const int DistantNear = LodConfig.DistantNearBlocks / Chunk.Size;
    private const int NearHideSq = LodConfig.NearHideChunks * LodConfig.NearHideChunks;

    private readonly LodRegionSet _regionSet = regionSet;
    private readonly LodDrawRuns _opaque = new();
    private readonly LodDrawRuns _water = new();
    // What IsStoodInFor answered for the volumes of the region being refreshed, whose faces lie apart in its group list: 0 not asked yet, 1 no, 2 yes
    private byte[] _stoodIn = [];

    private (int X, int Y, int Z)? _lastCamera;

    /// <summary>Refreshes the visible runs of every region something changed for since the last call, with the camera in
    /// chunk <paramref name="camChunk"/>.</summary>
    internal void UpdateCoverFlags(ChunkManager chunkManager, Vector3 camChunk)
    {
        var chunks = chunkManager.Chunks.Meshed;
        var camera = (X: (int)camChunk.X, Y: (int)camChunk.Y, Z: (int)camChunk.Z);
        var moved = _lastCamera is not { } last || last.X != camera.X || last.Z != camera.Z;
        var climbed = _lastCamera?.Y != camera.Y;
        if (!moved && !climbed && !chunks.HasChangedColumns && !_regionSet.HasCoverDue) return;

        _lastCamera = camera;
        foreach (var region in _regionSet.RegionList)
        {
            var span = region.SizeBlocks / Chunk.Size;
            var baseCx = region.X * span;
            var baseCz = region.Z * span;
            var wasNear = region.CoverNear;
            if (moved || region.CoverDue)
            {
                var reach = region.Level == LodRegion.DistantLevel ? DistantNear + 1 : ChunkReach;
                region.CoverNear = NearestColumnDistanceSq(baseCx, baseCz, span, camera) <= reach * reach;
            }

            if (region.CoverDue || (moved && (wasNear || region.CoverNear))
                || (climbed && region.CoverNear
                            && NearestColumnDistanceSq(baseCx, baseCz, span, camera) <= NearHideSq)
                || (region.CoverNear && chunks.HasChangedColumns && chunks.ChangedWithin(baseCx, baseCz, span)))
                Refresh(region, chunks, camera);
            region.CoverDue = false;
        }

        chunks.ForgetChangedColumns();
        _regionSet.HasCoverDue = false;
    }

    /// <summary>The cover half of <see cref="LodManager.ReleaseAll"/>: the next pass decides every near region.</summary>
    internal void ResetCover() => _lastCamera = null;

    private void Refresh(LodRegion region, MeshedChunkWindow chunks, (int X, int Y, int Z) camera)
    {
        var span = region.SizeBlocks / Chunk.Size;
        var baseCx = region.X * span;
        var baseCz = region.Z * span;
        var distant = region.Level == LodRegion.DistantLevel;
        var mask = FinerCoverMask(region);
        if (distant && region.CoverNear) mask |= NearMask(baseCx, baseCz, span / 2, camera);

        _opaque.Clear();
        _water.Clear();
        var groups = LodRegion.Levels[region.Level].Groups;
        var half = groups / 2;
        var byVolume = region.CoverNear && !distant;
        var (cyLow, rows) = byVolume ? RowsOf(region.Groups) : (0, 0);
        if (byVolume)
        {
            var volumes = groups * groups * rows;
            if (_stoodIn.Length < volumes) _stoodIn = new byte[volumes];
            Array.Clear(_stoodIn, 0, volumes);
        }

        int opaqueAt = 0, waterAt = 0, piece = 0;
        foreach (ref readonly var g in region.Groups.AsSpan())
        {
            var water = g.Face == LodGroup.Water;
            var count = g.Quads * QuadIndices.IndicesPerQuad;
            var first = water ? waterAt : opaqueAt;
            if (water) waterAt += count;
            else
            {
                opaqueAt += count;
                if (region.Pieces[piece].Face != g.Face || region.Pieces[piece].Slab != region.SlabOf(g)) piece++;
            }

            if (mask != 0 && (mask >> ((g.Ci / half) * 2 + g.Cj / half) & 1) != 0) continue;
            if (byVolume)
            {
                ref var stoodIn = ref _stoodIn[(g.Ci * groups + g.Cj) * rows + g.Cy - cyLow];
                if (stoodIn == 0) stoodIn = IsStoodInFor(baseCx + g.Ci, g.Cy, baseCz + g.Cj, chunks, camera) ? (byte)2 : (byte)1;
                if (stoodIn == 2) continue;
            }

            if (water) _water.Append(first, count);
            else _opaque.Append(first, count, piece);
        }

        region.SetVisibleRuns(_opaque, _water);
    }

    // The lowest row of the groups and how many rows they span
    private static (int Low, int Rows) RowsOf(LodGroup[] groups)
    {
        int low = int.MaxValue, high = int.MinValue;
        foreach (ref readonly var g in groups.AsSpan())
        {
            low = Math.Min(low, g.Cy);
            high = Math.Max(high, g.Cy);
        }

        return (low, Math.Max(0, high - low + 1));
    }

    // Rules (a) and (b) for one chunk volume. The near rule counts the height too: the chunks load in a sphere, so
    // over and under the camera the LOD is all there is past them.
    private static bool IsStoodInFor(int cx, int cy, int cz, MeshedChunkWindow chunks, (int X, int Y, int Z) camera)
    {
        var dx = cx - camera.X;
        var dy = cy - camera.Y;
        var dz = cz - camera.Z;
        var distSq = dx * dx + dz * dz;
        if (distSq + dy * dy <= NearHideSq) return true;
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

    // The quarters of an outermost region too near the camera to draw, as bits like FinerCoverMask's
    private static int NearMask(int baseCx, int baseCz, int half, (int X, int Y, int Z) camera)
    {
        var mask = 0;
        for (var qi = 0; qi < 2; qi++)
        for (var qj = 0; qj < 2; qj++)
            if (NearestColumnDistanceSq(baseCx + qi * half, baseCz + qj * half, half, camera) <= DistantNear * DistantNear)
                mask |= 1 << (qi * 2 + qj);
        return mask;
    }

    private static int NearestColumnDistanceSq(int baseCx, int baseCz, int span, (int X, int Y, int Z) camera)
    {
        var dx = Math.Max(0, Math.Max(baseCx - camera.X, camera.X - (baseCx + span - 1)));
        var dz = Math.Max(0, Math.Max(baseCz - camera.Z, camera.Z - (baseCz + span - 1)));
        return dx * dx + dz * dz;
    }
}

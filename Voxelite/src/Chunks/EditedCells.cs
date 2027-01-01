using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.InteropServices;

namespace VoxelEngine.Chunks;

/// <summary>
/// What a burst of cell edits asks of the mesh pipeline, collected so <see cref="Flush"/> asks it once: each chunk an
/// edit shows up in, and one box per chunk of the cells whose swap changed light or shadow, whose light reach is
/// marked once however many edits fell in it. The rebuilds read the cells as they are when they run, so the light
/// and meshes come out the same as if every edit had asked for its own. A simulation's frame collects into its
/// <see cref="ChunkCellCache"/>'s, a deferred batch of ordinary edits into the scheduler's
/// (<see cref="ChunkManager.DeferRemesh"/>). Main thread only.
/// </summary>
internal sealed class EditedCells
{
    // Packed chunk keys (ChunkKey) rather than Vector3 so the set never pays the float-vector hashing tax
    private readonly HashSet<long> _touched = [];

    // The cells whose light or shadow changed, as one box of chunk-local bounds per chunk holding them (a lava front
    // that steps through a chunk relights its neighbors once a tick, not once a cell)
    private readonly Dictionary<long, CellBox> _relit = [];

    private struct CellBox(int x, int y, int z)
    {
        public int MinX = x, MinY = y, MinZ = z, MaxX = x, MaxY = y, MaxZ = z;

        public void Add(int x, int y, int z)
        {
            MinX = Math.Min(MinX, x); MinY = Math.Min(MinY, y); MinZ = Math.Min(MinZ, z);
            MaxX = Math.Max(MaxX, x); MaxY = Math.Max(MaxY, y); MaxZ = Math.Max(MaxZ, z);
        }
    }

    /// <summary>Notes a chunk to rebuild, whatever changed in it.</summary>
    internal void AddChunk(long key) => _touched.Add(key);

    /// <summary>
    /// Notes that the cell (x, y, z) went from <paramref name="previous"/> to <paramref name="id"/>: its own chunk, the
    /// chunks across a border it touches, the chunks a heater's reach climbs into
    /// (<see cref="ChunkCellCache.AddHeatedChunks"/>) and, when the swap changes light or shadow
    /// (<see cref="ChunkCellCache.ChangesLightOrShadow"/>), every chunk in its light reach.
    /// </summary>
    internal void Add(int x, int y, int z, ushort previous, ushort id)
    {
        ChunkCellCache.AddTouchedChunks(x, y, z, _touched);
        ChunkCellCache.AddHeatedChunks(x, y, z, previous, id, _touched);
        if (!ChunkCellCache.ChangesLightOrShadow(previous, id)) return;
        int lx = x & Chunk.SizeMask, ly = y & Chunk.SizeMask, lz = z & Chunk.SizeMask;
        ref var box = ref CollectionsMarshal.GetValueRefOrAddDefault(_relit, ChunkKey.PackBlock(x, y, z), out var known);
        if (known) box.Add(lx, ly, lz);
        else box = new CellBox(lx, ly, lz);
    }

    /// <summary>Marks every noted chunk dirty, once each, plus the light reach of the relit cells
    /// (<see cref="ChunkManager.MarkLightDirty"/>), then forgets them.</summary>
    internal void Flush(ChunkManager chunks)
    {
        foreach (var key in _touched)
            chunks.MarkDirty(ChunkKey.ToVector3(key));
        _touched.Clear();

        foreach (var (key, box) in _relit)
        {
            var origin = ChunkKey.ToVector3(key) * Chunk.Size;
            chunks.MarkLightDirty(origin + new Vector3(box.MinX, box.MinY, box.MinZ),
                origin + new Vector3(box.MaxX, box.MaxY, box.MaxZ));
        }
        _relit.Clear();
    }
}

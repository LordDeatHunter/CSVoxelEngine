using System;

namespace VoxelEngine.Lod.Cells;

/// <summary>
/// The far-LOD cells of one chunk column (plans/LOD.md): the chunks of its scanned band, from <see cref="CyMin"/> up,
/// each null when all air. Immutable: an edit publishes a new record (<see cref="WithChunk"/>), so a region build on a
/// worker thread always reads one consistent column. GL-free.
/// </summary>
internal sealed class LodColumnRecord(int cx, int cz, int cyMin, LodChunkCells?[] chunks)
{
    internal int Cx { get; } = cx;
    internal int Cz { get; } = cz;

    /// <summary>The lowest chunk Y of the scanned band.</summary>
    internal int CyMin { get; } = cyMin;

    /// <summary>The highest chunk Y of the scanned band.</summary>
    internal int CyMax => CyMin + _chunks.Length - 1;

    private readonly LodChunkCells?[] _chunks = chunks;

    /// <summary>The cells of chunk <paramref name="cy"/>, or null when it is all air or outside the band.</summary>
    internal LodChunkCells? Get(int cy) =>
        cy < CyMin || cy > CyMax ? null : _chunks[cy - CyMin];

    /// <summary>The lowest and highest chunk Y holding anything; false when the whole column is air.</summary>
    internal bool TryGetFilledRange(out int lowest, out int highest)
    {
        lowest = int.MaxValue;
        highest = int.MinValue;
        for (var i = 0; i < _chunks.Length; i++)
        {
            if (_chunks[i] == null) continue;
            lowest = Math.Min(lowest, CyMin + i);
            highest = CyMin + i;
        }

        return highest != int.MinValue;
    }

    /// <summary>This record with chunk <paramref name="cy"/> replaced by <paramref name="cells"/>, the band widened to
    /// reach it if it lies outside.</summary>
    internal LodColumnRecord WithChunk(int cy, LodChunkCells? cells)
    {
        var lo = Math.Min(CyMin, cy);
        var hi = Math.Max(CyMax, cy);
        var chunks = new LodChunkCells?[hi - lo + 1];
        Array.Copy(_chunks, 0, chunks, CyMin - lo, _chunks.Length);
        chunks[cy - lo] = cells;
        return new LodColumnRecord(Cx, Cz, lo, chunks);
    }
}

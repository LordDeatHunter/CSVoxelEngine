using System.Collections.Generic;

namespace VoxelEngine.Chunks;

/// <summary>
/// Finds every cell of the loaded chunks holding one of a set of block ids, skipping each chunk whose palette holds none of
/// them (so a sweep for a rare block costs one palette scan per chunk). What the power networks and the pipes rebuild
/// themselves from. Main thread only.
/// </summary>
public static class PaletteSweep
{
    /// <summary>Every loaded cell whose block is in <paramref name="ids"/>, with that block.</summary>
    public static IEnumerable<((int X, int Y, int Z) Cell, ushort Id)> CellsHolding(ChunkManager chunks, BlockIdMask ids)
    {
        if (ids.IsEmpty) yield break;
        // The live table, not Values: that one locks every bucket and copies the whole ring into a fresh list each sweep
        foreach (var (_, chunk) in chunks.Chunks.Packed)
        {
            if (!chunk.IsBlockDataReady || !Holds(chunk, ids)) continue;
            int x0 = (int)chunk.Position.X * Chunk.Size, y0 = chunk.LowerBoundY, z0 = (int)chunk.Position.Z * Chunk.Size;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var id = chunk.Storage.Get(Chunk.Idx(x, y, z));
                if (ids.Contains(id)) yield return ((x0 + x, y0 + y, z0 + z), id);
            }
        }
    }

    private static bool Holds(Chunk chunk, BlockIdMask ids)
    {
        foreach (var id in chunk.Storage.IdSpan)
            if (ids.Contains(id)) return true;
        return false;
    }
}

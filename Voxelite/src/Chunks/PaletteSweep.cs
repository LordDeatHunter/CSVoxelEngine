using System;
using System.Collections.Generic;

namespace VoxelEngine.Chunks;

/// <summary>
/// Finds every cell of the loaded chunks holding one of a set of block ids. Walks only the chunks that may hold a swept
/// block (<see cref="ChunkMap.Swept"/>), so a world with no machines or pipes costs nothing, and skips each of those
/// whose palette holds none of the asked ids. What the power networks, the machine structures and the pipes rebuild
/// themselves from. Main thread only.
/// </summary>
public static class PaletteSweep
{
    /// <summary>Every loaded cell whose block is in <paramref name="ids"/>, with that block. Every id of
    /// <paramref name="ids"/> must be swept (<see cref="BlockType.SweptById"/>), or its chunks would not be indexed.</summary>
    public static IEnumerable<((int X, int Y, int Z) Cell, ushort Id)> CellsHolding(ChunkManager chunks, BlockIdMask ids)
    {
        if (ids.IsEmpty) yield break;
        if (!ids.IsSwept)
            throw new InvalidOperationException("A palette sweep asked for a block BlockType.SweptById does not index.");
        var index = chunks.Chunks.Swept;
        foreach (var chunk in index.Chunks)
        {
            if (!chunk.IsBlockDataReady) continue;
            if (!HoldsSwept(chunk))
            {
                index.Prune(chunk);
                continue;
            }

            if (!Holds(chunk, ids)) continue;
            int x0 = (int)chunk.Position.X * Chunk.Size, y0 = chunk.LowerBoundY, z0 = (int)chunk.Position.Z * Chunk.Size;
            var storage = chunk.Storage;
            var sawSwept = false;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                var id = storage.Get(Chunk.Idx(x, y, z));
                if (ids.Contains(id))
                {
                    sawSwept = true;
                    yield return ((x0 + x, y0 + y, z0 + z), id);
                }
                else if (!sawSwept && BlockType.SweptById[id])
                {
                    sawSwept = true;
                }
            }

            // Its last swept block was broken (the palette still lists it): nothing ran between the cells read, since
            // nothing was yielded, so no write can have brought one back
            if (!sawSwept) index.Prune(chunk);
        }
    }

    // Whether the palette (a superset of the cells) lists a swept id at all
    private static bool HoldsSwept(Chunk chunk)
    {
        foreach (var id in chunk.Storage.IdSpan)
            if (BlockType.SweptById[id]) return true;
        return false;
    }

    private static bool Holds(Chunk chunk, BlockIdMask ids)
    {
        foreach (var id in chunk.Storage.IdSpan)
            if (ids.Contains(id)) return true;
        return false;
    }
}

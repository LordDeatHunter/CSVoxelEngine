using System.Collections.Concurrent;
using System.Collections.Generic;

namespace VoxelEngine.Chunks;

/// <summary>
/// The loaded chunks that may hold a block a palette sweep looks for (<see cref="BlockType.SweptById"/>: power blocks,
/// powered multiblock parts, pipes, lanterns, wasp nests), so <see cref="PaletteSweep"/>, the lantern stocking and the nests walk these few
/// instead of the whole ring. A superset: a chunk joins when its storage or a write brings a swept id (<see cref="Chunk.SweptIndex"/>, from any
/// thread), leaves when it unloads (<see cref="ChunkMap"/>), and is dropped by a sweep that finds none left in it
/// (<see cref="Prune"/>, main thread).
/// </summary>
internal sealed class SweptChunks
{
    // Keyed by the chunk itself (reference equality): a chunk replaced at its position stays a separate entry
    // until it leaves, and the sweep checks each against the live table anyway
    private readonly ConcurrentDictionary<Chunk, byte> _chunks = new();

    /// <summary>How many chunks are indexed.</summary>
    internal int Count => _chunks.Count;

    /// <summary>The indexed chunks. Lock-free; safe to enumerate while chunks join or leave.</summary>
    internal IEnumerable<Chunk> Chunks
    {
        get
        {
            foreach (var (chunk, _) in _chunks) yield return chunk;
        }
    }

    internal void Add(Chunk chunk) => _chunks.TryAdd(chunk, 0);

    internal void Remove(Chunk chunk) => _chunks.TryRemove(chunk, out _);

    /// <summary>A sweep found no swept id left in a ready chunk: it leaves until a write brings one back. Main thread,
    /// like every write to a ready chunk, so no write can set the flag between the sweep's look and this.</summary>
    internal void Prune(Chunk chunk)
    {
        chunk.ClearSwept();
        _chunks.TryRemove(chunk, out _);
    }
}

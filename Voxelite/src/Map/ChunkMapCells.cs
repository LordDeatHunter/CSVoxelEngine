using System;
using VoxelEngine.Chunks;
using VoxelEngine.Effects.Climate;

namespace VoxelEngine.Map;

/// <summary>The map's view of the live chunks of a <see cref="ChunkManager"/>. Main thread only.</summary>
public sealed class ChunkMapCells(ChunkManager chunks) : IMapCells
{
    public MapChunkState StateOf(int chunkX, int chunkY, int chunkZ)
    {
        if (!chunks.Chunks.TryGetValue(chunkX, chunkY, chunkZ, out var chunk) || !chunk.IsBlockDataReady)
            return MapChunkState.Unloaded;
        return ReferenceEquals(chunk.Storage, ChunkBlocks.Air) ? MapChunkState.Empty : MapChunkState.Blocks;
    }

    public void CopyBlocks(int chunkX, int chunkY, int chunkZ, Span<ushort> ids)
    {
        if (chunks.Chunks.TryGetValue(chunkX, chunkY, chunkZ, out var chunk)) chunk.Storage.CopyRun(0, Chunk.BlockCount, ids);
        else ids.Clear();
    }

    public ushort BlockAt(int x, int y, int z) =>
        chunks.ChunkAt(x, y, z)?.GetLocalBlock(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask) ?? BlockType.Air;

    public bool TryTintFields(int chunkX, int chunkZ, out BiomeTintFields fields) =>
        BiomeTint.TryFieldsFor(chunks.ColumnSource, chunkX, chunkZ, out fields);
}

using System.Numerics;
using VoxelEngine.Chunks.Sources;

namespace VoxelEngine.Tests.Support;

/// <summary>A flat loaded map for a fight: 5x5 chunk columns of one block about the origin, up to a top cell.</summary>
internal static class FlatMap
{
    /// <summary>The map over <paramref name="source"/>, its cells <paramref name="block"/> up to y
    /// <paramref name="top"/>.</summary>
    public static ChunkManager Build(IWorldSource source, int top, ushort block)
    {
        var chunks = new ChunkManager(null!) { WorldSource = source };
        for (var cx = -2; cx <= 2; cx++)
        for (var cz = -2; cz <= 2; cz++)
        for (var cy = top / Chunk.Size - 1; cy <= top / Chunk.Size; cy++)
        {
            var pos = new Vector3(cx, cy, cz);
            var chunk = new Chunk(null!, pos, generateBlockData: false) { IsBlockDataReady = true };
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
                chunk.SetBlockRaw(x, y, z, cy * Chunk.Size + y <= top ? block : BlockType.Air, 0);
            chunks.Chunks[pos] = chunk;
        }
        return chunks;
    }
}

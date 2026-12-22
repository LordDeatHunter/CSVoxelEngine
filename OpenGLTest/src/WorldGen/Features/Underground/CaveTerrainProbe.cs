using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>Pure completed terrain for bounded lake planning, including sea, geodes and
/// structures, without cave life that a lake displaces. Each query owns scratch and generates
/// without lakes, so it cannot
/// recurse, overwrite a worker's active scratch or depend on loaded chunks/player edits.</summary>
internal sealed class CaveTerrainProbe
{
    private readonly Dictionary<(int X, int Y, int Z), ChunkBlocks> _chunks = new();

    // The chunk the last query read: a flood asks about one cell after its neighbor
    private (int X, int Y, int Z) _lastKey;
    private ChunkBlocks? _last;

    internal ushort At(int x, int y, int z)
    {
        var key = (x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
        if (_last == null || key != _lastKey)
        {
            if (!_chunks.TryGetValue(key, out var blocks))
            {
                blocks = Generate(key.Item1, key.Item2, key.Item3);
                _chunks.Add(key, blocks);
            }
            (_lastKey, _last) = (key, blocks);
        }
        return _last.Get(Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask));
    }

    internal static ChunkBlocks Generate(int cx, int cy, int cz)
    {
        var chunk = new Chunk(null!, new Vector3(cx, cy, cz), false);
        ChunkTerrainFill.GenerateBlockData(chunk, generateLakes: false);
        return chunk.Storage;
    }
}

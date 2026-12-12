using System.Numerics;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Tests.Support;

/// <summary>Generated chunks of the current seed on demand, in a manager the fluid simulation can run on: what the
/// waterfall tests read a fall's real cells from.</summary>
internal sealed class GeneratedCells
{
    internal readonly ChunkManager Manager = new(null!);

    internal (ushort Id, byte State) Cell(int x, int y, int z)
    {
        var key = new Vector3(x >> Chunk.SizeShift, y >> Chunk.SizeShift, z >> Chunk.SizeShift);
        if (!Manager.Chunks.TryGetValue(key, out var chunk))
        {
            chunk = new Chunk(null!, key, generateBlockData: false);
            ChunkTerrainFill.GenerateBlockData(chunk);
            chunk.IsBlockDataReady = true;
            Manager.Chunks[key] = chunk;
        }
        int lx = x & Chunk.SizeMask, ly = y & Chunk.SizeMask, lz = z & Chunk.SizeMask;
        return (chunk.GetLocalBlock(lx, ly, lz), chunk.GetLocalState(lx, ly, lz));
    }

    internal bool IsWater(int x, int y, int z, out byte state)
    {
        var (id, s) = Cell(x, y, z);
        state = s;
        return id == TerrainGenerator.SeaBlock;
    }

    internal bool IsSolid(int x, int y, int z)
    {
        var id = Cell(x, y, z).Id;
        return BlockType.IsSolid(id) && !BlockType.IsFluid(id);
    }
}

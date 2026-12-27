using System;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Simulation.Weathering;

/// <summary>Whether something stands over a cell that would keep the weather off it. Main thread only.</summary>
public static class Roofs
{
    /// <summary>Whether no solid block but leaves, which drip, stands in the <paramref name="reach"/> cells over the cell or
    /// up to <paramref name="topY"/>. An unloaded cell within a chunk's height counts as a roof, one further up as open
    /// sky.</summary>
    public static bool IsOpen(ChunkManager chunks, int x, int y, int z, int reach, int topY = int.MaxValue)
    {
        var top = Math.Min(y + reach, topY);
        for (var above = y + 1; above <= top; above++)
        {
            if (!chunks.TryGetCell(x, above, z, out var id, out _)) return above > y + Chunk.Size;
            if (id != 0 && BlockType.IsSolid(id) && !TreeGenerator.IsLeaf(id)) return false;
        }
        return true;
    }
}

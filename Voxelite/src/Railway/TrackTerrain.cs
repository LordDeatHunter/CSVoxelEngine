using System;
using VoxelEngine.Chunks;

namespace VoxelEngine.Railway;

/// <summary>
/// What the track rules ask of the blocks: whether a cell is solid to bodies, or not loaded at all (null), which a
/// test answers from a lambda and the world from its chunks (<see cref="Of"/>). GL-free.
/// </summary>
public readonly struct TrackTerrain(Func<int, int, int, bool?> solid)
{
    /// <summary>Whether the cell is solid; null when its chunk is not loaded.</summary>
    public bool? Solid(int x, int y, int z) => solid(x, y, z);

    /// <summary>The loaded cells of a world's chunks.</summary>
    public static TrackTerrain Of(ChunkManager chunks) => new((x, y, z) =>
        chunks.TryGetCell(x, y, z, out var id, out var state) ? BlockType.IsSolidCell(id, state) : null);
}

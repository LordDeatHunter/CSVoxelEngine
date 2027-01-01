using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;

namespace VoxelEngine.Particles.Collapse;

/// <summary>The chips a boss's blow throws off whatever the floor is made of where it lands. Cosmetic, main thread
/// only.</summary>
internal sealed class FloorChips(BlockDebrisSystem debris, ChunkManager chunks)
{
    private readonly ushort _stoneId = ContentRegistry.RequireBlock("stone").Id;

    /// <summary>Throws <paramref name="count"/> of them up from <paramref name="at"/>, <paramref name="above"/> blocks over
    /// the floor there.</summary>
    internal void Throw(Vector3 at, int count, float speed, float above = 0f)
    {
        var (x, y, z) = (at - new Vector3(0f, 0.5f, 0f)).BlockCell();
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || id == BlockType.Air) id = _stoneId;
        debris.Puff(at + new Vector3(0f, 0.15f + above, 0f), new Vector3(x, y, z), id, count, speed, JuiceConfig.GardenChipSize,
            Random.Shared, chunks.ColumnSource, new Vector3(0f, speed, 0f));
    }
}

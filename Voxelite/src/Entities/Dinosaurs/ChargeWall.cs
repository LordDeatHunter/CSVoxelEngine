using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Core;

namespace VoxelEngine.Entities.Dinosaurs;

/// <summary>
/// What stops a heavy dinosaur's charge: rock, or a trunk at its full thickness, standing as a wall at the height of its head
/// and not a ledge it steps up. GL-free.
/// </summary>
/// <param name="Ahead">How far before the body's middle the head meets it.</param>
/// <param name="Low">The lower of the two heights over the feet that must both be blocked.</param>
/// <param name="High">The higher one.</param>
/// <param name="HalfWidth">How far to either side of the middle it is met.</param>
public readonly record struct ChargeWall(float Ahead, float Low, float High, float HalfWidth)
{
    /// <summary>Whether a body whose feet are at <paramref name="feet"/> is about to run into such a wall along the unit
    /// <paramref name="direction"/>.</summary>
    public bool Stops(ChunkManager chunks, Vector3 feet, Vector3 direction)
    {
        var side = new Vector3(-direction.Z, 0f, direction.X) * HalfWidth;
        for (var across = -1; across <= 1; across++)
            for (var ahead = Ahead; ahead > 0.5f; ahead -= 0.9f)
                if (IsWall(chunks, feet + direction * ahead + side * across)) return true;
        return false;
    }

    private bool IsWall(ChunkManager chunks, Vector3 at) =>
        IsHard(chunks, at + new Vector3(0f, Low, 0f)) && IsHard(chunks, at + new Vector3(0f, High, 0f));

    private static bool IsHard(ChunkManager chunks, Vector3 at)
    {
        var (x, y, z) = at.BlockCell();
        return chunks.TryGetCell(x, y, z, out var id, out var state) && BlockType.HoldsFullFace(id, state)
               && (BlockType.IsTreeWood(id) || BlockType.ById[id] is { Sfx: "hit_rock" or "hit_metal" });
    }
}

using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Scenes;

/// <summary>Where a camera out of the player's head may stand: short of the first block in its way (the F5 rig and the
/// scenes ask the same rule).</summary>
internal static class CameraSight
{
    private const float ProbeStep = 0.175f;

    /// <summary>Whether a camera at <paramref name="point"/> would sit in a block; grass, water and whatever a body walks
    /// through do not count.</summary>
    internal static bool IsBlocked(Vector3 point, ChunkManager chunks)
    {
        var (x, y, z) = point.BlockCell();
        var id = chunks.GetBlockGlobal(x, y, z);
        return BlockType.IsSolid(id) && BlockType.MovementSpeedOf(id) <= 0f;
    }

    /// <summary>The share of <paramref name="offset"/> a camera may go out from <paramref name="origin"/>: all of it, or up
    /// to <paramref name="margin"/> blocks short of the first block in the way.</summary>
    internal static float ShareClear(Vector3 origin, Vector3 offset, float margin, ChunkManager chunks)
    {
        var length = offset.Length();
        var steps = Math.Max(1, (int)MathF.Ceiling(length / ProbeStep));
        for (var i = 1; i <= steps; i++)
            if (IsBlocked(origin + offset * (i / (float)steps), chunks))
                return Math.Max(0f, (i - 1) / (float)steps - margin / length);
        return 1f;
    }
}

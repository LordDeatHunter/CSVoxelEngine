using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Player.Scenes;

/// <summary>Where a camera out of the player's head may stand: short of the first block in its way (the F5 rig and the
/// scenes ask the same rule).</summary>
internal static class CameraSight
{
    private const float ProbeStep = 0.175f;

    // A view is tested over tens of blocks, so in longer steps
    private const float SightStep = 0.4f;

    /// <summary>Whether a camera at <paramref name="point"/> would sit in a block; grass, water and whatever a body walks
    /// through do not count, but a mire does: it is ground.</summary>
    internal static bool IsBlocked(Vector3 point, ChunkManager chunks)
    {
        var (x, y, z) = point.BlockCell();
        var id = chunks.GetBlockGlobal(x, y, z);
        return BlockType.IsSolid(id) && (BlockType.MovementSpeedOf(id) <= 0f || BlockType.MireOf(id) != null);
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

    /// <summary>Whether a camera at <paramref name="eye"/> has a clear view of <paramref name="point"/>. Unlike a body, it is
    /// stopped by leaves too, and by a chunk that is not loaded; <paramref name="glass"/> is a block it sees through.</summary>
    internal static bool Sees(Vector3 eye, Vector3 point, ChunkManager chunks, ushort glass = BlockType.Air)
    {
        var offset = point - eye;
        var steps = Math.Max(1, (int)MathF.Ceiling(offset.Length() / SightStep));
        for (var i = 0; i <= steps; i++)
        {
            var (x, y, z) = (eye + offset * (i / (float)steps)).BlockCell();
            if (!chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.IsSolid(id) && id != glass) return false;
        }
        return true;
    }
}

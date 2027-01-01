using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Mires;

/// <summary>
/// A body's hold in a mire, read from the live cells alone, so the client's prediction, the server and the mobs all ask the
/// same question. GL-free; main thread, like every read of the live chunk map. An unloaded cell is no mire.
/// </summary>
/// <param name="Profile">The mire it is in.</param>
/// <param name="Pace">The share of its walk it keeps (the block's <c>movementSpeed</c>).</param>
/// <param name="Depth">How far its feet are under the surface.</param>
public readonly record struct MireContact(MireProfile Profile, float Pace, float Depth)
{
    // Feet this little under a mire's top rest on the ground beside it
    private const float Skin = 0.01f;

    /// <summary>What a body of <paramref name="halfWidth"/> and <paramref name="height"/> standing at
    /// <paramref name="feet"/> is sunk in, the deepest over its footprint, or null when no mire holds it.</summary>
    public static MireContact? Of(Vector3 feet, float halfWidth, float height, ChunkManager chunks)
    {
        var min = new Vector3(feet.X - halfWidth, feet.Y + Skin, feet.Z - halfWidth);
        var max = new Vector3(feet.X + halfWidth, feet.Y + height, feet.Z + halfWidth);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        MireContact? deepest = null;
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        for (var y = maxY; y >= minY; y--)
        {
            var id = chunks.GetBlockGlobal(x, y, z);
            if (BlockType.MireOf(id) is not { } profile) continue;
            // The body's highest mire cell in this column; the surface may lie over its head
            var top = y + 1;
            while (y == maxY && BlockType.MireOf(chunks.GetBlockGlobal(x, top, z)) != null) top++;
            var depth = top - feet.Y;
            if (deepest is not { } known || depth > known.Depth)
                deepest = new MireContact(profile, BlockType.MovementSpeedOf(id), depth);
            break;
        }
        return deepest;
    }

    /// <summary>Whether <paramref name="point"/> (an eye, a mouth) is under a mire, and which block that is.</summary>
    public static bool Covers(Vector3 point, ChunkManager chunks, out ushort id)
    {
        var (x, y, z) = point.BlockCell();
        id = chunks.GetBlockGlobal(x, y, z);
        return BlockType.MireOf(id) != null;
    }
}

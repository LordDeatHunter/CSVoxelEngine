using System;
using System.Numerics;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Chunks;

/// <summary>
/// The GL-free, state-free axis sweep every loose body shares: item drops, primed blocks, falling
/// blocks, thrown projectiles, goblins, slimes and mining debris. A box, given by its center and
/// half extents, moves one axis at a time in <see cref="StepSize"/> steps and stops before the
/// first step that would overlap a solid cell. Solid, not merely non-air
/// (<c>BlockType.IsSolid</c>): a falling cube drops through fluids and fragile blocks, and a primed
/// cube falls through pebbles, like the player and the item drops do. Unloaded cells read as air.
/// A solid cell is the whole cell, except an openable block's (a door, a trapdoor;
/// <see cref="BlockType.Openable"/>), which is only its current panel boxes, so a body walks through an open
/// door and is stopped by a shut one, and tree wood's and a collidesByHitbox block's, which are their drawn
/// shape (a thin branch's node and tubes, a mold's slab), so a perched crow stands on the limb itself; a caller that must rest on whole cells (a falling cube, which turns
/// back into a block where it lands) passes <c>wholeCells</c> and keeps every solid cell full. A door that is
/// mid-swing, or that somebody still stands in (<see cref="ChunkManager.IsDoorPassable"/>), has no boxes at all. A mire
/// (<see cref="BlockType.MireOf"/>: quicksand) is solid to all but a body that <c>sinks</c>.
/// The player's body is not a solid box (<c>BodyCollision.BodyCollides</c>), so it keeps its own
/// sweep and shares only <see cref="StepSize"/> and <see cref="OffsetAxis"/>. Main thread.
/// </summary>
internal static class BoxSweep
{
    /// <summary>The length of one sweep step, in blocks.</summary>
    internal const float StepSize = 0.05f;

    /// <summary>Moves a box of <paramref name="halfExtents"/> from <paramref name="start"/> by <paramref name="delta"/> along <paramref name="axis"/> (0 X, 1 Y, 2 Z), stopping before the first colliding step; <paramref name="collided"/> reports whether one was hit.</summary>
    internal static Vector3 MoveOnAxis(Vector3 start, float delta, int axis, Vector3 halfExtents, ChunkManager chunks,
        out bool collided, bool wholeCells = false, bool sinks = false)
    {
        collided = false;
        if (MathF.Abs(delta) < float.Epsilon)
            return start;

        var position = start;
        var remaining = delta;

        while (MathF.Abs(remaining) > float.Epsilon)
        {
            var step = MathUtils.ClampStep(remaining, StepSize);
            var candidate = OffsetAxis(position, axis, step);

            if (IsColliding(candidate, halfExtents, chunks, wholeCells, sinks))
            {
                collided = true;
                break;
            }

            position = candidate;
            remaining -= step;
        }

        return position;
    }

    /// <summary>
    /// Moves a mob body by <paramref name="movement"/>: X, Z, then Y when falling or level, but Y first
    /// when rising, so a body hopping up a one-block step clears the block at its feet before it
    /// moves sideways instead of hitting the step's face at foot level. Reports each axis's hit.
    /// </summary>
    internal static Vector3 MoveBody(Vector3 start, Vector3 movement, Vector3 halfExtents, ChunkManager chunks,
        out bool hitX, out bool hitZ, out bool hitY, bool sinks = false)
    {
        var position = start;
        hitY = false;
        var rising = movement.Y > 0f;
        if (rising) position = MoveOnAxis(position, movement.Y, 1, halfExtents, chunks, out hitY, sinks: sinks);

        position = MoveOnAxis(position, movement.X, 0, halfExtents, chunks, out hitX, sinks: sinks);
        position = MoveOnAxis(position, movement.Z, 2, halfExtents, chunks, out hitZ, sinks: sinks);
        if (!rising) position = MoveOnAxis(position, movement.Y, 1, halfExtents, chunks, out hitY, sinks: sinks);
        return position;
    }

    /// <summary>The vector with <paramref name="delta"/> added to one axis (0 X, 1 Y, 2 Z).</summary>
    internal static Vector3 OffsetAxis(Vector3 value, int axis, float delta)
    {
        return axis switch
        {
            0 => new Vector3(value.X + delta, value.Y, value.Z),
            1 => new Vector3(value.X, value.Y + delta, value.Z),
            2 => new Vector3(value.X, value.Y, value.Z + delta),
            _ => value
        };
    }

    /// <summary>Whether a box of <paramref name="halfExtents"/> centered at <paramref name="center"/> overlaps a
    /// solid cell, or the panel of an openable one (the whole cell with <paramref name="wholeCells"/>).</summary>
    internal static bool IsColliding(Vector3 center, Vector3 halfExtents, ChunkManager chunks, bool wholeCells = false,
        bool sinks = false)
    {
        var min = center - halfExtents;
        var max = center + halfExtents;
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);

        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        for (var z = minZ; z <= maxZ; z++)
        {
            // Solid, not merely non-air: see the class summary
            var id = chunks.GetBlockGlobal(x, y, z);
            if (!BlockType.IsSolid(id)) continue;
            if (wholeCells) return true;
            if (sinks && BlockType.MireOf(id) != null) continue;
            if (BlockType.OpenableById[id])
            {
                if (!chunks.IsDoorPassable(x, y, z) && TreeWoodShape.OverlapsShape(id, chunks, x, y, z, min, max))
                    return true;
                continue;
            }
            // Tree wood and a collidesByHitbox block collide with their drawn shape, as the player's body does
            // (BodyCollision.BodyCollides), so a crow stands on a thin branch's top, not on its cell's
            if (!BlockType.IsTreeWood(id) && !BlockType.CollidesByHitboxOf(id)) return true;
            if (TreeWoodShape.OverlapsShape(id, chunks, x, y, z, min, max)) return true;
        }

        return false;
    }
}

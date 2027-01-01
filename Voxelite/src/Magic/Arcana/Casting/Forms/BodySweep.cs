using System;
using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>One short move of a flying body's box through the cells, by the sweep every thrown thing uses
/// (<see cref="BoxSweep"/>), reporting the solid cell that stopped it.</summary>
internal static class BodySweep
{
    /// <summary>
    /// Moves <paramref name="position"/> by <paramref name="movement"/> (at most a block) as a box of
    /// <paramref name="half"/>. False, with the <paramref name="cell"/> it ran into, when a solid cell stopped it.
    /// </summary>
    public static bool Move(ref Vector3 position, Vector3 movement, float half, ChunkManager chunks, out Vector3 cell) =>
        Move(ref position, movement, half, chunks, out cell, out _);

    /// <summary>
    /// <see cref="Move(ref Vector3, Vector3, float, ChunkManager, out Vector3)"/>, also reporting the unit
    /// <paramref name="normal"/> of the face it ran into (zero when nothing stopped it), which a bouncing body glances
    /// off.
    /// </summary>
    public static bool Move(ref Vector3 position, Vector3 movement, float half, ChunkManager chunks, out Vector3 cell,
        out Vector3 normal)
    {
        var box = new Vector3(half);
        var next = BoxSweep.MoveOnAxis(position, movement.X, 0, box, chunks, out var hitX);
        next = BoxSweep.MoveOnAxis(next, movement.Z, 2, box, chunks, out var hitZ);
        next = BoxSweep.MoveOnAxis(next, movement.Y, 1, box, chunks, out var hitY);
        position = next;
        cell = default;
        normal = default;
        if (!hitX && !hitY && !hitZ) return true;
        var axis = hitY ? 1 : hitX ? 0 : 2;
        var sign = MathF.Sign(axis == 1 ? movement.Y : axis == 0 ? movement.X : movement.Z);
        normal = axis switch
        {
            0 => new Vector3(-sign, 0f, 0f),
            1 => new Vector3(0f, -sign, 0f),
            _ => new Vector3(0f, 0f, -sign),
        };
        var probe = BoxSweep.OffsetAxis(position, axis, sign * (half + BoxSweep.StepSize));
        cell = new Vector3(MathF.Floor(probe.X), MathF.Floor(probe.Y), MathF.Floor(probe.Z));
        return false;
    }
}

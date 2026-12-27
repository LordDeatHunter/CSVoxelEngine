using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Player;

namespace VoxelEngine.Simulation.Doors;

/// <summary>
/// Eases the bodies that stand where a swinging door will come to rest (<see cref="DoorSwingShape.RestingBox"/>) out of
/// that place, the shortest free way, over the swing; the turning panel itself passes through everybody. The local player
/// is moved on the side that owns its position (singleplayer and every client), the mobs and the item drops on the side that
/// simulates them. A body with no free side stays where it is, and the door lets it walk out
/// (<see cref="DoorSwings.Release"/>).
/// </summary>
internal static class DoorPush
{
    // How far clear of the panel a body is put
    private const float Clearance = 0.002f;

    /// <summary>Moves the local player out of the resting place of every swinging door. Never while flying.</summary>
    internal static void PushPlayer(IReadOnlyList<DoorSwing> swings, Camera camera, ChunkManager chunks)
    {
        if (camera.IsFlying) return;
        foreach (var swing in swings)
        {
            var (min, max) = (BodyCollision.BodyMin(camera.Position), BodyCollision.BodyMax(camera.Position));
            foreach (var exit in ExitsOf(swing, min, max))
            {
                if (BodyCollision.BoxCollides(min + exit, max + exit, chunks)) continue;
                camera.SetPosition(camera.Position + StepOf(swing, exit));
                break;
            }
        }
    }

    /// <summary>Moves the mobs and the item drops out of the resting place of every swinging door.</summary>
    internal static void PushBodies(IReadOnlyList<DoorSwing> swings, IReadOnlyList<Mob> mobs,
        IReadOnlyList<ItemDrop> drops, ChunkManager chunks)
    {
        foreach (var swing in swings)
        {
            foreach (var mob in mobs)
                if (!mob.IsDying && TryStep(swing, mob.Position,
                        new Vector3(mob.BodyHalfExtent, mob.BodyHalfHeight, mob.BodyHalfExtent), chunks, out var step))
                    mob.Nudge(step, chunks);

            foreach (var drop in drops)
                if (TryStep(swing, drop.Position, new Vector3(ItemDrop.HalfExtent), chunks, out var step))
                    drop.Nudge(step, chunks);
        }
    }

    /// <summary>This tick's move of a loose body (<paramref name="center"/>, <paramref name="half"/>) out of the place
    /// <paramref name="swing"/> will rest in; false when it is not there or has no free way out.</summary>
    internal static bool TryStep(in DoorSwing swing, Vector3 center, Vector3 half, ChunkManager chunks, out Vector3 step)
    {
        step = default;
        foreach (var exit in ExitsOf(swing, center - half, center + half))
        {
            if (BoxSweep.IsColliding(center + exit, half, chunks)) continue;
            step = StepOf(swing, exit);
            return true;
        }
        return false;
    }

    // The horizontal moves that carry the box clear of the door's resting place, the shortest first; none when it is not in it
    private static Vector3[] ExitsOf(in DoorSwing swing, Vector3 min, Vector3 max)
    {
        var (doorMin, doorMax) = DoorSwingShape.RestingBox(swing);
        if (max.X <= doorMin.X || min.X >= doorMax.X || max.Y <= doorMin.Y || min.Y >= doorMax.Y
            || max.Z <= doorMin.Z || min.Z >= doorMax.Z)
            return [];
        Vector3[] exits =
        [
            new(doorMin.X - max.X - Clearance, 0f, 0f), new(doorMax.X - min.X + Clearance, 0f, 0f),
            new(0f, 0f, doorMin.Z - max.Z - Clearance), new(0f, 0f, doorMax.Z - min.Z + Clearance),
        ];
        Array.Sort(exits, static (a, b) => a.LengthSquared().CompareTo(b.LengthSquared()));
        return exits;
    }

    // A little at a time while the door turns, and all that is left as it arrives
    private static Vector3 StepOf(in DoorSwing swing, Vector3 exit)
    {
        var length = exit.Length();
        return swing.Done || length <= DoorConfig.MaxPushBlocks ? exit : exit * (DoorConfig.MaxPushBlocks / length);
    }
}

using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Player;

/// <summary>
/// The rule by which a player's body stands on a mob (<see cref="Mob.IsPlatform"/>: a sky jellyfish's bell), GL-free
/// and state-free. A platform is one-way: only the top of the mob's body box holds a body, and only one that came
/// down onto it, so a body still walks and jumps through the mob from the side and from below.
/// <see cref="PlayerPhysics"/> rides the platform <see cref="Catch"/> names (carried along with it, grounded, its
/// landing cushioned), and the server, which never simulates a body, reads <see cref="Supports"/> for the eye a
/// client reports. Main thread only.
/// </summary>
public static class MobPlatforms
{
    /// <summary>The height of the surface a body stands on: the top of <paramref name="mob"/>'s body box.</summary>
    public static float TopOf(Mob mob) => mob.Position.Y + mob.BodyHalfHeight;

    /// <summary>Whether the footprint of a body whose eye is at <paramref name="eye"/> overlaps the top of
    /// <paramref name="mob"/>, widened by <paramref name="slack"/> blocks on every side.</summary>
    public static bool Over(Vector3 eye, Mob mob, float slack = 0f)
    {
        var reach = mob.BodyHalfExtent + PlayerPhysics.PlayerRadius + slack;
        return MathF.Abs(eye.X - mob.Position.X) < reach && MathF.Abs(eye.Z - mob.Position.Z) < reach;
    }

    /// <summary>
    /// The platform that holds a body this frame, or null: the highest of <paramref name="mobs"/> whose top lies
    /// under the body's footprint and that the body came down onto. The body's feet were at
    /// <paramref name="feetBefore"/> when the frame began and are now under the eye <paramref name="eye"/>, moving
    /// at <paramref name="verticalVelocity"/>. It is caught unless it moves upward faster than the platform does (a
    /// jump leaves it), when its feet began the frame no deeper than <see cref="PlayerConfig.PlatformCatchBlocks"/> under the
    /// top (plus what the platform itself rose), and they have reached the top; the platform it already rode
    /// (<paramref name="riding"/>) keeps it while its feet are within <see cref="PlayerConfig.PlatformStickBlocks"/>
    /// above the top, so a sinking platform never drops it for a frame.
    /// </summary>
    public static Mob? Catch(IReadOnlyList<Mob> mobs, Vector3 eye, float feetBefore, float verticalVelocity,
        Mob? riding, float deltaTime)
    {
        var feet = eye.Y - Camera.EyeHeight;
        Mob? caught = null;
        var caughtTop = float.NegativeInfinity;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (!mob.IsPlatform || !Over(eye, mob)) continue;

            // Only a body on its way up leaves it: one falling slower than the platform sinks (the first frames
            // after it came to rest there) is still its rider
            var rise = mob.Velocity.Y;
            if (verticalVelocity > MathF.Max(rise, 0f)) continue;

            var top = TopOf(mob);
            if (feetBefore < top - PlayerConfig.PlatformCatchBlocks - MathF.Max(0f, rise) * deltaTime) continue;
            if (feet > top + (ReferenceEquals(mob, riding) ? PlayerConfig.PlatformStickBlocks : 0f)) continue;
            if (top <= caughtTop) continue;

            caught = mob;
            caughtTop = top;
        }
        return caught;
    }

    /// <summary>
    /// Whether one of <paramref name="mobs"/> may be holding a body whose eye is at <paramref name="eye"/>: its
    /// feet within <see cref="NetworkConfig.NetPlatformReachBlocks"/> of a platform's top, its footprint over it
    /// with <see cref="NetworkConfig.NetPlatformSlackBlocks"/> to spare. Wide on purpose: the server compares a
    /// client's reported eye with its own mob, which the client saw a moment earlier and elsewhere.
    /// </summary>
    public static bool Supports(IReadOnlyList<Mob> mobs, Vector3 eye) => Under(mobs, eye) != null;

    /// <summary>The platform of <paramref name="mobs"/> that may be holding a body whose eye is at
    /// <paramref name="eye"/> (as <see cref="Supports"/> judges it), or null.</summary>
    public static Mob? Under(IReadOnlyList<Mob> mobs, Vector3 eye)
    {
        var feet = eye.Y - Camera.EyeHeight;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsPlatform && Over(eye, mob, NetworkConfig.NetPlatformSlackBlocks)
                               && MathF.Abs(feet - TopOf(mob)) <= NetworkConfig.NetPlatformReachBlocks)
                return mob;
        }
        return null;
    }
}

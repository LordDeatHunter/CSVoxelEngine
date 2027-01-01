using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forces;

/// <summary>
/// What a form that has a will of its own goes after (the <c>seek</c> trait, a maw, a spirit): the nearest mob a spell
/// may hit, preferring one that attacks players, and the turn toward it. Never a mob a player keeps (a tamed
/// animal) and never a player. GL-free and deterministic.
/// </summary>
internal static class Seeking
{
    /// <summary>
    /// The nearest mob within <paramref name="reach"/> of <paramref name="from"/> that is not <paramref name="ignore"/>,
    /// a hostile one before any other; when <paramref name="ahead"/> is not zero, only one within
    /// <see cref="FieldTraitsConfig.SeekConeCos"/> of that unit direction. Null when there is none.
    /// </summary>
    public static Mob? Nearest(IReadOnlyList<Mob> mobs, Vector3 from, float reach, Vector3 ahead = default,
        Mob? ignore = null, bool hostileOnly = false)
    {
        Mob? best = null;
        var bestScore = float.MaxValue;
        var reachSquared = reach * reach;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob == ignore || !SpellGrip.CanTouch(mob) || mob.IsKept) continue;
            var hostile = mob.Type.Attitude == EntityAttitude.Hostile;
            if (hostileOnly && !hostile) continue;
            var to = mob.Position - from;
            var distanceSquared = to.LengthSquared();
            if (distanceSquared > reachSquared) continue;
            if (ahead != default && distanceSquared > 1e-4f
                && Vector3.Dot(to / MathF.Sqrt(distanceSquared), ahead) < FieldTraitsConfig.SeekConeCos) continue;
            // A hostile mob always comes before a neutral one
            var score = distanceSquared + (hostile ? 0f : reachSquared * 4f);
            if (score >= bestScore) continue;
            bestScore = score;
            best = mob;
        }
        return best;
    }

    /// <summary>
    /// The unit direction <paramref name="current"/> turned toward <paramref name="desired"/> by at most
    /// <paramref name="maxRadians"/>; the desired direction itself once it is within that.
    /// </summary>
    public static Vector3 Turn(Vector3 current, Vector3 desired, float maxRadians)
    {
        if (desired.LengthSquared() < 1e-8f) return current;
        desired = Vector3.Normalize(desired);
        if (current.LengthSquared() < 1e-8f) return desired;
        current = Vector3.Normalize(current);
        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(current, desired), -1f, 1f));
        if (angle <= maxRadians || angle < 1e-4f) return desired;
        var axis = Vector3.Cross(current, desired);
        // Straight back: any axis across the way will do
        if (axis.LengthSquared() < 1e-8f) axis = MathF.Abs(current.Y) < 0.9f ? Vector3.Cross(current, Vector3.UnitY) : Vector3.UnitX;
        return Vector3.Normalize(Vector3.Transform(current, Quaternion.CreateFromAxisAngle(Vector3.Normalize(axis), maxRadians)));
    }
}

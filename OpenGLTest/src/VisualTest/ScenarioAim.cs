using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.VisualTest;

/// <summary>
/// A scenario's <c>aim</c> step: the look that points an eye at the nearest living mob (of one kind, when the step
/// names an <c>entity</c>), so a scripted fight can swing and shoot at a mob that moves. GL-free.
/// </summary>
internal static class ScenarioAim
{
    /// <summary>The yaw and pitch, in degrees as <see cref="Vector3Utils.FromYawPitch"/> reads them, that look from
    /// <paramref name="eye"/> at the body center of the nearest living mob in <paramref name="mobs"/> whose entity name
    /// is <paramref name="entity"/> (any mob when null). False with no such mob.</summary>
    public static bool TryLookAt(Vector3 eye, IReadOnlyList<Mob> mobs, string? entity, out float yaw, out float pitch)
    {
        yaw = pitch = 0f;
        if (Nearest(eye, mobs, entity, perched: false) is not { } nearest || Vector3.DistanceSquared(nearest.Position, eye) < 1e-6f)
            return false;

        var to = Vector3.Normalize(nearest.Position - eye);
        yaw = MathUtils.ToDegrees(MathF.Atan2(to.Z, to.X));
        pitch = MathUtils.ToDegrees(MathF.Asin(Math.Clamp(to.Y, -1f, 1f)));
        return true;
    }

    /// <summary>Where a <c>watch</c> step stands the eye: <paramref name="distance"/> blocks off the nearest living mob (of the
    /// named kind; only one that sits with <paramref name="perched"/>), so that the view along the given yaw and pitch has it in
    /// the middle. Null with no such mob.</summary>
    public static Vector3? StandOff(Vector3 eye, IReadOnlyList<Mob> mobs, string? entity, bool perched, float yaw, float pitch,
        float distance) =>
        Nearest(eye, mobs, entity, perched) is { } mob
            ? mob.Position - Vector3Utils.FromYawPitch(yaw, pitch) * distance
            : null;

    private static Mob? Nearest(Vector3 eye, IReadOnlyList<Mob> mobs, string? entity, bool perched)
    {
        Mob? nearest = null;
        var best = float.MaxValue;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDead || mob.IsDying || (perched && mob is not FlyingAnimal { IsPerched: true, IsGrounded: true })) continue;
            if (entity != null && !string.Equals(mob.Type.Name, entity, StringComparison.OrdinalIgnoreCase)) continue;
            var distance = Vector3.DistanceSquared(mob.Position, eye);
            if (distance >= best) continue;
            best = distance;
            nearest = mob;
        }
        return nearest;
    }
}

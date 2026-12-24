using System;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forces;

/// <summary>
/// How a spell takes hold of a mob's body (a singularity's pull, a slam's lift and throw, a pull, a lift), and the one
/// rule of who resists it: a boss, a miniboss (their data's <c>miniboss</c> flag) and any body taller than
/// <see cref="FieldFormsConfig.GripMaxBodyHeight"/> is not held, lifted, pulled or thrown; it only takes
/// <see cref="FieldFormsConfig.ResistedShare"/> of a pull sideways. Authoritative only.
/// </summary>
internal static class SpellGrip
{
    /// <summary>Whether <paramref name="mob"/> resists being held, lifted, pulled or thrown.</summary>
    public static bool Resists(Mob mob) =>
        mob.IsBoss || mob.Type.IsMiniboss || mob.BodyHalfHeight * 2f > FieldFormsConfig.GripMaxBodyHeight;

    /// <summary>Whether a spell may take hold of <paramref name="mob"/> at all: alive and not a passing critter.</summary>
    public static bool CanTouch(Mob mob) => !mob.IsDead && !mob.IsDying && !mob.IsAmbient;

    /// <summary>
    /// Draws <paramref name="mob"/> toward <paramref name="point"/> at <paramref name="speed"/> blocks a second, in all
    /// three axes, stopping short of the point instead of overshooting it; a resisting mob slides a share of it on the
    /// ground only.
    /// </summary>
    public static void Draw(Mob mob, Vector3 point, float speed)
    {
        var to = point - mob.Position;
        var distance = to.Length();
        if (distance < 0.15f || speed <= 0f) return;
        var along = to / distance;
        if (Resists(mob))
        {
            mob.Shove(along with { Y = 0f }, speed * FieldFormsConfig.ResistedShare);
            return;
        }
        // Never faster than what reaches the point in a tenth of a second, so the pull settles rather than orbits
        mob.Impel(along * MathF.Min(speed, distance * 10f));
    }

    /// <summary>Sets <paramref name="mob"/>'s vertical speed to <paramref name="upward"/> (negative throws it down),
    /// keeping its own way along the ground; a resisting mob keeps its feet. Returns whether it took hold.</summary>
    public static bool Lift(Mob mob, float upward)
    {
        if (Resists(mob)) return false;
        mob.Impel(mob.Velocity with { Y = upward });
        return true;
    }
}

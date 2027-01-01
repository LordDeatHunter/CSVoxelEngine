using System;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forces;

/// <summary>
/// The way of a phasing spell (<see cref="FormTuning.Phase"/>) through blocks: it walks a straight segment in short
/// steps, ignoring every block, stops at the first mob a spell may hit, and shatters on its way the glass and ice the
/// world generated (<see cref="FormWorld.Shatter"/>). Authoritative only.
/// </summary>
internal static class PhaseRay
{
    private const float Step = 0.25f;

    /// <summary>
    /// Walks from <paramref name="from"/> along the unit <paramref name="direction"/> for <paramref name="length"/>
    /// blocks: the first mob met (null for none) and where the walk ended (at that mob, or the far end).
    /// </summary>
    public static Mob? Walk(FormWorld world, Vector3 from, Vector3 direction, float length, out Vector3 end, Mob? ignore = null)
    {
        var steps = Math.Max(1, (int)MathF.Ceiling(length / Step));
        for (var i = 1; i <= steps; i++)
        {
            var at = from + direction * MathF.Min(length, i * Step);
            if (world.Shatters(at)) world.Shatter(at);
            if (ThrownProjectile.FindMobHit(at, SpellConfig.ProjectileHalfExtent, world.Mobs, ignore) is not { } mob) continue;
            end = at;
            return mob;
        }
        end = from + direction * length;
        return null;
    }

    /// <summary>
    /// Where a field form of <paramref name="cast"/> (a bubble, a slam) is set down: the crosshair's spot, or for a
    /// phasing spell the first mob behind the blocks the look meets within the reach (its feet), when there is one.
    /// </summary>
    public static Vector3 TargetOf(FormCast cast)
    {
        if (cast.Traits.Tuning.Phase <= 0) return cast.Target;
        var mob = Walk(cast.World, cast.Caster.Eye, cast.Caster.Forward, cast.Reading.Reach, out _);
        return mob?.Position ?? cast.Target;
    }
}

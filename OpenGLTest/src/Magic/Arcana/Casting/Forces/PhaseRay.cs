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
}

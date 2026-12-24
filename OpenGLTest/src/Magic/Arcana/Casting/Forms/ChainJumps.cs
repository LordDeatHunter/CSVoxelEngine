using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// How lightning jumps on from what it struck, shared by storm's form and the <c>chain</c> trait: to the nearest mob
/// in reach that it has not struck yet and that nothing solid hides, each jump dealing
/// <see cref="FormFlightConfig.ChainFalloff"/> of the last. A jump reaches
/// <see cref="FormFlightConfig.ChainConductFactor"/> times as far out of or into something that conducts: water, a
/// wet mob (<see cref="WetMobs"/>), a mob with metal stuck in it (<see cref="StuckMetal"/>), and a mob with metal in
/// it is preferred over a nearer one. A phasing spell jumps through blocks. Every jump is drawn as an
/// <see cref="ArcBody"/>.
/// </summary>
internal static class ChainJumps
{
    // Set while a chain is jumping on this thread: the hits it deals must not start chains of their own
    [ThreadStatic] private static bool _jumping;

    /// <summary>Whether a chain is jumping right now, so the hits being dealt are its own.</summary>
    public static bool Jumping => _jumping;

    /// <summary>Whether <paramref name="mob"/> carries lightning further: it is wet, stands in water or has metal in it.</summary>
    public static bool Conducts(FormWorld world, Mob mob) =>
        world.Wet.IsWet(mob, world.Now) || StuckMetal.Has(mob) || world.InFluid(mob.Position);

    /// <summary>
    /// Runs <paramref name="strike"/> (the first hit of a chain) with the chain marked as jumping, then jumps on from
    /// <paramref name="from"/> up to <paramref name="jumps"/> times, <paramref name="reach"/> blocks each, starting at
    /// <paramref name="damage"/> times the falloff. <paramref name="struck"/> is the mob the chain starts on (never
    /// jumped back to) and <paramref name="conducts"/> whether the starting point does. Returns the jumps made.
    /// </summary>
    public static int Run(FormCast cast, Vector3 from, Mob? struck, bool conducts, int jumps, float reach, float damage,
        Action? strike = null)
    {
        if (_jumping) return 0;
        _jumping = true;
        try
        {
            strike?.Invoke();
            var world = cast.World;
            var seen = new HashSet<Mob>();
            if (struck != null) seen.Add(struck);
            var made = 0;
            for (; made < jumps; made++)
            {
                if (Next(world, from, conducts, reach, seen, cast.Traits.Tuning.Phase > 0) is not { } next) break;
                seen.Add(next);
                damage *= FormFlightConfig.ChainFalloff;
                var to = next.SightOrigin;
                world.Launch(new ArcBody(cast, from, to));
                world.Hit(cast, next, damage, from, Vector3.Normalize(to - from));
                from = to;
                conducts = Conducts(world, next);
            }
            return made;
        }
        finally
        {
            _jumping = false;
        }
    }

    /// <summary>How far a jump of <paramref name="reach"/> gets when either end conducts.</summary>
    public static float ReachOf(float reach, bool conducts) => conducts ? reach * FormFlightConfig.ChainConductFactor : reach;

    // The mob the lightning is drawn to next: in reach, in sight (or behind blocks for a phasing spell), nearest, a
    // metal-stuck one counting as nearer
    private static Mob? Next(FormWorld world, Vector3 from, bool conducts, float reach, HashSet<Mob> seen, bool phases)
    {
        Mob? best = null;
        var bestScore = float.MaxValue;
        for (var i = 0; i < world.Mobs.Count; i++)
        {
            var mob = world.Mobs[i];
            if (!FormTargets.IsTarget(mob) || seen.Contains(mob)) continue;
            var distance = Vector3.Distance(from, mob.SightOrigin);
            if (distance > ReachOf(reach, conducts || Conducts(world, mob))) continue;
            var score = StuckMetal.Has(mob) ? distance / FormFlightConfig.ChainConductFactor : distance;
            if (score >= bestScore || (!phases && !world.ClearWay(from, mob.SightOrigin))) continue;
            best = mob;
            bestScore = score;
        }
        return best;
    }
}

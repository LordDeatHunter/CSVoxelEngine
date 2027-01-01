using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;

namespace VoxelEngine.Simulation.Swarms;

/// <summary>What a swarm goes for. Players are never prey, whoever called it: it only ever looks among the mobs.</summary>
internal static class SwarmPrey
{
    /// <summary>
    /// Whether a swarm may bite <paramref name="mob"/>: anything hostile that is up and can be hit, and besides only the one
    /// its caller's own weapon hit (<paramref name="struck"/>): a peaceful animal, a sleeper, a dummy. A tamed animal never.
    /// </summary>
    internal static bool Allows(Mob mob, Mob? struck)
    {
        if (mob.IsDead || mob.IsDying || mob.IsAmbient || mob is Animal { IsTamed: true }) return false;
        if (ReferenceEquals(mob, struck)) return true;
        return mob.Type.Attitude == EntityAttitude.Hostile && !mob.IsFixture && !mob.IsConcealed
               && mob is not RiggedMob { IsDormant: true };
    }

    /// <summary>The nearest mob a swarm may bite within <see cref="SwarmConfig.HuntRadius"/> of <paramref name="from"/> with
    /// no wall between, or null.</summary>
    internal static Mob? Nearest(IReadOnlyList<Mob> mobs, Vector3 from, Mob? struck, ChunkManager chunks)
    {
        Mob? best = null;
        var reach = SwarmConfig.HuntRadius * SwarmConfig.HuntRadius;
        foreach (var mob in mobs)
        {
            if (!Allows(mob, struck) || mob.AimPointFrom(from) is not { } at) continue;
            var distance = Vector3.DistanceSquared(from, at);
            if (distance >= reach || Interaction.BlockRaycaster.SegmentHitsBlock(from, at, chunks)) continue;
            (best, reach) = (mob, distance);
        }
        return best;
    }
}

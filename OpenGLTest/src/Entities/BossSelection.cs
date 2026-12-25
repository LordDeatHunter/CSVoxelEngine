using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Entities;

/// <summary>GL-free pick of the boss a viewer's boss bar shows and whose music they hear: the nearest living one.</summary>
public static class BossSelection
{
    /// <summary>The bar state of the boss nearest <paramref name="from"/> among <paramref name="mobs"/>, or null
    /// when none is a living boss. A dead or dying boss never counts, nor one farther than its
    /// <see cref="Mob.BossBarRange"/>.</summary>
    public static BossBarState? Nearest(IReadOnlyList<Mob> mobs, Vector3 from)
    {
        var best = Pick(mobs, from, static mob => mob.IsBoss);
        return best == null
            ? null
            : new BossBarState(best.Type.DisplayName, System.Math.Clamp(best.Health / (float)best.MaxHealth, 0f, 1f),
                best.BossBarParts);
    }

    /// <summary>The music of the mob with any (<see cref="EntityType.Music"/>) nearest <paramref name="from"/>, one in its
    /// fight before one that still sleeps, and whether it fights; null when none is within its
    /// <see cref="Mob.BossBarRange"/>.</summary>
    public static (string Track, bool Fighting)? MusicNear(IReadOnlyList<Mob> mobs, Vector3 from)
    {
        var fighting = Pick(mobs, from, static mob => mob.Type.Music != null && mob.IsBoss);
        var best = fighting ?? Pick(mobs, from, static mob => mob.Type.Music != null);
        return best == null ? null : (best.Type.Music!, fighting != null);
    }

    private static Mob? Pick(IReadOnlyList<Mob> mobs, Vector3 from, System.Func<Mob, bool> counts)
    {
        Mob? best = null;
        var bestDistance = float.MaxValue;
        foreach (var mob in mobs)
        {
            if (mob.IsDead || mob.IsDying || !counts(mob))
                continue;
            var distance = Vector3.DistanceSquared(mob.Position, from);
            if (distance >= bestDistance)
                continue;
            var range = mob.BossBarRange;
            if (float.IsFinite(range) && distance > range * range)
                continue;
            best = mob;
            bestDistance = distance;
        }
        return best;
    }
}

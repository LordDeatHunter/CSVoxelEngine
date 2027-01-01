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
        var best = Shown(mobs, from);
        return best == null
            ? null
            : new BossBarState(best.Type.DisplayName, System.Math.Clamp(best.Health / (float)best.MaxHealth, 0f, 1f),
                best.BossBarParts, best);
    }

    /// <summary>The boss whose bar <see cref="Nearest"/> draws for a viewer at <paramref name="from"/>, or null. The
    /// bar is all a screen says of it: it takes no look-at label and no row of hearts.</summary>
    public static Mob? Shown(IReadOnlyList<Mob> mobs, Vector3 from) => Pick(mobs, from, static mob => mob.IsBoss);

    /// <summary>The music (<see cref="EntityType.Music"/>) of the nearest boss that fights within its
    /// <see cref="Mob.BossBarRange"/> of <paramref name="from"/>; without one, that of the nearest living mob with any, at any
    /// distance and not fighting, so its track can be made ready before its bar shows (a seated pharaoh's range is
    /// zero). Null when no mob has music.</summary>
    public static (string Track, bool Fighting)? MusicNear(IReadOnlyList<Mob> mobs, Vector3 from)
    {
        var fighting = Pick(mobs, from, static mob => mob.Type.Music != null && mob.IsBoss);
        var best = fighting ?? Pick(mobs, from, static mob => mob.Type.Music != null, anywhere: true);
        return best == null ? null : (best.Type.Music!, fighting != null);
    }

    private static Mob? Pick(IReadOnlyList<Mob> mobs, Vector3 from, System.Func<Mob, bool> counts,
        bool anywhere = false)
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
            if (!anywhere && float.IsFinite(range) && distance > range * range)
                continue;
            best = mob;
            bestDistance = distance;
        }
        return best;
    }
}

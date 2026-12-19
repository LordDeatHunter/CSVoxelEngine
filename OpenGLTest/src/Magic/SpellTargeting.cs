using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic;

/// <summary>Which mobs an area spell reaches, GL-free and pure: the rule an aura, a burst, a chain and a payload's aim share.</summary>
internal static class SpellTargeting
{
    /// <summary>
    /// The living mobs whose position lies within <paramref name="radius"/> blocks of <paramref name="point"/>,
    /// nearest first, without <paramref name="ignore"/> and at most <paramref name="max"/> of them. A new list
    /// each call, since the callers nest (a burst inside an aura's hit).
    /// </summary>
    public static List<Mob> Within(IReadOnlyList<Mob>? mobs, Vector3 point, float radius, Mob? ignore = null,
        int max = int.MaxValue)
    {
        var found = new List<Mob>();
        if (mobs == null || max <= 0) return found;

        var radiusSquared = radius * radius;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDead || mob.IsDying || mob.IsAmbient || mob == ignore) continue;
            if (Vector3.DistanceSquared(mob.Position, point) <= radiusSquared) found.Add(mob);
        }
        found.Sort((a, b) =>
            Vector3.DistanceSquared(a.Position, point).CompareTo(Vector3.DistanceSquared(b.Position, point)));
        if (found.Count > max) found.RemoveRange(max, found.Count - max);
        return found;
    }
}

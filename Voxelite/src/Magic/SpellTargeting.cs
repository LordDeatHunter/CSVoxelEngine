using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic;

/// <summary>Which mobs an area spell reaches, GL-free and pure: the rule every form and trait that reaches around a point shares.</summary>
internal static class SpellTargeting
{
    /// <summary>
    /// The living mobs whose position lies within <paramref name="radius"/> blocks of <paramref name="point"/>,
    /// nearest first, without <paramref name="ignore"/>. A new list each call, since the callers nest (a trait's
    /// chain inside a form's hit).
    /// </summary>
    public static List<Mob> Within(IReadOnlyList<Mob>? mobs, Vector3 point, float radius, Mob? ignore = null)
    {
        var found = new List<Mob>();
        if (mobs == null) return found;

        var radiusSquared = radius * radius;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (mob.IsDead || mob.IsDying || mob.IsAmbient || mob == ignore) continue;
            if (Vector3.DistanceSquared(mob.Position, point) <= radiusSquared) found.Add(mob);
        }
        found.Sort((a, b) =>
            Vector3.DistanceSquared(a.Position, point).CompareTo(Vector3.DistanceSquared(b.Position, point)));
        return found;
    }
}

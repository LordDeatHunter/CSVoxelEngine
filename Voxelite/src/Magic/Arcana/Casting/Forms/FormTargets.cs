using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>Which mobs a form's body can touch: the living, non-ambient ones, by their own hit boxes.</summary>
internal static class FormTargets
{
    /// <summary>Whether a spell can hit <paramref name="mob"/> at all.</summary>
    public static bool IsTarget(Mob mob) => !mob.IsDead && !mob.IsDying && !mob.IsAmbient;

    /// <summary>The first mob whose body overlaps the box of <paramref name="halfExtent"/> around
    /// <paramref name="center"/> and that is not in <paramref name="except"/>; null for none.</summary>
    public static Mob? FirstIn(IReadOnlyList<Mob> mobs, Vector3 center, float halfExtent, HashSet<Mob>? except = null)
    {
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (IsTarget(mob) && except?.Contains(mob) != true && mob.OverlapsBox(center, halfExtent)) return mob;
        }
        return null;
    }

    /// <summary>The flat unit direction of <paramref name="direction"/>; <paramref name="fallback"/> for one that
    /// points straight up or down.</summary>
    public static Vector3 Flat(Vector3 direction, Vector3 fallback)
    {
        var flat = new Vector3(direction.X, 0f, direction.Z);
        return flat.LengthSquared() > 1e-6f ? Vector3.Normalize(flat) : fallback;
    }

    /// <summary>Throws <paramref name="mob"/> along <paramref name="direction"/> at <paramref name="speed"/>, less
    /// for a big one and not at all for a boss (<see cref="HoldResistance"/>) or a mob in the middle of an attack,
    /// which keeps its feet as it does under any blow.</summary>
    public static void Shove(Mob mob, Vector3 direction, float speed)
    {
        var share = HoldResistance.Share(mob);
        if (share > 0f && !mob.IsMidAttack) mob.Shove(direction, speed * share);
    }
}

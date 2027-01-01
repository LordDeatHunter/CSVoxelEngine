using System.Runtime.CompilerServices;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting;

/// <summary>
/// Who resists being held in place or thrown about by a spell, read from what a mob is and never from its name: a
/// boss (<see cref="Mob.IsBoss"/>) and a miniboss (<see cref="EntityType.IsMiniboss"/>) take none of it, a big mob
/// (<see cref="FormFlightConfig.BigMobHalfExtent"/>) a share, anything else all. It also keeps a mob that was just
/// held from being held again at once (<see cref="TryHold"/>), so a held spell never pins a mob for good.
/// </summary>
internal static class HoldResistance
{
    private static readonly ConditionalWeakTable<Mob, StrongBox<float>> RestUntil = new();

    /// <summary>The share of a hold's time or a shove's speed <paramref name="mob"/> takes: 0, a part, or 1.</summary>
    public static float Share(Mob mob)
    {
        if (mob.IsBoss || mob.Type.IsMiniboss) return 0f;
        return mob.BodyHalfExtent >= FormFlightConfig.BigMobHalfExtent ? FormFlightConfig.BigMobHoldShare : 1f;
    }

    /// <summary>
    /// Whether <paramref name="mob"/> can be held now for <paramref name="seconds"/> (before its own share): false
    /// for one that resists every hold and for one still resting from its last. On true the hold and the rest after
    /// it are remembered, and <paramref name="held"/> is how long it is held for.
    /// </summary>
    public static bool TryHold(Mob mob, float seconds, out float held)
    {
        held = seconds * Share(mob);
        if (held <= 0f) return false;
        var rest = RestUntil.GetOrCreateValue(mob);
        if (mob.AgeSeconds < rest.Value) return false;
        rest.Value = mob.AgeSeconds + held + TraitEffectConfig.HoldRestSeconds;
        return true;
    }
}

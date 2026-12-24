using System;
using System.Runtime.CompilerServices;
using VoxelEngine.Player;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Leech: a share of the damage a hit dealt (<see cref="TraitEffectConfig.LeechShare"/> per point of strength) heals
/// the caster, carried until it makes a whole point so a held form's small ticks are never lost, and a thread of the
/// spell's color flies from the mob back to the caster (<see cref="ThreadBody"/>).
/// </summary>
internal sealed class LeechTrait : ISpellTrait
{
    private static readonly ConditionalWeakTable<PlayerContext, StrongBox<float>> Owed = new();

    public string Id => "leech";

    public void OnMob(in TraitHit hit)
    {
        var world = hit.Cast.World;
        var caster = hit.Cast.Caster;
        var owed = Owed.GetOrCreateValue(caster);
        owed.Value += MathF.Max(0f, hit.Damage) * TraitEffectConfig.LeechShare * hit.Strength;
        var whole = (int)MathF.Floor(owed.Value);
        if (whole > 0)
        {
            owed.Value -= whole;
            world.Heal(caster, whole);
        }
        if (world.Gate.Open(caster, Id, world.Now, TraitEffectConfig.ThreadGapSeconds))
            world.Launch(new ThreadBody(hit.Cast, hit.Mob.SightOrigin));
    }
}

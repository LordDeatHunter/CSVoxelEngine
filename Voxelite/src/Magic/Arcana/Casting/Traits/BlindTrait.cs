using System.Numerics;
using System;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Blind: every mob the spell reaches loses its target for a moment (<see cref="Entities.Mob.Blind"/>): the
/// mobs it hits, and those within half its size of where it lands.</summary>
internal sealed class BlindTrait : ISpellTrait
{
    public string Id => "blind";

    /// <summary>On yourself: hides you (<c>hidden</c>): mobs lose track of you briefly.</summary>
    public void OnSelf(SelfCast cast, int strength) => cast.Apply(SelfEffects.Hidden, strength);

    public void OnMob(in TraitHit hit) => hit.Mob.Blind(FieldTraitsConfig.BlindSeconds * hit.Strength);

    public void OnLand(in TraitLand land)
    {
        foreach (var mob in SpellTargeting.Within(land.Cast.World.Mobs, land.At, MathF.Max(1f, land.Size * 0.5f)))
            mob.Blind(FieldTraitsConfig.BlindSeconds * land.Strength);
    }
}

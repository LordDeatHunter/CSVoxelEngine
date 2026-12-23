using VoxelEngine.Content.StatusEffects;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Soak: wets a mob (<see cref="WetMobs"/>, which storm asks), puts out the fire on it and pushes it a
/// little along the spell.</summary>
internal sealed class SoakTrait : ISpellTrait
{
    public string Id => "soak";

    public void OnMob(in TraitHit hit)
    {
        var world = hit.Cast.World;
        world.Wet.Mark(hit.Mob, world.Now + CircleCastConfig.WetSeconds * hit.Strength);
        if (StatusEffectRegistry.TryGet(BurnTrait.Effect, out var burning)) hit.Mob.Effects.Remove(burning);
        if (!hit.Mob.IsMidAttack) hit.Mob.Shove(hit.Direction, CircleCastConfig.SoakShoveSpeed);
    }
}

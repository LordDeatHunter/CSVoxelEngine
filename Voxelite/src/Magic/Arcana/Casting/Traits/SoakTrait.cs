using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities.Hazards;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Soak: wets a mob (<see cref="WetMobs"/>, which storm asks), puts out the fire on it and pushes it a
/// little along the spell; a mob water hurts is left <c>soaked</c>, which goes on hurting it. Where it lands it puts out
/// the block fires.</summary>
internal sealed class SoakTrait : ISpellTrait
{
    public string Id => "soak";

    public bool Wets => true;

    /// <summary>On yourself: wets you (<c>soaked</c>), which puts out fire and lets storm reach you.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.Soak(cast, strength);

    public void OnMob(in TraitHit hit)
    {
        var world = hit.Cast.World;
        world.Wet.Mark(hit.Mob, world.Now + CircleCastConfig.WetSeconds * hit.Strength);
        if (StatusEffectRegistry.TryGet(BurnTrait.Effect, out var burning)) hit.Mob.Effects.Remove(burning);
        if (hit.Mob.Harm.Water) StatusEffects.Apply(hit.Mob, MobWater.SoakedEffect, hit.Strength);
        // A ground mob takes the flat part of the push, and a spell that came straight down has none
        var push = hit.Mob.Flies ? hit.Direction : new Vector3(hit.Direction.X, 0f, hit.Direction.Z);
        if (!hit.Mob.IsMidAttack && push.LengthSquared() > 1e-6f)
            hit.Mob.Shove(push, CircleCastConfig.SoakShoveSpeed);
    }

    public void OnCell(in TraitTouch touch) => touch.Cast.World.Douse(touch.Cell);
}

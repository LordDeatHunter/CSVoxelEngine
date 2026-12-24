using System;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Pull: a mob the spell hits is drawn toward where the spell came from (a held stream reels it in), and where
/// the spell lands a swirl (<see cref="PullSwirlBody"/>) draws mobs, drops and arrows to that point for a moment, then
/// lets go; a form that already gathers (a singularity) pulls wider instead. Bosses and big mobs resist.</summary>
internal sealed class PullTrait : ISpellTrait
{
    public string Id => "pull";

    /// <summary>On yourself: draws the drops around you to your feet.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.DrawDrops(cast, strength);

    public void Tune(ref FormTuning tuning, int strength) => tuning.Pull += strength;

    public void OnMob(in TraitHit hit) =>
        SpellGrip.Draw(hit.Mob, hit.From, FieldTraitsConfig.PullHitSpeed + FieldTraitsConfig.PullHitPerStrength * (hit.Strength - 1));

    public void OnLand(in TraitLand land)
    {
        if (land.Gathered) return;
        var radius = MathF.Max(FieldTraitsConfig.PullSwirlMinRadius, land.Size * FieldTraitsConfig.PullSwirlRadiusPerSize);
        land.Cast.World.Launch(new PullSwirlBody(land.Cast, land.At, radius, FieldTraitsConfig.PullSwirlSeconds * land.Strength));
    }
}

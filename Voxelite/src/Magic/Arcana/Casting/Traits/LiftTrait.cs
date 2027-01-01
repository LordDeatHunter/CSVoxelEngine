using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Lift: a mob the spell hits floats up and then drops; a falling form (a boulder) flips upward as it leaves
/// the staff before it falls, and a slam lifts higher (both read <see cref="FormTuning.Lift"/>). Bosses and big mobs
/// keep their feet.</summary>
internal sealed class LiftTrait : ISpellTrait
{
    public string Id => "lift";

    /// <summary>On yourself: you become light (<c>weightless</c>): slow falls and higher jumps for a while.</summary>
    public void OnSelf(SelfCast cast, int strength) => cast.Apply(SelfEffects.Weightless, strength);

    public void Tune(ref FormTuning tuning, int strength) => tuning.Lift += strength;

    public void OnMob(in TraitHit hit) =>
        SpellGrip.Lift(hit.Mob, FieldTraitsConfig.LiftSpeed + FieldTraitsConfig.LiftPerStrength * (hit.Strength - 1));
}

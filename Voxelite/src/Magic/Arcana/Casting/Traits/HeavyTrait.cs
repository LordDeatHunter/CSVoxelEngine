using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Heavy: a falling form drops harder and every hit knocks back more (the extra damage is the trait's power
/// share, already in the reading).</summary>
internal sealed class HeavyTrait : ISpellTrait
{
    public string Id => "heavy";

    /// <summary>On yourself: you sink (<c>sinking</c>): no knockback and faster falls for a while.</summary>
    public void OnSelf(SelfCast cast, int strength) => cast.Apply(SelfEffects.Sinking, strength);

    public void Tune(ref FormTuning tuning, int strength)
    {
        tuning.Gravity *= 1f + CircleCastConfig.HeavyGravityPerStrength * strength;
        tuning.Knockback *= 1f + CircleCastConfig.HeavyKnockbackPerStrength * strength;
    }
}

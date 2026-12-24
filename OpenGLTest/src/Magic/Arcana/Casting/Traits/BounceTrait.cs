using VoxelEngine.Magic.Arcana.Casting.Self;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Bounce: a traveling form bounces off blocks instead of stopping, once per strength; a form that stays at a
/// point (a bubble, a slam, a singularity, a spirit) returns the arrows and enemy spells that reach it (both read
/// <see cref="FormTuning.Bounces"/>); a pane takes more before it breaks; and a held stream or beam returns the ones
/// that come at the staff's tip while it is held.</summary>
internal sealed class BounceTrait : ISpellTrait
{
    public string Id => "bounce";

    /// <summary>On yourself: a pane in front of you returns arrows and enemy spells.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.RaisePane(cast, strength);

    public void Tune(ref FormTuning tuning, int strength) => tuning.Bounces += strength;

    public void OnCast(FormCast cast, int strength)
    {
        if (!cast.Reading.Held) return;
        cast.World.Missiles.ReturnWithin(cast.Caster, cast.Origin + cast.Direction,
            FieldTraitsConfig.BounceShieldRadius + FieldTraitsConfig.BounceShieldPerStrength * (strength - 1));
    }
}

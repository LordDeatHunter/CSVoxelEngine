using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic.Arcana.Casting.Forms;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Encase: freezes a mob solid for a moment, longer the stronger the trait: it neither moves nor strikes, inside a
/// block of ice that is only drawn (<see cref="IceBody"/>; no cell is written). A big mob is encased for a share of
/// the time, a boss not at all, and a mob that just thawed cannot be encased again at once
/// (<see cref="HoldResistance"/>).
/// </summary>
internal sealed class EncaseTrait : ISpellTrait
{
    /// <summary>The status effect an encasing leaves.</summary>
    public const string Effect = "encased";

    public string Id => "encase";

    public string? MobEffect => Effect;

    /// <summary>On yourself: encases you in ice (<c>ice_shell</c>): no damage, no movement, for a moment.</summary>
    public void OnSelf(SelfCast cast, int strength) => cast.Apply(SelfEffects.IceShell, strength);

    public void OnMob(in TraitHit hit)
    {
        var effect = StatusEffectRegistry.Require(Effect);
        var seconds = effect.DurationSeconds
                      * (TraitEffectConfig.EncaseDurationBase + TraitEffectConfig.EncaseDurationPerStrength * hit.Strength);
        if (!HoldResistance.TryHold(hit.Mob, seconds, out var held)) return;
        if (!StatusEffects.Apply(hit.Mob, Effect, held / effect.DurationSeconds)) return;
        hit.Mob.Shove(FormTargets.Flat(hit.Direction, Vector3.UnitX), 0f);
        hit.Cast.World.Launch(new IceBody(hit.Cast, hit.Mob, held));
    }
}

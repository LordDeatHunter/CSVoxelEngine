using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Burn: sets a mob on fire for longer the stronger it is, and burns plants and melts ice and snow where the
/// spell touches a cell.</summary>
internal sealed class BurnTrait : ISpellTrait
{
    /// <summary>The status effect a burn leaves.</summary>
    public const string Effect = "burning";

    public string Id => "burn";

    public string? MobEffect => Effect;

    /// <summary>On yourself: you catch fire briefly; a held burn (a fire heart's) dries you and thaws you out instead,
    /// and a soaked body does not catch, it only dries.</summary>
    public void OnSelf(SelfCast cast, int strength)
    {
        if (cast.Held || cast.Remove(SelfEffects.Soaked))
        {
            cast.Remove(SelfEffects.Soaked);
            cast.Remove(SelfEffects.Frostburn);
            cast.Remove(SelfEffects.IceShell);
            return;
        }
        cast.Apply(SelfEffects.Burning, strength, SelfCastConfig.BurnSelfShare);
    }

    public void OnMob(in TraitHit hit) => StatusEffects.Apply(hit.Mob, Effect,
        CircleCastConfig.BurnDurationBase + CircleCastConfig.BurnDurationPerStrength * hit.Strength);

    public void OnCell(in TraitTouch touch) =>
        touch.Cast.World.React(touch.Cell, StatusEffectBlockAction.Ignite | StatusEffectBlockAction.Thaw);
}

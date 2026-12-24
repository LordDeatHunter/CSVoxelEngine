using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Chill: slows a mob with frostburn for longer the stronger it is; from
/// <see cref="CircleCastConfig.ChillFreezeStrength"/> it also freezes the still water it touches. Whatever its
/// strength it puts out the block fires where it lands.</summary>
internal sealed class ChillTrait : ISpellTrait
{
    /// <summary>The status effect a chill leaves.</summary>
    public const string Effect = "frostburn";

    public string Id => "chill";

    public void OnMob(in TraitHit hit) => StatusEffects.Apply(hit.Mob, Effect,
        CircleCastConfig.ChillDurationBase + CircleCastConfig.ChillDurationPerStrength * hit.Strength);

    public void OnCell(in TraitTouch touch)
    {
        touch.Cast.World.Douse(touch.Cell);
        if (touch.Strength >= CircleCastConfig.ChillFreezeStrength)
            touch.Cast.World.React(touch.Cell, StatusEffectBlockAction.Freeze);
    }
}

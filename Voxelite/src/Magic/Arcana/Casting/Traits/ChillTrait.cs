using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>Chill: slows a mob with frostburn for longer the stronger it is; from
/// <see cref="CircleCastConfig.ChillFreezeStrength"/> it also freezes the still water it touches. Whatever its
/// strength it puts out the block fires where it lands.</summary>
internal sealed class ChillTrait : ISpellTrait
{
    /// <summary>The status effect a chill leaves.</summary>
    public const string Effect = Mob.FrostEffect;

    public string Id => "chill";

    public string? MobEffect => Effect;

    /// <summary>On yourself: puts out the fire on you and around you, and the lava you stand in sets to a crust of
    /// stone (its own <c>freezesTo</c>, the status effects' writer).</summary>
    public void OnSelf(SelfCast cast, int strength)
    {
        cast.Remove(SelfEffects.Burning);
        cast.World.Douse(cast.Feet);
        if (cast.World.InFreezingFluid(cast.Feet + Vector3.UnitY * 0.2f))
            cast.World.React(cast.Feet + Vector3.UnitY * 0.2f, StatusEffectBlockAction.Freeze);
    }

    public void OnMob(in TraitHit hit) => StatusEffects.Apply(hit.Mob, Effect,
        CircleCastConfig.ChillDurationBase + CircleCastConfig.ChillDurationPerStrength * hit.Strength);

    public void OnCell(in TraitTouch touch)
    {
        touch.Cast.World.Douse(touch.Cell);
        if (touch.Strength >= CircleCastConfig.ChillFreezeStrength)
            touch.Cast.World.React(touch.Cell, StatusEffectBlockAction.Freeze);
    }
}

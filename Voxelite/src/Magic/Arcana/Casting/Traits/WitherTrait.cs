using VoxelEngine.Magic.Arcana.Casting.Self;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// Wither: a mob it hits withers, losing health over time for longer the stronger the trait, and the wild plants
/// around a cell it touches wilt away (<see cref="FormWorld.Wilt"/>: never a plant a player set).
/// </summary>
internal sealed class WitherTrait : ISpellTrait
{
    /// <summary>The status effect a wither leaves.</summary>
    public const string Effect = "withering";

    public string Id => "wither";

    public string? MobEffect => Effect;

    /// <summary>On yourself: burns away the harmful effects on you at a small cost of health.</summary>
    public void OnSelf(SelfCast cast, int strength) => SelfEffects.Cleanse(cast);

    public void OnMob(in TraitHit hit) => StatusEffects.Apply(hit.Mob, Effect,
        TraitEffectConfig.WitherDurationBase + TraitEffectConfig.WitherDurationPerStrength * hit.Strength);

    public void OnCell(in TraitTouch touch)
    {
        var world = touch.Cast.World;
        if (world.Gate.Open(touch.Cast.Caster, Id, world.Now, TraitEffectConfig.WitherWiltGapSeconds))
            world.Wilt(touch.Cell);
    }
}

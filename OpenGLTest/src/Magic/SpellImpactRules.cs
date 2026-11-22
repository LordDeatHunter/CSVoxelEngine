using System;
using VoxelEngine.Content.Spells;
using VoxelEngine.Content.StatusEffects;

namespace VoxelEngine.Magic;

/// <summary>
/// The pure rules of what a cast spell does, GL-free: a stage's direct and secondary damage and its reach
/// from the recipe's factors, and which of an element's impacts are block conversions the
/// <see cref="VoxelEngine.Status.StatusEffectBlockWriter"/> makes.
/// </summary>
public static class SpellImpactRules
{
    /// <summary>
    /// The direct damage a bolt deals a mob: <see cref="SpellConfig.BaseDamage"/> times the recipe's damage
    /// factor (and, for one delivery of a channeled recipe, <see cref="SpellConfig.ChannelDamageShare"/>),
    /// rounded half away from zero, never below 1. Never falls as the factor grows.
    /// </summary>
    public static int DamageFor(SpellStats stats) =>
        Math.Max(1, (int)MathF.Round(
            SpellConfig.BaseDamage * stats.DamageFactor * (stats.Channeled ? SpellConfig.ChannelDamageShare : 1f),
            MidpointRounding.AwayFromZero));

    /// <summary>
    /// The damage a burst or a chain jump deals: <see cref="SpellConfig.SecondaryDamageShare"/> of
    /// <see cref="DamageFor"/>, never below 1 and never above the direct damage.
    /// </summary>
    public static int SecondaryDamageFor(SpellStats stats) =>
        Math.Max(1, (int)MathF.Round(DamageFor(stats) * SpellConfig.SecondaryDamageShare, MidpointRounding.AwayFromZero));

    /// <summary>How far a bolt flies (or a beam reaches) before it is spent: <see cref="SpellConfig.ProjectileRangeBlocks"/> times the range factor.</summary>
    public static float RangeFor(SpellStats stats) => SpellConfig.ProjectileRangeBlocks * stats.RangeFactor;

    /// <summary>The reach of an aura shape or a burst or chain trigger: the part's own radius times the stage's radius factor.</summary>
    public static float RadiusFor(SpellPart part, SpellStats stats) => part.Radius * stats.RadiusFactor;

    /// <summary>
    /// The block conversions among an element's impacts: ignite, freeze and thaw become the matching
    /// <see cref="StatusEffectBlockAction"/> flags; prime, light and grow are not conversions and are dropped.
    /// </summary>
    public static StatusEffectBlockAction BlockActionsOf(SpellImpact impact)
    {
        var actions = StatusEffectBlockAction.None;
        if ((impact & SpellImpact.Ignite) != 0) actions |= StatusEffectBlockAction.Ignite;
        if ((impact & SpellImpact.Freeze) != 0) actions |= StatusEffectBlockAction.Freeze;
        if ((impact & SpellImpact.Thaw) != 0) actions |= StatusEffectBlockAction.Thaw;
        return actions;
    }
}

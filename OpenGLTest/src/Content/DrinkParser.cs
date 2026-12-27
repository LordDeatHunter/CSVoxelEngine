using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Parses an item's <c>drink</c> object into a <see cref="DrinkProfile"/>, or a vessel's (<c>crucible</c>) into a
/// <see cref="SipProfile"/>, refusing a bad field naming the file: it belongs to, and is required by,
/// <c>use.action: "drink"</c>. Called by <see cref="ItemLoader"/>.</summary>
internal static class DrinkParser
{
    internal static DrinkProfile? Parse(ItemDefinition definition, ItemUseAction action, string path)
    {
        if (action != ItemUseAction.Drink)
            return definition.Drink == null
                ? null
                : throw new InvalidOperationException($"Item '{path}' has a drink object but its use.action is not drink.");
        if (definition.Crucible != null) return null;
        if (definition.Drink is not { } drink || string.IsNullOrWhiteSpace(drink.Effect))
            throw new InvalidOperationException($"Item '{path}' has use.action 'drink' without a drink.effect.");
        if (drink.Seconds is not { } seconds || !float.IsFinite(seconds) || seconds <= 0f)
            throw new InvalidOperationException($"Item '{path}' has drink.seconds {drink.Seconds}; expected above 0.");
        if (drink.Liquid != null || drink.Ml != null || drink.Heals != null)
            throw new InvalidOperationException($"Item '{path}' has drink.liquid, ml or heals, which only a crucible takes.");
        var returns = (ushort)0;
        if (drink.Returns != null && !ContentFiles.TryResolve(drink.Returns, out returns))
            throw new InvalidOperationException($"Item '{path}' has drink.returns '{drink.Returns}', which is no item.");
        return new DrinkProfile(drink.Effect, seconds, returns);
    }

    /// <summary>What one sip out of a vessel is, or null for anything that is not drunk by the ml.</summary>
    internal static SipProfile? ParseSip(ItemDefinition definition, ItemUseAction action, string path)
    {
        if (action != ItemUseAction.Drink || definition.Crucible is not { } vessel) return null;
        if (definition.Drink is not { } drink || string.IsNullOrWhiteSpace(drink.Liquid))
            throw new InvalidOperationException($"Item '{path}' is a crucible with use.action 'drink' without a drink.liquid.");
        if (drink.Effect != null || drink.Seconds != null || drink.Returns != null)
            throw new InvalidOperationException($"Item '{path}' has drink.effect, seconds or returns, which a crucible does not take.");
        if (drink.Ml is not { } ml || ml < 1 || ml > (vessel.CapacityMl ?? 0))
            throw new InvalidOperationException($"Item '{path}' has drink.ml {drink.Ml}; expected 1..{vessel.CapacityMl}.");
        if (drink.Heals is < 0)
            throw new InvalidOperationException($"Item '{path}' has drink.heals {drink.Heals}; expected 0 or more.");
        return new SipProfile(drink.Liquid, ml, drink.Heals ?? 0);
    }

    /// <summary>Checks a drink against what loads after the items: its effect exists and can be stretched to the drink's
    /// seconds (<see cref="StatusEffectConfig.MaxDurationScale"/>), or a sip's liquid is a cold one.</summary>
    internal static void Validate(Item drink, string path)
    {
        if (drink is CrucibleItem { Sip: { } sip })
        {
            if (ContentRegistry.MoltenMaterialByName(sip.Liquid) is not { Hot: false })
                throw new InvalidOperationException($"Item '{path}' drinks '{sip.Liquid}', which is no cold molten material.");
            return;
        }
        var item = (DrinkItem)drink;
        if (!StatusEffectRegistry.TryGet(item.Profile.Effect, out var effect))
            throw new InvalidOperationException($"Item '{path}' drinks unknown status effect '{item.Profile.Effect}'.");
        if (item.Profile.Seconds > effect.DurationSeconds * StatusEffectConfig.MaxDurationScale)
            throw new InvalidOperationException(
                $"Item '{path}' gives '{effect.Name}' for {item.Profile.Seconds} s, more than {StatusEffectConfig.MaxDurationScale} times its own {effect.DurationSeconds} s.");
    }
}

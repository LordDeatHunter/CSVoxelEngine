using System;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Items;

namespace VoxelEngine.Content;

/// <summary>Parses an item's <c>drink</c> object into a <see cref="DrinkProfile"/>, refusing a bad field naming the file:
/// it belongs to, and is required by, <c>use.action: "drink"</c>. Called by <see cref="ItemLoader"/>.</summary>
internal static class DrinkParser
{
    internal static DrinkProfile? Parse(ItemDefinition definition, ItemUseAction action, string path)
    {
        if (action != ItemUseAction.Drink)
            return definition.Drink == null
                ? null
                : throw new InvalidOperationException($"Item '{path}' has a drink object but its use.action is not drink.");
        if (definition.Drink is not { } drink || string.IsNullOrWhiteSpace(drink.Effect))
            throw new InvalidOperationException($"Item '{path}' has use.action 'drink' without a drink.effect.");
        if (drink.Seconds is not { } seconds || !float.IsFinite(seconds) || seconds <= 0f)
            throw new InvalidOperationException($"Item '{path}' has drink.seconds {drink.Seconds}; expected above 0.");
        return new DrinkProfile(drink.Effect, seconds);
    }

    /// <summary>Checks the effect against the loaded ones, which come after the items: it exists, and it can be stretched to
    /// the drink's seconds (<see cref="StatusEffectConfig.MaxDurationScale"/>).</summary>
    internal static void Validate(DrinkItem item, string path)
    {
        if (!StatusEffectRegistry.TryGet(item.Profile.Effect, out var effect))
            throw new InvalidOperationException($"Item '{path}' drinks unknown status effect '{item.Profile.Effect}'.");
        if (item.Profile.Seconds > effect.DurationSeconds * StatusEffectConfig.MaxDurationScale)
            throw new InvalidOperationException(
                $"Item '{path}' gives '{effect.Name}' for {item.Profile.Seconds} s, more than {StatusEffectConfig.MaxDurationScale} times its own {effect.DurationSeconds} s.");
    }
}

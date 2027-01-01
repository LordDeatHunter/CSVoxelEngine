using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Models;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Content.Stations;

/// <summary>
/// Compiles a block's <c>upgrades</c> list into <see cref="StationUpgrade"/> rows (<see cref="Parse"/>) and, once the
/// tags have loaded, checks every tag a row names (<see cref="ValidateTags"/>). Every error names the block file.
/// </summary>
internal static class StationUpgradeParser
{
    /// <summary>
    /// The upgrades <paramref name="definition"/> lists, empty without any. Refuses a list on a block whose state byte
    /// has no room beside a horizontal facing for the bits (no facing, an open bit, an upright log, stages, a multiblock),
    /// more than <see cref="StationUpgrade.MaxPerStation"/> rows, a missing or repeated name, an unregistered item and a
    /// side model on a block without a side half. <paramref name="resolveModel"/> reads a model field.
    /// </summary>
    internal static StationUpgrade[] Parse(BlockDefinition definition, bool horizontalFacing, string path,
        Func<JsonElement, string, BlockModel> resolveModel)
    {
        if (definition.Upgrades is not { Length: > 0 } rows) return [];
        if (!horizontalFacing || definition.Open != null || definition.AxisFromFace == true
            || definition.Stages != null || definition.Multiblock != null)
            throw new InvalidOperationException(
                $"Block '{path}' lists upgrades but its state byte has no room for them: they need facing: \"horizontal\" and no open, axisFromFace, stages or multiblock.");
        if (rows.Length > StationUpgrade.MaxPerStation)
            throw new InvalidOperationException(
                $"Block '{path}' lists {rows.Length} upgrades; a station carries at most {StationUpgrade.MaxPerStation}.");

        var names = new HashSet<string>(StringComparer.Ordinal);
        var upgrades = new StationUpgrade[rows.Length];
        for (var i = 0; i < rows.Length; i++)
        {
            var row = rows[i];
            if (string.IsNullOrWhiteSpace(row.Name) || !names.Add(row.Name))
                throw new InvalidOperationException(
                    $"Block '{path}' has upgrade {i} with a missing or repeated name '{row.Name}'.");
            if (row.Item == null || !ContentFiles.TryResolve(row.Item, out var itemId))
                throw new InvalidOperationException(
                    $"Block '{path}' has upgrade '{row.Name}' naming item '{row.Item}', which is not a registered block or item.");
            if (row.Tag != null && string.IsNullOrWhiteSpace(row.Tag))
                throw new InvalidOperationException($"Block '{path}' has upgrade '{row.Name}' with an empty tag.");
            var sideModel = OptionalModel(row.SideModel, path, resolveModel);
            if (sideModel != null && definition.SideHalf == null)
                throw new InvalidOperationException(
                    $"Block '{path}' has upgrade '{row.Name}' with a sideModel but no sideHalf to show it on.");
            upgrades[i] = new StationUpgrade(row.Name, i, itemId, row.Tag,
                row.Label ?? Inventory.DisplayName(itemId), OptionalModel(row.Model, path, resolveModel), sideModel,
                row.Assembler == true);
        }
        return upgrades;
    }

    /// <summary>Refuses an upgrade whose tag is not loaded or has no members, so a typo never leaves an upgrade only its
    /// item sets, and one an assembler works whose tool has no durability to wear there. Runs after the tags.</summary>
    internal static void ValidateTags()
    {
        foreach (var type in BlockType.Types.Values)
        foreach (var upgrade in type.Upgrades)
        {
            if (upgrade.Tag != null && (!ContentRegistry.Tags.TryGetValue(upgrade.Tag, out var members) || members.Count == 0))
                throw new InvalidOperationException(
                    $"Block '{type.Name}' has upgrade '{upgrade.Name}' naming tag '{upgrade.Tag}', which has no loaded members.");
            if (upgrade.Assembler && upgrade.WornIngredient.AcceptedIds.Any(id => ItemRegistry.TryGet(id) is not { MaxDurability: > 0 }))
                throw new InvalidOperationException(
                    $"Block '{type.Name}' lets an assembler work upgrade '{upgrade.Name}', whose tool has no durability to wear.");
        }
    }

    private static BlockModel? OptionalModel(JsonElement model, string path, Func<JsonElement, string, BlockModel> resolve) =>
        model.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null ? null : resolve(model, path);
}

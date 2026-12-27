using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// Loads the coke oven's recipes (<c>recipes/dry_burn</c>) and links each oven to the liquid it sweats out. A file that
/// names nothing real, or a second recipe for one input, throws naming the file.
/// </summary>
internal static class DryBurnLoader
{
    /// <summary>Loads every recipe of <paramref name="folder"/>. Runs after the blocks, the items and the tags.</summary>
    internal static void Load(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
        {
            var definition = ContentFiles.ReadJson<DryBurnRecipeDefinition>(path);
            var count = InRange(definition.InputCount ?? 1, 1, DryBurnRecipe.MaxInputCount, "inputCount", path);
            var made = InRange(definition.Count ?? 1, 1, 64, "count", path);
            var ml = InRange(definition.LiquidMl ?? 0, 0, 1000, "liquidMl", path);
            if (definition.Seconds is not ({ } seconds and > 0f and <= 3600f))
                throw new InvalidOperationException($"Dry-burn recipe '{path}' has seconds {definition.Seconds}; expected above 0 and at most 3600.");
            if (definition.Result == null || !ContentFiles.TryResolve(definition.Result, out var resultId))
                throw new InvalidOperationException($"Dry-burn recipe '{path}' names result '{definition.Result}', which is not a registered block or item.");
            foreach (var inputId in InputsOf(definition, path))
            {
                if (ContentRegistry.DryBurnRecipeForInput(inputId) is { } other)
                    throw new InvalidOperationException($"Dry-burn recipe '{path}' takes an input that '{other.Name}' already takes.");
                ContentRegistry.DryBurnRecipesList.Add(new DryBurnRecipe(name, inputId, count, resultId, made, seconds, ml));
            }
        }
    }

    /// <summary>Links every oven and every hearth with a liquid tank to its liquid. Runs after the molten materials.</summary>
    internal static void ResolveLiquids()
    {
        foreach (var type in BlockType.Types.Values)
        {
            if (type.CokeOven is { } oven) oven.LiquidId = ColdLiquid(oven.LiquidName, type).Id;
            if (type.Kiln is not { LiquidName: { } name } kiln) continue;
            var liquid = ColdLiquid(name, type);
            if (liquid.BurnSeconds <= 0f)
                throw new InvalidOperationException($"Block '{type.Name}' burns liquid '{name}', which has no burnSeconds.");
            kiln.LiquidId = liquid.Id;
        }
    }

    private static MoltenMaterial ColdLiquid(string name, BlockType type) =>
        ContentRegistry.MoltenMaterialByName(name) is { Hot: false } liquid
            ? liquid
            : throw new InvalidOperationException($"Block '{type.Name}' names liquid '{name}', which is no cold molten material.");

    private static IEnumerable<ushort> InputsOf(DryBurnRecipeDefinition definition, string path)
    {
        if ((definition.Tag == null) == (definition.Input == null))
            throw new InvalidOperationException($"Dry-burn recipe '{path}' needs an input or a tag, and only one of them.");
        if (definition.Tag == null)
            return ContentFiles.TryResolve(definition.Input!, out var id)
                ? new[] { id }
                : throw new InvalidOperationException($"Dry-burn recipe '{path}' names input '{definition.Input}', which is not a registered block or item.");
        if (!ContentRegistry.Tags.TryGetValue(definition.Tag, out var members) || members.Count == 0)
            throw new InvalidOperationException($"Dry-burn recipe '{path}' names tag '{definition.Tag}', which has no loaded members.");
        return members.OrderBy(member => member);
    }

    private static int InRange(int value, int min, int max, string field, string path) => value >= min && value <= max
        ? value
        : throw new InvalidOperationException($"Dry-burn recipe '{path}' has {field} {value}; expected {min}..{max}.");
}

using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// Loads what drying racks dry (<c>recipes/dry</c>) and gives every rack the recipes it can bear. A file that names nothing
/// real, a second recipe for one input, or a rack with no hang for as many pieces as fill it, throws naming it.
/// </summary>
internal static class DryingLoader
{
    /// <summary>Loads every recipe of <paramref name="folder"/>. Runs after the blocks, the items and the tags.</summary>
    internal static void Load(string folder)
    {
        var recipes = new List<DryingRecipe>();
        foreach (var (_, path) in ContentFiles.JsonFilesIn(folder))
        {
            var definition = ContentFiles.ReadJson<DryingRecipeDefinition>(path);
            if (definition.Seconds is not { } seconds || !float.IsFinite(seconds) || seconds <= 0f)
                throw new InvalidOperationException($"Drying recipe '{path}' has seconds {definition.Seconds}; expected above 0.");
            if (definition.Weight is not (>= 1 and <= DryingParser.MaxPegs))
                throw new InvalidOperationException($"Drying recipe '{path}' has weight {definition.Weight}; expected 1..{DryingParser.MaxPegs}.");
            var result = RequireItem(definition.Result, "result", path);
            var (catalyst, count) = CatalystOf(definition, path);
            foreach (var input in InputsOf(definition, path))
            {
                if (recipes.Any(r => r.InputId == input))
                    throw new InvalidOperationException($"Drying recipe '{path}' takes an input that another one already takes.");
                recipes.Add(new DryingRecipe(input, result, seconds, definition.Weight.Value, catalyst, count));
            }
        }
        foreach (var type in BlockType.Types.Values)
            if (type.Drying is { } rack)
                Link(type, rack, recipes);
    }

    private static void Link(BlockType type, DryingProfile rack, List<DryingRecipe> recipes)
    {
        rack.Recipes = recipes.Where(r => r.Weight <= rack.Capacity).ToArray();
        if (rack.Recipes.Count == 0) throw new InvalidOperationException($"Block '{type.Name}' is a drying rack too weak for anything that dries.");
        foreach (var fits in rack.Recipes.Select(rack.FitsOf).Distinct())
            if (rack.Hangs.All(h => h.Count != fits))
                throw new InvalidOperationException($"Block '{type.Name}' is filled by {fits} pieces of something that dries, but has no drying hang with so many pegs.");
    }

    private static (ushort Id, byte Count) CatalystOf(DryingRecipeDefinition definition, string path)
    {
        if (definition.Catalyst is not { } catalyst) return (0, 0);
        if (catalyst.Count is not (>= 1 and <= byte.MaxValue))
            throw new InvalidOperationException($"Drying recipe '{path}' takes {catalyst.Count} of its catalyst; expected 1..{byte.MaxValue}.");
        return (RequireItem(catalyst.Item, "catalyst", path), (byte)catalyst.Count);
    }

    private static IEnumerable<ushort> InputsOf(DryingRecipeDefinition definition, string path)
    {
        if ((definition.Tag == null) == (definition.Input == null))
            throw new InvalidOperationException($"Drying recipe '{path}' needs an input or a tag, and only one of them.");
        if (definition.Tag == null) return [RequireItem(definition.Input, "input", path)];
        if (!ContentRegistry.Tags.TryGetValue(definition.Tag, out var members) || members.Count == 0)
            throw new InvalidOperationException($"Drying recipe '{path}' names tag '{definition.Tag}', which has no loaded members.");
        return members.Order();
    }

    private static ushort RequireItem(string? name, string field, string path) =>
        name != null && ContentFiles.TryResolve(name, out var id)
            ? id
            : throw new InvalidOperationException($"Drying recipe '{path}' names {field} '{name}', which is not a registered block or item.");
}

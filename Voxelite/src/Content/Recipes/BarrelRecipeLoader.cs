using System;
using System.IO;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Stations;

namespace VoxelEngine.Content.Recipes;

/// <summary>
/// Loads the barrel's recipes (<c>recipes/barrel</c>). A file that names nothing real, a second recipe for one input, or one
/// that makes more liquid than it uses up throws naming the file.
/// </summary>
internal static class BarrelRecipeLoader
{
    /// <summary>Loads every recipe of <paramref name="folder"/>. Runs after the blocks, the items and the molten
    /// materials.</summary>
    internal static void Load(string folder)
    {
        if (!Directory.Exists(folder)) return;
        foreach (var (name, path) in ContentFiles.JsonFilesIn(folder))
        {
            var recipe = Parse(name, ContentFiles.ReadJson<BarrelRecipeDefinition>(path), path);
            if (ContentRegistry.BarrelRecipeForInput(recipe.InputId) is { } other)
                throw new InvalidOperationException($"Barrel recipe '{path}' takes an input that '{other.Name}' already takes.");
            ContentRegistry.BarrelRecipesList.Add(recipe);
        }
        // What one recipe makes must stay takeable: a barrel would work on by itself with what is an input too
        foreach (var recipe in ContentRegistry.BarrelRecipesList)
            if (recipe.ResultId != 0 && ContentRegistry.BarrelRecipeForInput(recipe.ResultId) is { } next)
                throw new InvalidOperationException($"Barrel recipe '{recipe.Name}' makes the input of '{next.Name}'.");
    }

    private static BarrelRecipe Parse(string name, BarrelRecipeDefinition definition, string path)
    {
        var liquid = Liquid(definition.Liquid, "liquid", path);
        var ml = InRange(definition.LiquidMl, 1, 10000, "liquidMl", path);
        var input = Item(definition.Input, "input", path);
        if (definition.Seconds is not ({ } seconds and > 0f and <= 3600f))
            throw new InvalidOperationException($"Barrel recipe '{path}' has seconds {definition.Seconds}; expected above 0 and at most 3600.");
        if (string.IsNullOrWhiteSpace(definition.Working) || string.IsNullOrWhiteSpace(definition.Verb))
            throw new InvalidOperationException($"Barrel recipe '{path}' needs a working and a verb text.");
        if ((definition.ResultLiquid == null) == (definition.Result == null))
            throw new InvalidOperationException($"Barrel recipe '{path}' needs a result or a resultLiquid, and only one of them.");
        if (definition.ResultLiquid == null)
            return new BarrelRecipe(name, liquid, ml, input, default, 0, Item(definition.Result, "result", path),
                InRange(definition.Count ?? 1, 1, 8, "count", path), seconds, definition.Working, definition.Verb);

        var made = Liquid(definition.ResultLiquid, "resultLiquid", path);
        // A world fluid leaves a barrel only by whole buckets, so one that is made there could be stuck in it
        if (made.MaterialId == 0 || made == liquid)
            throw new InvalidOperationException($"Barrel recipe '{path}' makes '{definition.ResultLiquid}'; expected a cold molten material it does not soak in.");
        return new BarrelRecipe(name, liquid, ml, input, made, InRange(definition.ResultMl ?? ml, 1, ml, "resultMl", path),
            0, 0, seconds, definition.Working, definition.Verb);
    }

    private static BarrelLiquid Liquid(string? name, string field, string path) => BarrelLiquid.TryResolve(name, out var liquid)
        ? liquid
        : throw new InvalidOperationException($"Barrel recipe '{path}' names {field} '{name}', which is no fluid and no cold molten material.");

    private static ushort Item(string? name, string field, string path) =>
        name != null && ContentFiles.TryResolve(name, out var id)
            ? id
            : throw new InvalidOperationException($"Barrel recipe '{path}' names {field} '{name}', which is not a registered block or item.");

    private static int InRange(int? value, int min, int max, string field, string path) => value is { } number && number >= min && number <= max
        ? number
        : throw new InvalidOperationException($"Barrel recipe '{path}' has {field} {value}; expected {min}..{max}.");
}

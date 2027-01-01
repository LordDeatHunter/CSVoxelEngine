using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Entities;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.Guide;

/// <summary>
/// Where a known thing comes from, in words, GL-free: how it is made and which creatures leave it, and what a creature
/// leaves. A thing or creature the player does not know yet is counted, never named.
/// </summary>
public static class GuideSources
{
    /// <summary>The lines for a block or item; none when nothing known makes or leaves it.</summary>
    public static List<string> Of(ushort id, Inventory inventory)
    {
        var lines = new List<string>();
        if (ContentRegistry.RecipeForResult(id) is { } recipe)
        {
            var parts = PartsOf(recipe.Ingredients.Where(i => !i.IsTool), inventory);
            var tools = PartsOf(recipe.Ingredients.Where(i => i.IsTool), inventory);
            var where = recipe.BuiltAtSite ? "Picked in the crafting list and built in the world" : recipe.NeedsStation ? $"Made at a {Inventory.DisplayName(recipe.StationId)}" : "Made by hand";
            lines.Add($"{where} from {Parts(parts)}{(tools.Count > 0 ? $", with {Parts(tools)}" : "")}.");
        }
        if (ContentRegistry.WorkRecipeForResult(id) is { } work)
        {
            var station = Array.Find(BlockType.ById, block => block?.WorkStation?.Recipes == work.Station);
            var parts = new List<(string? Name, int Count)> { (NameOf(work.InputId, inventory), work.InputCount) };
            if (work.ExtraId != 0) parts.Add((NameOf(work.ExtraId, inventory), work.ExtraCount));
            if (station != null) lines.Add($"Worked on the {station.DisplayName} from {Parts(parts)}.");
        }
        foreach (var station in BlockType.Types.Values.Where(type => type.HandStation != null))
        {
            var known = ContentRegistry.HandStationRecipes(station.HandStation!.Value)
                .Where(r => r.Outputs.Any(o => o.Id == id))
                .Select(r => (Name: NameOf(r.InputId, inventory), r.Ingredients[0].Count)).ToList();
            if (known.Count == 0) continue;
            var named = known.Where(part => part.Name != null).Select(part => Parts([part])).ToList();
            lines.Add($"Made at a {station.DisplayName} from {(named.Count > 0 ? string.Join(" or ", named) : Parts(known.Take(1)))}.");
        }
        var creatures = inventory.Creatures.Items.Select(EntityRegistry.TryGet).OfType<EntityType>()
            .Where(type => type.LootTable?.PossibleItems().Contains(id) == true)
            .Select(type => type.DisplayName).Order(StringComparer.OrdinalIgnoreCase).ToList();
        if (creatures.Count > 0) lines.Add($"Left by: {string.Join(", ", creatures)}.");
        return lines;
    }

    /// <summary>What a creature leaves behind, as one line, or null for nothing.</summary>
    public static string? LeftBy(EntityType creature, Inventory inventory)
    {
        if (creature.LootTable?.PossibleItems() is not { Count: > 0 } items) return null;
        var known = items.Where(inventory.Knows).Select(Inventory.DisplayName).Order(StringComparer.OrdinalIgnoreCase).ToList();
        var hidden = items.Count - known.Count;
        if (known.Count == 0) return hidden == 1 ? "Leaves something you have not held yet." : $"Leaves {hidden} things you have not held yet.";
        return $"Leaves: {string.Join(", ", known)}{(hidden > 0 ? $" and {hidden} more" : "")}.";
    }

    private static List<(string? Name, int Count)> PartsOf(IEnumerable<CraftingRecipe.Ingredient> ingredients,
        Inventory inventory) =>
        ingredients.Select(i => (i.IsTag ? $"any {i.Tag}" : NameOf(i.Id, inventory), i.Count)).ToList();

    private static string? NameOf(ushort id, Inventory inventory) => inventory.Knows(id) ? Inventory.DisplayName(id) : null;

    // "2 Leather, 4 Bark and something not known yet"
    private static string Parts(IEnumerable<(string? Name, int Count)> parts)
    {
        var all = parts.ToList();
        var known = all.Where(p => p.Name != null).Select(p => $"{p.Count} {p.Name}").ToList();
        var hidden = all.Count - known.Count;
        if (hidden > 0) known.Add(hidden == 1 ? "something not known yet" : $"{hidden} things not known yet");
        return known.Count == 1 ? known[0] : $"{string.Join(", ", known.SkipLast(1))} and {known[^1]}";
    }
}

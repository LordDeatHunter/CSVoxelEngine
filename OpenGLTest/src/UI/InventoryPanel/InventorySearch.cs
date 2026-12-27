using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>What one search hit refers to: an item the player owns, or a crafting recipe.</summary>
public enum SearchHitKind
{
    /// <summary>An id the player's pools or hotbar hold, equippable from the panel.</summary>
    Inventory,

    /// <summary>A crafting recipe, opened on the Craft tab.</summary>
    Recipe,
}

/// <summary>
/// One row the inventory's search field offers. Inventory hits carry the id's tab (<see cref="InventoryTabs.TabOf"/>),
/// its stock count and, for a tool, the instance to equip; recipe hits carry the recipe the
/// Craft tab should open. <see cref="Id"/> is the item/block id either way.
/// </summary>
public readonly record struct SearchHit(
    SearchHitKind Kind,
    ushort Id,
    string Name,
    InventoryCategory Category,
    int ToolInstance,
    int Count,
    CraftingRecipe? Recipe)
{
    public bool IsRecipe => Kind == SearchHitKind.Recipe;
}

/// <summary>
/// GL-free matching behind the inventory panel's search field. A query narrows the panel to
/// whatever it can act on right now: the items the player actually owns (blocks, misc and one
/// row per tool kind) and the crafting recipes that make or consume a matching thing. A survival
/// player only ever finds the recipes the crafting page lists (<see cref="Inventory.ListedRecipes"/>),
/// so a recipe nothing on hand goes into stays out of the search as well. The
/// ranking puts a name that starts with the query ahead of a mere substring, and an owned item
/// ahead of a recipe that produces it, so typing a few letters surfaces what is in hand first.
/// </summary>
public static class InventorySearch
{
    /// <summary>Rows for <paramref name="query"/> over <paramref name="inventory"/>'s stock (or, for
    /// <see cref="SearchScope.Recipes"/>, the recipes the player may see), best match first; an empty query matches nothing. In
    /// <paramref name="creative"/> mode the inventory side widens to every item that exists, so a
    /// query reaches something the player has not collected yet, and every recipe is listed.
    /// <paramref name="scope"/> picks the items or the recipes, never both.</summary>
    public static IReadOnlyList<SearchHit> Search(string? query, Inventory inventory, bool creative = false,
        SearchScope scope = SearchScope.Items)
    {
        var q = query?.Trim() ?? "";
        if (q.Length == 0) return [];

        var hits = new List<SearchHit>();
        if (scope == SearchScope.Items)
        {
            var owned = new HashSet<ushort>();
            AddInventoryHits(q, inventory, hits, owned);
            if (creative)
                AddCatalogHits(q, inventory, hits, owned);
        }
        else
            AddRecipeHits(q, inventory.ListedRecipes(creative), hits);

        hits.Sort((a, b) =>
        {
            var rank = Rank(a.Name, q).CompareTo(Rank(b.Name, q));
            if (rank != 0) return rank;
            var kind = a.Kind.CompareTo(b.Kind);
            if (kind != 0) return kind;
            var name = string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            if (name != 0) return name;
            var id = a.Id.CompareTo(b.Id);
            if (id != 0) return id;
            return a.ToolInstance.CompareTo(b.ToolInstance);
        });
        return hits;
    }

    private static void AddInventoryHits(string query, Inventory inventory, List<SearchHit> hits,
        HashSet<ushort> owned)
    {
        AddStacks(query, inventory, InventoryCategory.Blocks, hits, owned);
        AddStacks(query, inventory, InventoryCategory.Misc, hits, owned);
        AddGearHits(query, inventory, hits);

        // One row per live instance, like the Tools tab: instances do not stack, so two buckets
        // are two rows. They never mark the kind owned: creative still lists its catalog row
        // (which grants another) beside them.
        foreach (var tool in inventory.ToolEntries())
        {
            if (!Matches(tool.Name, query)) continue;
            hits.Add(new SearchHit(SearchHitKind.Inventory, tool.ItemId, tool.Name,
                InventoryTabs.TabOf(tool.ItemId) ?? InventoryCategory.Tools, tool.InstanceId, 1, null));
        }
    }

    private static void AddGearHits(string query, Inventory inventory, List<SearchHit> hits)
    {
        // Like tools: one row per live instance
        foreach (var gear in inventory.GearEntries())
        {
            if (!Matches(gear.Name, query)) continue;
            hits.Add(new SearchHit(SearchHitKind.Inventory, gear.ItemId, gear.Name,
                InventoryCategory.Gear, gear.InstanceId, 1, null));
        }
    }

    private static void AddStacks(string query, Inventory inventory, InventoryCategory pool,
        List<SearchHit> hits, HashSet<ushort> owned)
    {
        foreach (var row in inventory.StackEntries(pool))
        {
            owned.Add(row.Id);
            if (!Matches(row.Name, query)) continue;
            hits.Add(new SearchHit(SearchHitKind.Inventory, row.Id, row.Name,
                InventoryTabs.TabOf(row.Id) ?? pool, 0, row.Count, null));
        }
    }

    private static void AddCatalogHits(string query, Inventory inventory, List<SearchHit> hits,
        HashSet<ushort> owned)
    {
        foreach (var item in ItemRegistry.All)
        {
            if (HotMetals.IsHot(item.Id) || InventoryTabs.TabOf(item.Id) is not { } category) continue;
            if (!owned.Add(item.Id)) continue;
            if (!Matches(item.Name, query)) continue;
            // A tool or gear kind never stacks: its catalog row reads 0 and its instances are rows of their own
            hits.Add(new SearchHit(SearchHitKind.Inventory, item.Id, item.Name, category, 0,
                Inventory.IsInstanceKind(item.Id) ? 0 : inventory.CountFor(item.Id), null));
        }
    }

    private static void AddRecipeHits(string query, IReadOnlyList<CraftingRecipe> recipes, List<SearchHit> hits)
    {
        foreach (var recipe in recipes)
        {
            var name = Inventory.DisplayName(recipe.ResultId);
            if (!Matches(name, query) && !IngredientMatches(recipe, query)) continue;
            hits.Add(new SearchHit(SearchHitKind.Recipe, recipe.ResultId, name,
                InventoryCategory.Crafting, 0, recipe.ResultCount, recipe));
        }
    }

    private static bool IngredientMatches(CraftingRecipe recipe, string query)
    {
        foreach (var ingredient in recipe.Ingredients)
        {
            if (!ingredient.IsTag)
            {
                if (Matches(Inventory.DisplayName(ingredient.Id), query)) return true;
                continue;
            }
            foreach (var member in ingredient.AcceptedIds)
                if (Matches(Inventory.DisplayName(member), query))
                    return true;
        }
        return false;
    }

    /// <summary>Case-insensitive substring match (the font covers ASCII, so ordinal compare is exact).</summary>
    private static bool Matches(string name, string query) =>
        name.Contains(query, StringComparison.OrdinalIgnoreCase);

    /// <summary>0 when the name starts with the query, else 1; the sort's primary key.</summary>
    private static int Rank(string name, string query) =>
        name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1;
}

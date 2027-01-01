using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// One row the inventory's search field offers: an id the player's pools or hotbar hold (or, in creative, any), equippable
/// from the panel, with its tab (<see cref="InventoryTabs.TabOf"/>), its stock count and, for a tool, the instance to equip.
/// </summary>
public readonly record struct SearchHit(ushort Id, string Name, InventoryCategory Category, int ToolInstance, int Count);

/// <summary>
/// GL-free matching behind the [E] panel's two search fields: the items the player owns (blocks, misc and one row per
/// tool instance), and whether an item of the crafting list matches by its own name or by something it is made of. A name
/// that starts with the query comes before a mere substring.
/// </summary>
public static class InventorySearch
{
    /// <summary>Rows for <paramref name="query"/> over <paramref name="inventory"/>'s stock, best match first; an empty query
    /// matches nothing. In <paramref name="creative"/> mode it widens to every item that exists, so a query reaches
    /// something the player has not collected yet.</summary>
    public static IReadOnlyList<SearchHit> Search(string? query, Inventory inventory, bool creative = false)
    {
        var q = query?.Trim() ?? "";
        if (q.Length == 0) return [];

        var hits = new List<SearchHit>();
        var owned = new HashSet<ushort>();
        AddInventoryHits(q, inventory, hits, owned);
        if (creative)
            AddCatalogHits(q, inventory, hits, owned);

        hits.Sort((a, b) =>
        {
            var rank = Rank(a.Name, q).CompareTo(Rank(b.Name, q));
            if (rank != 0) return rank;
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
            hits.Add(new SearchHit(tool.ItemId, tool.Name,
                InventoryTabs.TabOf(tool.ItemId) ?? InventoryCategory.Tools, tool.InstanceId, 1));
        }
    }

    private static void AddGearHits(string query, Inventory inventory, List<SearchHit> hits)
    {
        // Like tools: one row per live instance
        foreach (var gear in inventory.GearEntries())
        {
            if (!Matches(gear.Name, query)) continue;
            hits.Add(new SearchHit(gear.ItemId, gear.Name,
                InventoryCategory.Gear, gear.InstanceId, 1));
        }
    }

    private static void AddStacks(string query, Inventory inventory, InventoryCategory pool,
        List<SearchHit> hits, HashSet<ushort> owned)
    {
        foreach (var row in inventory.StackEntries(pool))
        {
            owned.Add(row.Id);
            if (!Matches(row.Name, query)) continue;
            hits.Add(new SearchHit(row.Id, row.Name,
                InventoryTabs.TabOf(row.Id) ?? pool, 0, row.Count));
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
            hits.Add(new SearchHit(item.Id, item.Name, category, 0,
                Inventory.IsInstanceKind(item.Id) ? 0 : inventory.CountFor(item.Id)));
        }
    }

    /// <summary>Whether an item of the crafting list called <paramref name="name"/> matches <paramref name="query"/>, by its
    /// name or by an ingredient of one of its <paramref name="recipes"/>. An empty query matches everything.</summary>
    public static bool Matches(string name, IReadOnlyList<CraftingRecipe> recipes, string query)
    {
        if (query.Length == 0 || Matches(name, query)) return true;
        foreach (var recipe in recipes)
            if (IngredientMatches(recipe, query))
                return true;
        return false;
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

    /// <summary>0 when the name starts with the query, else 1; a sort's primary key.</summary>
    public static int Rank(string name, string query) =>
        name.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? 0 : 1;
}

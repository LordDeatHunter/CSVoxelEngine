using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;

namespace VoxelEngine.UI.InventoryPanel;

/// <summary>
/// The crafting rules of an <see cref="Inventory"/>: whether a recipe or a batch of it is
/// affordable with room for the result (and for what the spent ingredients leave behind,
/// <see cref="Item.CraftRemainderId"/>: a full bucket's empty one), and spending the ingredients for it. A tool a recipe
/// only wears (<see cref="CraftingRecipe.Ingredient.IsTool"/>) is counted and spent in uses of its durability instead of
/// items. Static over the
/// inventory it is handed, whose pools it reads and changes in place; <see cref="Inventory"/>
/// forwards its public crafting methods here.
/// </summary>
internal static class InventoryCrafting
{
    /// <inheritdoc cref="Inventory.Craftable"/>
    internal static IReadOnlyList<CraftingRecipe> Craftable(Inventory inventory) =>
        ContentRegistry.CraftingRecipes.Where(inventory.CanCraft).ToArray();

    /// <summary>The recipes the inventory's own materials lead to: the ones it can craft now, then the ones it holds at
    /// least one ingredient of but cannot craft yet (another ingredient, the station or the room is missing).</summary>
    internal static IReadOnlyList<CraftingRecipe> InReach(Inventory inventory)
    {
        var ready = new List<CraftingRecipe>();
        var started = new List<CraftingRecipe>();
        foreach (var recipe in ContentRegistry.CraftingRecipes)
        {
            if (recipe.BuiltAtSite ? HasMaterials(inventory, recipe) : inventory.CanCraft(recipe)) ready.Add(recipe);
            else if (HoldsAny(inventory, recipe)) started.Add(recipe);
        }
        ready.AddRange(started);
        return ready;
    }

    private static bool HoldsAny(Inventory inventory, CraftingRecipe recipe)
    {
        foreach (var ingredient in recipe.Ingredients)
            if (AvailableFor(inventory, ingredient) > 0) return true;
        return false;
    }

    /// <inheritdoc cref="Inventory.HasMaterials"/>
    internal static bool HasMaterials(Inventory inventory, CraftingRecipe recipe)
    {
        foreach (var ingredient in recipe.Ingredients)
            if (AvailableFor(inventory, ingredient) < ingredient.Units) return false;
        return true;
    }

    /// <summary>Whether the station <paramref name="recipe"/> names (if any) stands near the crafter, itself carrying the
    /// upgrade the recipe names (if any).</summary>
    internal static bool HasStation(Inventory inventory, CraftingRecipe recipe) =>
        !recipe.NeedsStation || inventory.NearStations.Contains(recipe.StationKey);

    /// <inheritdoc cref="Inventory.CanCraftBatch"/>
    internal static bool CanCraftBatch(Inventory inventory, CraftingRecipe recipe, int batch,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember)
    {
        // A machine built in the world is never made in the list, by a client's request either
        if (batch < 1 || recipe.BuiltAtSite) return false;
        if (!HasStation(inventory, recipe)) return false;
        for (var i = 0; i < recipe.Ingredients.Length; i++)
        {
            var ingredient = recipe.Ingredients[i];
            var need = ingredient.Units * batch;
            if (pickMember != null)
            {
                var picked = pickMember(i, ingredient);
                if (!ingredient.Accepts(picked) || StockOf(inventory, ingredient, picked) < need) return false;
            }
            else if (AvailableFor(inventory, ingredient) < need) return false;
        }

        return HasRoom(inventory, recipe, batch, pickMember);
    }

    /// <summary>Whether <paramref name="batch"/> crafts' results, and what their spent ingredients leave behind, fit the
    /// room each takes (<see cref="Inventory.RoomOf"/>) once the ingredients are gone.</summary>
    internal static bool HasRoom(Inventory inventory, CraftingRecipe recipe, int batch,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember)
    {
        if (Inventory.RoomOf(recipe.ResultId) is not { } room || !Fits(inventory, recipe, batch, room, pickMember))
            return false;
        for (var i = 0; i < recipe.Ingredients.Length; i++)
        {
            var remainder = RemainderOf(recipe.Ingredients[i], i, pickMember);
            if (remainder == 0 || Inventory.RoomOf(remainder) is not { } left || left == room) continue;
            if (!Fits(inventory, recipe, batch, left, pickMember)) return false;
        }
        return true;
    }

    // Whether the room of the category holds what the craft adds to it (the result and the remainders that go there)
    // once the ingredients it spends from it are gone
    private static bool Fits(Inventory inventory, CraftingRecipe recipe, int batch, InventoryCategory category,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember)
    {
        var added = Inventory.RoomOf(recipe.ResultId) == category ? recipe.ResultCount : 0;
        for (var i = 0; i < recipe.Ingredients.Length; i++)
        {
            var remainder = RemainderOf(recipe.Ingredients[i], i, pickMember);
            if (remainder != 0 && Inventory.RoomOf(remainder) == category) added += recipe.Ingredients[i].Count;
        }
        return inventory.UsedOf(category) - FreedBy(recipe, category, pickMember) * batch + added * batch
               <= Inventory.CapacityOf(category);
    }

    // What one unit of the ingredient leaves behind when spent (Item.CraftRemainderId): the picked member's, a plain
    // ingredient's own, and nothing for an unpicked tag
    private static ushort RemainderOf(CraftingRecipe.Ingredient ingredient, int index,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember)
    {
        if (ingredient.IsTool) return 0;
        var id = pickMember != null ? pickMember(index, ingredient) : ingredient.IsTag ? (ushort)0 : ingredient.Id;
        return id == 0 ? (ushort)0 : RemainderOf(id);
    }

    private static ushort RemainderOf(ushort id) => ItemRegistry.TryGet(id)?.CraftRemainderId ?? 0;

    /// <inheritdoc cref="Inventory.TryCraft(CraftingRecipe, int, Func{int, CraftingRecipe.Ingredient, ushort})"/>
    internal static bool TryCraft(Inventory inventory, CraftingRecipe recipe, int batch,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember)
    {
        if (!CanCraftBatch(inventory, recipe, batch, pickMember)) return false;
        List<(ushort Id, int Count)>? remainders = null;
        for (var i = 0; i < recipe.Ingredients.Length; i++)
        {
            var ingredient = recipe.Ingredients[i];
            var need = ingredient.Units * batch;
            if (ingredient.IsTool)
                Wear(inventory, pickMember != null ? [pickMember(i, ingredient)] : ingredient.AcceptedIds, need);
            else if (pickMember != null)
                Spend(inventory, pickMember(i, ingredient), need, ref remainders);
            else if (ingredient.IsTag)
            {
                foreach (var member in ingredient.AcceptedIds)
                {
                    if (need <= 0) break;
                    var take = Math.Min(need, inventory.CountFor(member));
                    if (take > 0)
                    {
                        Spend(inventory, member, take, ref remainders);
                        need -= take;
                    }
                }
            }
            else Spend(inventory, ingredient.Id, need, ref remainders);
        }
        if (!inventory.Add(recipe.ResultId, recipe.ResultCount * batch)) return false;
        if (remainders != null)
            foreach (var (id, count) in remainders)
                inventory.Add(id, count, autoEquip: false);
        return true;
    }

    // Takes count units of id out and notes what they leave behind
    private static void Spend(Inventory inventory, ushort id, int count, ref List<(ushort, int)>? remainders)
    {
        RemoveUnits(inventory, id, count);
        var remainder = RemainderOf(id);
        if (remainder != 0) (remainders ??= []).Add((remainder, count));
    }

    // Spends uses off the held tools of these ids, the most worn first, so one is worn out before the next is begun
    private static void Wear(Inventory inventory, ushort[] ids, int uses)
    {
        foreach (var tool in inventory.Tools.Where(t => ids.Contains(t.DefinitionId))
                     .OrderBy(t => t.Get<DurabilityComponent>().UsesLeft).ToArray())
        {
            if (uses <= 0) return;
            var worn = Math.Min(uses, tool.Get<DurabilityComponent>().UsesLeft);
            inventory.DamageTool(tool.InstanceId, worn);
            uses -= worn;
        }
    }

    /// <summary>What the inventory holds of <paramref name="id"/> in the unit <paramref name="ingredient"/> takes it in
    /// (<see cref="CraftingRecipe.Ingredient.Units"/>): items, or the uses left on every tool of it.</summary>
    internal static int StockOf(Inventory inventory, CraftingRecipe.Ingredient ingredient, ushort id) => ingredient.IsTool
        ? inventory.Tools.Where(t => t.DefinitionId == id).Sum(t => t.Get<DurabilityComponent>().UsesLeft)
        : inventory.CountFor(id);

    /// <summary>What the inventory holds of everything the ingredient accepts (<see cref="StockOf"/>).</summary>
    internal static int AvailableFor(Inventory inventory, CraftingRecipe.Ingredient ingredient)
    {
        var total = 0;
        foreach (var id in ingredient.AcceptedIds)
            total += StockOf(inventory, ingredient, id);
        return total;
    }

    /// <summary>The room of <paramref name="category"/> one craft's ingredients free: the picked member's, or for an
    /// unpicked tag only what every member would free.</summary>
    internal static int FreedBy(CraftingRecipe recipe, InventoryCategory category,
        Func<int, CraftingRecipe.Ingredient, ushort>? pickMember)
    {
        var freed = 0;
        for (var i = 0; i < recipe.Ingredients.Length; i++)
        {
            var ingredient = recipe.Ingredients[i];
            if (ingredient.IsTool) continue;
            var frees = pickMember != null
                ? Inventory.RoomOf(pickMember(i, ingredient)) == category
                : ingredient.AcceptedIds.All(id => Inventory.RoomOf(id) == category);
            if (frees) freed += ingredient.Count;
        }
        return freed;
    }

    private static void RemoveUnits(Inventory inventory, ushort id, int count)
    {
        if (Inventory.CategoryOf(id) is InventoryCategory.Tools or InventoryCategory.Gear)
        {
            // The least-bound instance goes first (a stable order, so otherwise the pool's own), so
            // upgrading a staff never eats one carrying spells while an empty one is at hand
            foreach (var instance in inventory.Tools.Where(t => t.DefinitionId == id)
                         .OrderBy(t => t.Get<StaffComponent>().BoundCount).Take(count).ToArray())
                inventory.RemoveTool(instance.InstanceId);
            return;
        }
        var store = inventory.StoreOf(id);
        if (store == null) return;
        var left = store.GetValueOrDefault(id) - count;
        if (left <= 0)
        {
            store.Remove(id);
            inventory.ClearSlotsShowing(id);
        }
        else store[id] = left;
    }
}

using System;
using VoxelEngine.Content;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Magic;
using VoxelEngine.Magic.Arcana;
using VoxelEngine.Player;
using VoxelEngine.Quests;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Networking.ServerSide;

/// <summary>
/// What a server accepts of a client's <see cref="InventoryIntent"/>, replayed against that
/// player's own <see cref="Inventory"/> with the same inventory calls the client ran
/// optimistically. GL-free; the throws (<see cref="NetInventoryAction.DropSelected"/>,
/// <see cref="NetInventoryAction.DropAllSelected"/>, <see cref="NetInventoryAction.DropItem"/>) need the world and are applied by the server
/// itself, so they are refused here.
/// <list type="bullet">
/// <item>A slot must lie on the hotbar.</item>
/// <item>Equip only points a slot at what the player owns: a stackable with a pool count, or a live
/// tool or gear instance (a worn one comes off). Equipping what the slot already shows clears it (the panel's toggle), which needs
/// no ownership.</item>
/// <item>Craft runs <see cref="Inventory.TryCraft(CraftingRecipe, int, Func{int, CraftingRecipe.Ingredient, ushort})"/>
/// with exactly the fed members, so it consumes from this inventory only and nothing when it fails.</item>
/// <item>Creative grants and clears need the player's server-owned creative flag; a grant never lands on the hotbar
/// by itself, as on the client (<see cref="Inventory.Add"/>).</item>
/// <item>A creative quest edit needs the same flag and a quest the book knows, and changes the player's own quest log
/// (<see cref="ApplyQuest"/>, which the server calls in place of <see cref="Apply"/>).</item>
/// <item>Pick-block only selects or equips what the player owns, or any block for a creative player (<see cref="Inventory.PickBlock"/>).</item>
/// <item>A staff slot selection needs a staff in hand and a slot it has (<see cref="HeldStaff.TrySelect"/>).</item>
/// <item>A staff bind needs a staff in hand, keys that resolve, parts the player knows
/// (<see cref="KnownSpellParts"/>; creative knows every part) and a recipe valid against the staff's
/// tags (<see cref="HeldStaff.TryBind"/>).</item>
/// <item>A staff clear needs a staff in hand and a bound slot (<see cref="HeldStaff.TryClear"/>).</item>
/// <item>A circle bind needs a staff that holds circles, a circle within its limits, every aspect learned and one
/// filled orb per placed orb, which it spends for empty ones (<see cref="HeldCircles.TryBind"/>; creative binds free).</item>
/// <item>A codex study needs a codex, an unstudied item that carries an aspect and enough of it
/// (<see cref="ApplyStudy"/>, which the server calls in place of <see cref="Apply"/>, since it resizes the mana pool).</item>
/// <item>Wearing gear needs an owned gear instance and an equipment slot of its kind
/// (<see cref="Equipment.TryEquip"/>); taking it off needs a worn slot.</item>
/// <item>A hotbar move needs two slots and a source that shows something (<see cref="Inventory.MoveSlot"/>); a
/// hotbar clear needs a slot it has.</item>
/// </list>
/// </summary>
public static class InventoryIntentRules
{
    /// <summary>
    /// Applies a <see cref="NetInventoryAction.StudyItem"/> intent: the item is studied in the player's codex
    /// (<see cref="CodexStudy.TryStudy"/>) and <paramref name="mana"/> resized for what it taught. False,
    /// changing nothing, for any other action or a refused study.
    /// </summary>
    public static bool ApplyStudy(Inventory inventory, in InventoryIntent intent, bool creative, PlayerMana mana) =>
        intent.Action == NetInventoryAction.StudyItem && IsId(intent.Id)
        && CodexStudy.TryStudy(inventory, (ushort)intent.Id, creative, mana);

    /// <summary>
    /// Applies <paramref name="intent"/> to <paramref name="inventory"/>; <paramref name="creative"/>
    /// is the player's server-owned creative flag. Returns whether the intent was accepted (a
    /// refusal changes nothing).
    /// </summary>
    public static bool Apply(Inventory inventory, in InventoryIntent intent, bool creative)
    {
        // A study also resizes the player's mana pool, so the server routes it to ApplyStudy
        if (intent.Action == NetInventoryAction.StudyItem) return false;

        // A creative quest edit is the quest log's, not the inventory's (ApplyQuest)
        switch (intent.Action)
        {
            case NetInventoryAction.SelectSlot:
                if (!IsSlot(intent.Slot)) return false;
                inventory.Select(intent.Slot);
                return true;

            case NetInventoryAction.Equip:
                return Equip(inventory, intent);

            case NetInventoryAction.Craft:
                return Craft(inventory, intent);

            case NetInventoryAction.CreativeGrant:
                return creative && IsId(intent.Id) && intent.Count > 0
                    && inventory.Add((ushort)intent.Id, intent.Count, autoEquip: false);

            case NetInventoryAction.CreativeClear:
                if (!creative) return false;
                return intent.IsTool
                    ? inventory.RemoveTool(intent.Id)
                    : IsId(intent.Id) && inventory.RemoveAll((ushort)intent.Id);

            case NetInventoryAction.PickBlock:
                return IsId(intent.Id) && inventory.PickBlock((ushort)intent.Id, creative);

            case NetInventoryAction.SelectStaffSlot:
                return HeldStaff.TrySelect(inventory, intent.Slot);

            case NetInventoryAction.BindStaffSlot:
                return intent.Parts is { } parts && HeldStaff.TryBind(inventory, intent.Slot, parts, creative);

            case NetInventoryAction.ClearStaffSlot:
                return HeldStaff.TryClear(inventory, intent.Slot);

            case NetInventoryAction.BindCircle:
                return SpellCircle.TryParse(intent.Recipe, out var circle)
                       && HeldCircles.TryBind(inventory, intent.Slot, circle, creative) == CircleVerdict.Ok;

            // Only an owned gear instance, in an equipment slot of its own kind (Equipment.TryEquip)
            case NetInventoryAction.EquipGear:
                return inventory.Equipment.TryEquip(intent.Slot, intent.Id);

            case NetInventoryAction.UnequipGear:
                return inventory.Equipment.Unequip(intent.Slot);

            case NetInventoryAction.MoveSlot:
                return IsSlotOrOffhand(intent.Slot) && IsSlotOrOffhand(intent.Id) && inventory.MoveSlot(intent.Slot, intent.Id);

            case NetInventoryAction.ClearSlot:
                if (!IsSlotOrOffhand(intent.Slot)) return false;
                inventory.ClearSlot(intent.Slot);
                return true;

            case NetInventoryAction.SwapHands:
                return inventory.SwapHands();

            default:
                return false;
        }
    }

    /// <summary>
    /// Applies a <see cref="NetInventoryAction.CreativeQuest"/> intent to the player's <paramref name="quests"/>:
    /// refused unless <paramref name="creative"/> and the quest exists, and when it changes nothing. An earn completes the
    /// quest and its ancestors (<see cref="QuestLog.ForceEarn"/>), an unearn clears it and its descendants
    /// (<see cref="QuestLog.ForceUnearn"/>); the changed log goes back to the player as its <c>QuestState</c>.
    /// </summary>
    public static bool ApplyQuest(QuestLog quests, in InventoryIntent intent, bool creative)
    {
        if (!creative || intent.Action != NetInventoryAction.CreativeQuest || intent.Recipe is not { } id
            || !quests.Book.TryGet(id, out var quest))
            return false;
        return (intent.Count != 0 ? quests.ForceEarn(quest) : quests.ForceUnearn(quest)) > 0;
    }

    /// <summary>The crafting recipe with this file name, or null.</summary>
    public static CraftingRecipe? RecipeNamed(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        var recipes = ContentRegistry.CraftingRecipes;
        for (var i = 0; i < recipes.Count; i++)
            if (string.Equals(recipes[i].Name, name, StringComparison.Ordinal))
                return recipes[i];
        return null;
    }

    private static bool Equip(Inventory inventory, in InventoryIntent intent)
    {
        if (!IsSlotOrOffhand(intent.Slot)) return false;
        var slot = inventory.SlotAt(intent.Slot);

        if (intent.IsTool)
        {
            // Clicking the instance the slot already holds clears it; otherwise it must be alive
            var showing = slot.IsTool && slot.ToolInstance == intent.Id;
            if (!showing && (intent.Id <= 0 || inventory.GetToolStack(intent.Id) == null)) return false;
            inventory.EquipTool(intent.Slot, intent.Id);
            return true;
        }

        if (!IsId(intent.Id)) return false;
        var id = (ushort)intent.Id;
        var shown = !slot.IsTool && slot.Id == id;
        if (!shown)
        {
            // A stackable pool entry the player holds; a tool-pool id is equipped by its instance
            if (Inventory.CategoryOf(id) is not (InventoryCategory.Blocks or InventoryCategory.Misc)) return false;
            if (inventory.CountFor(id) <= 0) return false;
        }
        inventory.EquipStackable(intent.Slot, id);
        return true;
    }

    private static bool Craft(Inventory inventory, in InventoryIntent intent)
    {
        var recipe = RecipeNamed(intent.Recipe);
        var members = intent.Members;
        if (recipe == null || members == null) return false;
        if (intent.Count < 1 || intent.Count > CraftingSession.MaxBatch) return false;
        if (members.Length != recipe.Ingredients.Length) return false;
        for (var i = 0; i < members.Length; i++)
            if (!recipe.Ingredients[i].Accepts(members[i]))
                return false;
        return inventory.TryCraft(recipe, intent.Count, (index, _) => members[index]);
    }

    private static bool IsSlot(int slot) => slot >= 0 && slot < Inventory.SlotCount;

    private static bool IsSlotOrOffhand(int slot) => slot >= 0 && slot <= Inventory.OffhandIndex;

    private static bool IsId(int id) => BlockTables.IsAssignedId(id);
}

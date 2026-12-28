using System;
using VoxelEngine.Config;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// The rules of moving things between a player's <see cref="Inventory"/> and a <see cref="ChestState"/>, GL-free and
/// the same for singleplayer and the server. A stackable (block or misc) moves by count and merges into slots holding
/// the same id up to <see cref="ChestConfig.MaxStack"/>; a tool or piece of gear moves whole, keeping its components,
/// one to a slot. A move never loses or duplicates anything: what does not fit stays where it was, and the return value
/// is how many units really moved.
/// </summary>
public static class ChestTransfer
{
    /// <summary>
    /// Moves up to <paramref name="count"/> units of a stackable from the inventory into the chest, merging into
    /// existing stacks first and then the empty slots. Returns how many went (0 for an id that is not a stackable the
    /// player holds, or a full chest).
    /// </summary>
    public static int Deposit(Inventory inventory, ChestState chest, ushort id, int count)
    {
        if (count <= 0 || Inventory.IsInstanceKind(id) || Inventory.CategoryOf(id) == null) return 0;
        var want = Math.Min(count, inventory.CountFor(id));
        var placed = Place(chest, id, want);
        return placed > 0 ? inventory.Remove(id, placed) : 0;
    }

    /// <summary>
    /// Puts <paramref name="count"/> units of any item into the chest for a creative player: what it holds of a stackable
    /// goes first and the rest is made, while a tool or piece of gear is always a new one. What does not fit is neither
    /// made nor taken. Returns how many went in.
    /// </summary>
    public static int CreativeDeposit(Inventory inventory, ChestState chest, ushort id, int count)
    {
        if (count <= 0 || Inventory.CategoryOf(id) == null) return 0;
        var placed = Place(chest, id, count);
        var owned = Inventory.IsInstanceKind(id) ? 0 : Math.Min(placed, inventory.CountFor(id));
        if (owned > 0) inventory.Remove(id, owned);
        return placed;
    }

    /// <summary>
    /// Moves one inventory instance into an empty chest slot, components and all (a worn piece of gear comes off
    /// first). False when the player does not hold it or the chest is full.
    /// </summary>
    public static bool DepositInstance(Inventory inventory, ChestState chest, int instanceId)
    {
        var stack = inventory.GetToolStack(instanceId);
        if (stack == null) return false;
        var slot = chest.FirstEmpty();
        if (slot < 0) return false;
        chest.Set(slot, new ChestSlot(stack.DefinitionId, 1, stack.CloneAs(0)));
        inventory.RemoveTool(instanceId);
        return true;
    }

    /// <summary>
    /// Moves up to <paramref name="count"/> units (0 or less = the whole slot) out of a chest slot into the inventory,
    /// as far as the inventory has room. Returns how many went. A kind new to the player also takes the first empty
    /// hotbar slot, unless <paramref name="autoEquip"/> is off.
    /// </summary>
    public static int Withdraw(Inventory inventory, ChestState chest, int slotIndex, int count, bool autoEquip = true)
    {
        var slot = chest[slotIndex];
        if (slot.IsEmpty) return 0;

        // A vanishing item (the fragile everfuel) is deleted rather than taken
        if (Lanterns.FragileFuel.Vanishes(slot.Id))
        {
            chest.Set(slotIndex, ChestSlot.Empty);
            return 0;
        }

        if (slot.Instance != null)
        {
            if (!inventory.AddInstance(slot.Instance)) return 0;
            chest.Set(slotIndex, ChestSlot.Empty);
            return 1;
        }

        var want = count <= 0 ? slot.Count : Math.Min(count, slot.Count);
        var before = inventory.CountFor(slot.Id);
        inventory.Add(slot.Id, want, autoEquip);
        var moved = inventory.CountFor(slot.Id) - before;
        if (moved <= 0) return 0;
        chest.Set(slotIndex, slot.Count - moved <= 0 ? ChestSlot.Empty : slot with { Count = slot.Count - moved });
        return moved;
    }

    /// <summary>
    /// Moves a whole chest slot into the inventory (a row dropped on a hotbar slot) and shows what arrived in hotbar slot
    /// <paramref name="hotbarSlot"/>, replacing what that slot showed, which stays in its pool. It only moves when the
    /// hotbar slot does not exist. Returns how many units moved.
    /// </summary>
    public static int WithdrawToHotbar(Inventory inventory, ChestState chest, int slotIndex, int hotbarSlot)
    {
        var id = chest[slotIndex].Id;
        var whole = chest[slotIndex].Instance != null || Inventory.IsInstanceKind(id);
        var moved = Withdraw(inventory, chest, slotIndex, 0, autoEquip: false);
        if (moved > 0 && hotbarSlot is >= 0 and < Inventory.SlotCount)
            RowEquip.DropOnHotbar(inventory, id, whole ? inventory.NewestInstance : 0, hotbarSlot);
        return moved;
    }

    /// <summary>Takes every slot out of the chest as far as the inventory has room. Returns how many units moved.</summary>
    public static int LootAll(Inventory inventory, ChestState chest)
    {
        var moved = 0;
        for (var i = 0; i < chest.SlotCount; i++)
            moved += Withdraw(inventory, chest, i, 0);
        return moved;
    }

    /// <summary>
    /// Moves every stackable the player holds whose id the chest already holds into the chest, merging into its
    /// stacks (and empty slots when those are full). Tools and gear stay. Returns how many units moved.
    /// </summary>
    public static int QuickStack(Inventory inventory, ChestState chest)
    {
        var ids = new System.Collections.Generic.HashSet<ushort>();
        for (var i = 0; i < chest.SlotCount; i++)
            if (chest[i] is { IsEmpty: false, Instance: null } slot)
                ids.Add(slot.Id);
        var moved = 0;
        foreach (var id in ids)
            moved += Deposit(inventory, chest, id, int.MaxValue);
        return moved;
    }

    /// <summary>
    /// Puts up to <paramref name="count"/> units of an id into the chest and returns how many fit: a stackable merges,
    /// then takes empty slots; a tool or piece of gear, fresh from whatever made it, takes an empty slot apiece as an
    /// instance of its own, as picking it up off the ground would make it. Also what the loot materializer fills a ruin
    /// chest's stackables with.
    /// </summary>
    public static int Place(ChestState chest, ushort id, int count)
    {
        var left = count;
        if (Inventory.IsInstanceKind(id))
        {
            for (var i = 0; i < chest.SlotCount && left > 0; i++)
            {
                if (!chest[i].IsEmpty) continue;
                chest.Set(i, new ChestSlot(id, 1, new ItemStack(0, id)));
                left--;
            }
            return count - left;
        }
        for (var i = 0; i < chest.SlotCount && left > 0; i++)
        {
            var slot = chest[i];
            if (slot.IsEmpty || slot.Id != id || slot.Instance != null || slot.Count >= ChestConfig.MaxStack) continue;
            var add = Math.Min(left, ChestConfig.MaxStack - slot.Count);
            chest.Set(i, slot with { Count = slot.Count + add });
            left -= add;
        }
        for (var i = 0; i < chest.SlotCount && left > 0; i++)
        {
            if (!chest[i].IsEmpty) continue;
            var add = Math.Min(left, ChestConfig.MaxStack);
            chest.Set(i, new ChestSlot(id, add, null));
            left -= add;
        }
        return count - left;
    }
}
